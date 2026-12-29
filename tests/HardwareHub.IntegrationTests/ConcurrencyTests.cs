using HardwareHub.Application.Cash;
using HardwareHub.Application.Catalog;
using HardwareHub.Application.Identity;
using HardwareHub.Application.Partners;
using HardwareHub.Application.Purchasing;
using HardwareHub.Application.Sales;
using HardwareHub.Domain.Cash;
using HardwareHub.Domain.Common;
using HardwareHub.Domain.Pricing;
using HardwareHub.Domain.Purchasing;
using HardwareHub.Domain.Sales;
using Microsoft.EntityFrameworkCore;

namespace HardwareHub.IntegrationTests;

/// <summary>Quầy và web làm việc cùng lúc trên cùng một ca hay một hóa đơn: chỉ một bên được, số tiền không lệch.</summary>
public sealed class ConcurrencyTests() : ApplicationTest("HardwareHub_ConcurrencyTest")
{
    private const int Rounds = 25;

    [Fact]
    public async Task Money_never_enters_a_shift_after_its_cash_was_counted()
    {
        Current.SignIn((await Send(new CreateOwnerAccountCommand("chu", "Chủ", "matkhau123"))).User);
        for (var i = 0; i < Rounds; i++)
        {
            await Send(new OpenShiftCommand(500_000));
            CloseOutDto? slip = null;
            await Together(
                async () => slip = await Send(new CloseOutShiftCommand([new CashCountLine(100_000, 5)])),
                () => Send(new RecordExpenseCommand(50_000, "Tiền xăng")));

            if (slip is null) slip = await Send(new CloseOutShiftCommand([new CashCountLine(100_000, 5)]));
            var stored = await Db(db => db.Shifts.AsNoTracking().SingleAsync(s => s.Id == slip.ShiftId));
            stored.ExpectedCash.Amount.ShouldBe(slip.ExpectedCash, $"lượt {i}");
        }
    }

    [Fact]
    public async Task A_cashier_never_has_two_open_shifts()
    {
        Current.SignIn((await Send(new CreateOwnerAccountCommand("chu", "Chủ", "matkhau123"))).User);
        for (var i = 0; i < Rounds; i++)
        {
            await Together(() => Send(new EnsureShiftOpenCommand()), () => Send(new EnsureShiftOpenCommand()));
            (await Db(db => db.Shifts.CountAsync(s => s.Status == ShiftStatus.Open))).ShouldBe(1, $"lượt {i}");
            await Send(new CloseOutShiftCommand([]));
        }
    }

    [Fact]
    public async Task An_invoice_is_never_both_returned_and_cancelled()
    {
        Current.SignIn((await Send(new CreateOwnerAccountCommand("chu", "Chủ", "matkhau123"))).User);
        var product = await Send(new CreateProductCommand("LED9", "Bóng đèn LED 9W", "cái", [], [new PriceInput("cái", PriceTier.Retail, 45_000)], []));
        var unit = (await Query(new SearchProductsQuery("LED9"))).Single().Units.Single().Id;
        await Send(new OpenShiftCommand(5_000_000));
        await Send(new ReceiveGoodsCommand(await Send(new SaveSupplierCommand(null, null, "Rạng Đông", null, null, null)), [new ReceiveLine(product, unit, 100, 30_000)]));

        for (var i = 0; i < Rounds; i++)
        {
            var sale = await Sell(null, [(product, unit, 1)], [new CheckoutPayment(PaymentMethod.Cash, 45_000)]);
            var line = await Db(db => db.SalesInvoices.Where(x => x.Id == sale.InvoiceId).SelectMany(x => x.Lines).Select(l => l.Id).SingleAsync());
            // Hàng hỏng không nhập lại kho, nên không có dòng tồn kho nào chặn giúp
            await Together(
                () => Send(new CreateSalesReturnCommand(sale.InvoiceId, null, [new ReturnLineRequest(line, 1, Restock: false)], null, 0, RefundMethod.Cash, "Vỡ")),
                () => Send(new CancelInvoiceCommand(sale.InvoiceId, "Khách đổi ý")));

            var cancelled = await Db(db => db.SalesInvoices.AnyAsync(x => x.Id == sale.InvoiceId && x.Status == SalesInvoiceStatus.Cancelled));
            var returned = await Db(db => db.SalesReturns.AnyAsync(r => r.InvoiceId == sale.InvoiceId));
            (cancelled && returned).ShouldBeFalse($"lượt {i}");
            (cancelled || returned).ShouldBeTrue($"lượt {i}");
        }
    }

    /// <summary>Chạy hai thao tác cùng lúc; thao tác đến sau được phép bị từ chối.</summary>
    private static Task Together(Func<Task> one, Func<Task> two)
    {
        static async Task Try(Func<Task> action)
        {
            try { await action(); }
            catch (Exception ex) when (ex is DomainException or DbUpdateConcurrencyException) { }
        }
        return Task.WhenAll(Task.Run(() => Try(one)), Task.Run(() => Try(two)));
    }
}
