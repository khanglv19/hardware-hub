using HardwareHub.Application.Abstractions;
using HardwareHub.Application.Abstractions.Services;
using HardwareHub.Application.Cash;
using HardwareHub.Application.Catalog;
using HardwareHub.Application.Debts;
using HardwareHub.Application.Documents;
using HardwareHub.Application.Identity;
using HardwareHub.Application.Partners;
using HardwareHub.Application.Purchasing;
using HardwareHub.Application.Reports;
using HardwareHub.Application.Sales;
using HardwareHub.Application.Settings;
using HardwareHub.Domain.Cash;
using HardwareHub.Domain.Common;
using HardwareHub.Domain.Identity;
using HardwareHub.Domain.Pricing;
using HardwareHub.Domain.Sales;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace HardwareHub.IntegrationTests;

/// <summary>Quầy tính tiền: giỏ hàng lưu ở máy chủ, nhật ký, chống ghi trùng, đánh dấu ca, khóa tài khoản.</summary>
public sealed class CounterFlowTests() : ApplicationTest("HardwareHub_CounterTest")
{
    private SignedInUser _owner = null!;
    private Guid _product;
    private Guid _unit;

    /// <summary>Chủ nhập 100 bóng đèn giá 45.480đ (bán 45.000đ sau làm tròn), rồi thu ngân Lan đăng nhập và mở ca.</summary>
    private async Task OpenCounterAsync(long price = 45_030)
    {
        _owner = (await Send(new CreateOwnerAccountCommand("chu", "Chủ", "matkhau123"))).User;
        Current.SignIn(_owner);
        _product = await Send(new CreateProductCommand("LED9", "Bóng đèn LED 9W", "cái", [], [new PriceInput("cái", PriceTier.Retail, price)], []));
        _unit = (await Query(new SearchProductsQuery("LED9"))).Single().Units.Single().Id;
        await OpenShift(0);
        await Send(new ReceiveGoodsCommand(await Send(new SaveSupplierCommand(null, null, "Rạng Đông", null, null, null)),
            [new ReceiveLine(_product, _unit, 100, 30_000)], PaidAmount: 0));
        await Send(new SaveUserCommand(null, "lan", "Chị Lan", Role.Cashier, true, "thungan1"));
        Current.SignIn(await SignIn("lan", "thungan1"));
        await Send(new EnsureShiftOpenCommand());
    }

    private Task<CartDto> Scan(decimal quantity = 1) => Send(new AddCartItemCommand(_product, _unit, quantity));
    private Task<List<CounterAction>> Log() => Db(db => db.CounterActions.OrderBy(a => a.At).ToListAsync());
    private static CheckoutPayment Cash(long amount) => new(PaymentMethod.Cash, amount);
    private DateOnly Today => DateOnly.FromDateTime(Services.GetRequiredService<IClock>().Now);

    [Fact]
    public async Task Every_cart_action_is_logged_even_when_nothing_is_sold()
    {
        await OpenCounterAsync();
        var cart = await Scan();
        cart = await Scan(2);
        var line = cart.Lines.ShouldHaveSingleItem();
        line.Quantity.ShouldBe(3);
        line.UnitPrice.ShouldBe(45_000); // 45.480 làm tròn đến nghìn
        cart.Total.ShouldBe(135_000);

        await Send(new ChangeCartLineCommand(line.Id, 1));
        await Send(new RemoveCartLineCommand(line.Id));
        await Scan();
        await Send(new ClearCartCommand());

        var log = await Log();
        log.Select(a => a.Kind).ShouldBe([CounterActionKind.AddItem, CounterActionKind.AddItem, CounterActionKind.DecreaseQuantity,
            CounterActionKind.RemoveLine, CounterActionKind.AddItem, CounterActionKind.ClearOrder]);
        log.ShouldAllBe(a => a.CashierName == "Chị Lan" && a.ShiftId != null && a.DocumentNumber.StartsWith("DQ"));
        (log[2].QuantityBefore!.Value.Value, log[2].QuantityAfter!.Value.Value).ShouldBe((3m, 1m));

        // Thu ngân không xem được nhật ký, quản trị thì xem được
        await Should.ThrowAsync<ForbiddenException>(() => Query(new SearchCounterActionsQuery(Today, Today)));
        Current.SignIn(_owner);
        (await Query(new SearchCounterActionsQuery(Today, Today, Kind: CounterActionKind.RemoveLine))).ShouldHaveSingleItem().ProductName.ShouldBe("Bóng đèn LED 9W");
    }

    [Fact]
    public async Task Held_orders_survive_and_belong_to_their_cashier()
    {
        await OpenCounterAsync();
        await Scan(4);
        (await Send(new HoldCartCommand())).Lines.ShouldBeEmpty();
        var held = (await Query(new GetHeldOrdersQuery())).ShouldHaveSingleItem();

        // Đang bán đơn khác mà mở lại đơn treo: đơn đang bán tự treo
        await Scan(1);
        (await Send(new ResumeHeldOrderCommand(held.OrderId!.Value))).Lines.Single().Quantity.ShouldBe(4);
        (await Query(new GetCartQuery())).Lines.Single().Quantity.ShouldBe(4);
        var other = (await Query(new GetHeldOrdersQuery())).ShouldHaveSingleItem();
        other.Lines.Single().Quantity.ShouldBe(1);

        Current.SignIn(_owner);
        (await Query(new GetHeldOrdersQuery())).ShouldBeEmpty();
        await Should.ThrowAsync<NotFoundException>(() => Send(new DiscardHeldOrderCommand(other.OrderId!.Value)));

        Current.SignIn(await SignIn("lan", "thungan1"));
        await Send(new DiscardHeldOrderCommand(other.OrderId!.Value));
        (await Query(new GetHeldOrdersQuery())).ShouldBeEmpty();
        (await Log())[^1].Details.ShouldBe("Bóng đèn LED 9W 1 cái");
    }

    [Fact]
    public async Task Checkout_uses_server_prices_and_a_repeated_request_does_not_sell_twice()
    {
        await OpenCounterAsync();
        var cart = await Scan(2);
        // Giá đổi sau khi thu ngân thấy tổng: từ chối thay vì thu sai tiền
        await Should.ThrowAsync<DomainException>(() => Send(new CheckoutOrderCommand(cart.Total - 1_000, [Cash(cart.Total)])));

        var pay = new CheckoutOrderCommand(cart.Total, [Cash(cart.Total)], IdempotencyKey: "don-1");
        var results = await Task.WhenAll(Send(pay), Send(pay));
        results[1].ShouldBe(results[0]);
        (await Send(pay)).ShouldBe(results[0]);
        (await Db(db => db.SalesInvoices.CountAsync())).ShouldBe(1);
        (await Db(db => db.AuditLog.CountAsync(a => a.Action == "CheckoutOrder"))).ShouldBe(1);
        (await Db(db => db.StockItems.SingleAsync())).OnHand.Value.ShouldBe(98);
        (await Query(new GetCartQuery())).Lines.ShouldBeEmpty();

        // Cùng khóa nhưng nội dung khác là lỗi của app, không được âm thầm trả kết quả cũ
        await Should.ThrowAsync<DomainException>(() => Send(pay with { ExpectedTotal = 1 }));
    }

    [Fact]
    public async Task Invoice_total_rounds_up_and_report_does_not_count_it_as_a_discount()
    {
        await OpenCounterAsync(price: 1_275); // bán 1.300đ
        var cart = await Scan(6);             // 7.800 → 8.000
        cart.Subtotal.ShouldBe(7_800);
        cart.Rounding.ShouldBe(200);
        var sale = await Send(new CheckoutOrderCommand(cart.Total, [Cash(8_000)]));
        (sale.Total, sale.Debt).ShouldBe((8_000, 0));

        Current.SignIn(_owner);
        var day = (await Query(new Application.Reports.SalesReportQuery(Today, Today))).Days.Single();
        (day.Revenue, day.Discounts).ShouldBe((8_000, 0));
    }

    [Fact]
    public async Task Quick_added_customer_cannot_buy_on_credit_even_with_approval_until_a_limit_is_set()
    {
        await OpenCounterAsync();
        var customer = await Send(new QuickAddCustomerCommand("Anh Bảy", "0909123456"));
        await Send(new ChangeCartCustomerCommand(customer));
        var cart = await Scan();
        cart.CustomerName.ShouldBe("Anh Bảy");
        await Should.ThrowAsync<DomainException>(() => Send(new CheckoutOrderCommand(cart.Total, [], new ApprovalCredentials("chu", "matkhau123"))));

        Current.SignIn(_owner);
        await Send(new SaveCustomerCommand(customer, null, "Anh Bảy", "0909123456", null, PriceTier.Retail, 40_000, 30, null));
        Current.SignIn(await SignIn("lan", "thungan1"));
        // 45.000 vượt hạn mức 40.000: cần duyệt; gửi lại cùng khóa kèm người duyệt thì được
        var pay = new CheckoutOrderCommand(cart.Total, [], IdempotencyKey: "no-1");
        await Should.ThrowAsync<ApprovalRequiredException>(() => Send(pay));
        (await Send(pay with { Approval = new ApprovalCredentials("chu", "matkhau123") })).Debt.ShouldBe(45_000);

        var collect = new CollectCustomerDebtCommand(customer, 45_000, PaymentMethod.Cash, IdempotencyKey: "thu-1");
        (await Send(collect)).PaymentId.ShouldBe((await Send(collect)).PaymentId);
        (await Query(new GetCustomerCreditQuery(customer))).CurrentDebt.ShouldBe(0);
    }

    [Fact]
    public async Task Suspicious_shifts_are_flagged_and_reprints_are_marked()
    {
        await OpenCounterAsync();
        for (var i = 0; i < 5; i++) await Send(new RemoveCartLineCommand((await Scan()).Lines.Single().Id));
        var cart = await Scan();
        var sale = await Send(new CheckoutOrderCommand(cart.Total, [Cash(45_000)]));

        var first = await Send(new PrintInvoiceCommand(sale.InvoiceId));
        var second = await Send(new PrintInvoiceCommand(sale.InvoiceId));
        (first.Copy, second.Copy).ShouldBe((1, 2));
        (await Log())[^1].Kind.ShouldBe(CounterActionKind.Reprint);
        await using (var scope = Services.CreateAsyncScope())
            scope.ServiceProvider.GetRequiredService<IDocumentRenderer>()
                .RenderPdf(Store, new InvoicePrint(second.Invoice, second.Copy), PaperSize.K80).Length.ShouldBeGreaterThan(1000);

        var line = (await Query(new GetReturnableInvoiceQuery(sale.InvoiceId))).Lines.Single();
        await Send(new CreateSalesReturnCommand(sale.InvoiceId, null, [new ReturnLineRequest(line.InvoiceLineId, 1)], null, 0, RefundMethod.Cash, null));
        // Két còn đúng tiền dự phòng 1.765.000 nhưng đếm thiếu 65.000
        await Send(new CloseOutShiftCommand([new CashCountLine(500_000, 3), new CashCountLine(200_000, 1)]));

        Current.SignIn(_owner);
        var review = (await Query(new GetShiftReviewsQuery(Today, Today))).Single(r => r.CashierName == "Chị Lan");
        review.Variance.ShouldBe(-65_000);
        (review.Removals, review.Reprints, review.QuickReturns).ShouldBe((5, 1, 1));
        review.Flags.ShouldBe(ShiftFlags.CashVariance | ShiftFlags.ManyRemovals | ShiftFlags.QuickReturn);

        // Quản trị nới mức đánh dấu thì có hiệu lực ngay
        var settings = await Query(new GetStoreSettingsQuery());
        settings.Store.FlagVarianceAmount = 100_000;
        settings.Store.FlagRemovalCount = 10;
        await Send(new SaveStoreSettingsCommand(settings.Store, settings.Backup));
        (await Query(new GetShiftReviewsQuery(Today, Today))).Single(r => r.CashierName == "Chị Lan").Flags.ShouldBe(ShiftFlags.QuickReturn);
    }

    [Fact]
    public async Task Petty_cash_is_listed_can_be_cancelled_and_shows_on_the_close_out()
    {
        await OpenCounterAsync();
        var year = Today.Year;
        var fuel = new RecordExpenseCommand(500_000, "Tiền xăng", IdempotencyKey: "chi-1");
        (await Send(fuel)).Number.ShouldBe($"CV-{year}-0001");
        (await Send(fuel)).Number.ShouldBe($"CV-{year}-0001"); // gửi lại khi mất mạng thì không chi hai lần
        await Send(new RecordExpenseCommand(30_000, "  Ăn uống "));
        await Send(new CancelExpenseCommand($"CV-{year}-0001", "Gõ dư một số 0"));

        var mine = await Query(new GetMyExpensesQuery());
        mine.Select(e => (e.Number, e.Amount, e.Note, e.CancelReason)).ShouldBe([
            ($"CV-{year}-0001", 500_000L, "Tiền xăng", "Gõ dư một số 0"),
            ($"CV-{year}-0002", 30_000L, "Ăn uống", (string?)null)]);

        // Đếm đúng: dự phòng 1.765.000 trừ 30.000 đã chi
        var closed = await Send(new CloseOutShiftCommand([new CashCountLine(500_000, 3), new CashCountLine(200_000, 1), new CashCountLine(20_000, 1), new CashCountLine(10_000, 1), new CashCountLine(5_000, 1)]));
        (closed.CashIn, closed.CashOut, closed.Variance).ShouldBe((0, 30_000, 0L));
        closed.Expenses.ShouldBe(mine);
        (await Query(new GetMyExpensesQuery())).ShouldBeEmpty();
        await using (var scope = Services.CreateAsyncScope())
            scope.ServiceProvider.GetRequiredService<IDocumentRenderer>()
                .RenderPdf(Store, new CloseOutPrint(closed, "Chị Lan"), PaperSize.A5).Length.ShouldBeGreaterThan(1000);

        // Thu ngân không xem được ca của người khác; chủ thấy từng khoản, và báo cáo chỉ tính khoản còn hiệu lực
        await Should.ThrowAsync<ForbiddenException>(() => Query(new GetShiftExpensesQuery(closed.ShiftId)));
        Current.SignIn(_owner);
        var review = (await Query(new GetShiftReviewsQuery(Today, Today))).Single(r => r.ShiftId == closed.ShiftId);
        (review.Expenses, review.ExpenseCount).ShouldBe((30_000, 2));
        (await Query(new GetShiftExpensesQuery(closed.ShiftId))).ShouldBe(mine);
        (await Query(new SalesReportQuery(Today, Today))).CashExpenses.ShouldBe(30_000);
    }

    [Fact]
    public async Task Petty_cash_needs_an_amount_and_a_short_note()
    {
        await OpenCounterAsync();
        (await Should.ThrowAsync<ValidationException>(() => Send(new RecordExpenseCommand(0, "Tiền xăng")))).Message.ShouldContain("Số tiền");
        (await Should.ThrowAsync<ValidationException>(() => Send(new RecordExpenseCommand(10_000, " ")))).Message.ShouldContain("nội dung");
        (await Should.ThrowAsync<ValidationException>(() => Send(new RecordExpenseCommand(10_000, new string('a', 201))))).Message.ShouldContain("200");
        await Send(new RecordExpenseCommand(10_000, "Gửi xe"));
        var number = (await Query(new GetMyExpensesQuery())).ShouldHaveSingleItem().Number;
        (await Should.ThrowAsync<ValidationException>(() => Send(new CancelExpenseCommand(number, "")))).Message.ShouldContain("lý do");
        (await Should.ThrowAsync<ValidationException>(() => Send(new CancelExpenseCommand(number, new string('a', 201))))).Message.ShouldContain("200");
    }

    [Fact]
    public async Task Close_out_rejects_a_count_that_does_not_match_real_banknotes()
    {
        await OpenCounterAsync();
        await Should.ThrowAsync<ValidationException>(() => Send(new CloseOutShiftCommand([new CashCountLine(500_000, 1), new CashCountLine(500_000, 2)])));
        await Should.ThrowAsync<ValidationException>(() => Send(new CloseOutShiftCommand([new CashCountLine(1_765_000, 1)])));
        await Should.ThrowAsync<ValidationException>(() => Send(new CloseOutShiftCommand(null!)));
        (await Query(new GetOpenShiftQuery())).ShouldNotBeNull();
    }

    [Fact]
    public async Task Account_locks_after_five_wrong_passwords_and_password_change_ends_other_sessions()
    {
        await OpenCounterAsync();
        var token = (await Send(new SignInCommand("lan", "thungan1"))).Token;
        (await Query(new GetSessionQuery(token)))!.User.Username.ShouldBe("lan");
        (await Query(new GetSessionQuery("token-gia"))).ShouldBeNull();
        (await Db(db => db.LoginSessions.AnyAsync(s => s.TokenHash == token))).ShouldBeFalse(); // chỉ lưu mã băm

        await Send(new ChangeOwnPasswordCommand("thungan1", "matkhau-moi"));
        (await Query(new GetSessionQuery(token))).ShouldBeNull();

        await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => Should.ThrowAsync<ForbiddenException>(() => SignIn("lan", "sai"))));
        (await Should.ThrowAsync<ForbiddenException>(() => SignIn("lan", "matkhau-moi"))).Message.ShouldContain("khóa tạm");

        // Quản trị đặt lại mật khẩu thì mở khóa
        Current.SignIn(_owner);
        var lan = (await Query(new ListUsersQuery())).Single(u => u.Username == "lan");
        await Send(new SaveUserCommand(lan.Id, "lan", lan.DisplayName, lan.Roles, true, "dat-lai-1"));
        (await SignIn("lan", "dat-lai-1")).Id.ShouldBe(lan.Id);
    }
}
