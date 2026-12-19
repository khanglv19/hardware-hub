using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using HardwareHub.Application;
using HardwareHub.Application.Abstractions;
using HardwareHub.Application.Abstractions.Messaging;
using HardwareHub.Application.Abstractions.Services;
using HardwareHub.Application.Cash;
using HardwareHub.Application.Catalog;
using HardwareHub.Application.Debts;
using HardwareHub.Application.DataExchange;
using HardwareHub.Application.Documents;
using HardwareHub.Application.Identity;
using HardwareHub.Application.Partners;
using HardwareHub.Application.Purchasing;
using HardwareHub.Application.Inventory;
using HardwareHub.Domain.Sales;
using HardwareHub.Application.Behaviors;
using HardwareHub.Application.Reports;
using HardwareHub.Application.Sales;
using HardwareHub.Application.Pricing;
using HardwareHub.Domain.Common;
using HardwareHub.Domain.Identity;
using HardwareHub.Domain.Partners;
using HardwareHub.Domain.Pricing;
using HardwareHub.Infrastructure;
using HardwareHub.Infrastructure.Persistence;

namespace HardwareHub.IntegrationTests;

/// <summary>
/// Chạy trọn luồng nghiệp vụ qua Application + EF Core trên SQL Server thật (CSDL HardwareHub_Test, tạo lại mỗi lần chạy).
/// </summary>
public sealed class SalesFlowTests : IAsyncLifetime
{
    private const string ConnectionString = "Server=.;Database=HardwareHub_Test;Trusted_Connection=True;TrustServerCertificate=True";
    private readonly ServiceProvider _sp;
    private readonly TestUser _user = new();

    public SalesFlowTests()
    {
        var services = new ServiceCollection();
        services.AddLogging(b => b.SetMinimumLevel(LogLevel.Warning));
        services.AddSingleton(new StoreOptions { AllowNegativeStock = false });
        services.AddSingleton<ICurrentUser>(_user);
        services.AddSingleton(new BackupOptions { Folder = @"C:\HardwareHub\Backup\test", KeepDays = 1 });
        services.AddApplication();
        services.AddInfrastructure(ConnectionString);
        _sp = services.BuildServiceProvider();
    }

    public async Task InitializeAsync()
    {
        await using var scope = _sp.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<HardwareHubDbContext>();
        await db.Database.EnsureDeletedAsync();
        await scope.ServiceProvider.GetRequiredService<DatabaseInitializer>().InitializeAsync();
    }

    public Task DisposeAsync() => _sp.DisposeAsync().AsTask();

    private async Task<T> Send<T>(ICommand<T> command)
    {
        await using var scope = _sp.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IDispatcher>().SendAsync(command);
    }

    private async Task<T> Query<T>(IQuery<T> query)
    {
        await using var scope = _sp.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IDispatcher>().QueryAsync(query);
    }

    private async Task<T> Db<T>(Func<HardwareHubDbContext, Task<T>> read)
    {
        await using var scope = _sp.CreateAsyncScope();
        return await read(scope.ServiceProvider.GetRequiredService<HardwareHubDbContext>());
    }

    [Fact]
    public async Task Purchase_sell_on_credit_collect_debt_and_close_shift()
    {
        // Tài khoản chủ
        var owner = await Send(new CreateOwnerAccountCommand("di", "Dì Ba", "matkhau123"));
        _user.SignIn(owner);

        // Hàng: thép phi 10, gốc kg, 1 cây = 7,21 kg
        var productId = await Send(new CreateProductCommand("TC10-HP", "Thép cây phi 10 Hòa Phát", "kg",
            [new UnitInput("cây", 7.21m)],
            [new PriceInput("kg", PriceTier.Retail, 16_000), new PriceInput("cây", PriceTier.Retail, 115_000), new PriceInput("cây", PriceTier.Worker, 110_000)],
            ["8930000000010"], Aliases: "phi 10"));

        var found = await Query(new SearchProductsQuery("thep phi 10"));
        var product = found.ShouldHaveSingleItem();
        var bar = product.Units.Single(u => u.Name == "cây");
        bar.RetailPrice.ShouldBe(115_000);
        (await Query(new SearchProductsQuery("8930000000010"))).ShouldHaveSingleItem();

        // NCC và thợ (giá Thợ, hạn mức 5 triệu)
        var supplierId = await Db(async db =>
        {
            var s = Supplier.Create("NCC01", "Đại lý thép Minh Phát");
            db.Suppliers.Add(s);
            await db.SaveChangesAsync();
            return s.Id;
        });
        var workerId = await Db(async db =>
        {
            var c = Customer.Create("TH01", "Anh Tư hồ", PriceTier.Worker, "0909000111");
            c.SetCreditTerms(new Money(5_000_000), 30);
            db.Customers.Add(c);
            await db.SaveChangesAsync();
            return c.Id;
        });

        // Mở ca
        await Send(new OpenShiftCommand(500_000));

        // Nhập 1 tấn (dùng đơn vị gốc kg), giá 14.000/kg, phí xe 200.000, trả ngay 4 triệu tiền mặt
        var receipt = await Send(new ReceiveGoodsCommand(supplierId,
            [new ReceiveLine(productId, product.Units.Single(u => u.IsBase).Id, 1000, 14_000)],
            FreightCost: 200_000, PaidAmount: 4_000_000, PaymentMethod: PaymentMethod.Cash));
        receipt.Number.ShouldBe($"PN-{DateTime.Now.Year}-0001");
        receipt.Payable.ShouldBe(10_200_000);

        // Bán 10 cây cho thợ: giá Thợ 110.000 → 1.100.000, trả 300.000, nợ 800.000
        var sale = await Send(new CheckoutSaleCommand(workerId,
            [new CheckoutLine(productId, bar.Id, 10)],
            [new CheckoutPayment(PaymentMethod.Cash, 300_000)]));
        sale.Total.ShouldBe(1_100_000);
        sale.Debt.ShouldBe(800_000);

        var stock = await Db(db => db.StockItems.SingleAsync(s => s.ProductId == productId));
        stock.OnHand.Value.ShouldBe(1000m - 72.1m);
        stock.AverageCost.ShouldBe(14_200m); // (14.000.000 + 200.000) / 1000

        // Khách lẻ mua 1 cây, trả đủ
        var retail = await Send(new CheckoutSaleCommand(null, [new CheckoutLine(productId, bar.Id, 1)],
            [new CheckoutPayment(PaymentMethod.BankTransfer, 115_000)]));
        retail.Number.ShouldBe($"{DateTime.Now:yyyyMMdd}.0002"); // hóa đơn chỉ có số: nămthángngày.số thứ tự trong ngày

        // Khuyến mãi: giảm 5% và giảm 1.000đ/kg cùng lúc → lấy giá thấp nhất; thợ có giá nhóm 110.000
        var today = DateOnly.FromDateTime(DateTime.Today);
        await Send(new SavePromotionCommand(null, "Giảm 5% thép", today, today.AddDays(3), PromotionKind.Percent, 5, true, [productId]));
        var perKg = await Send(new SavePromotionCommand(null, "Thép giảm 1.000đ/kg", today, today, PromotionKind.AmountPerBaseUnit, 1_000, true, [productId]));
        var prices = await Query(new GetSalePricesQuery(null, [bar.Id]));
        // Cây 7,21kg: 115.000 − 7.210 = 107.790 (thấp hơn giảm 5% = 109.250)
        prices[bar.Id].ShouldBe(new SalePrice(107_790, PriceSource.Promotion, 115_000, "Thép giảm 1.000đ/kg", today));
        // Tắt chương trình đ/kg → còn 5%; thợ (110.000) vẫn được giảm 5% trên giá của mình
        await Send(new SavePromotionCommand(perKg, "Thép giảm 1.000đ/kg", today, today, PromotionKind.AmountPerBaseUnit, 1_000, false, [productId]));
        (await Query(new GetSalePricesQuery(null, [bar.Id])))[bar.Id].Price.ShouldBe(109_250);
        (await Query(new GetSalePricesQuery(workerId, [bar.Id])))[bar.Id].Price.ShouldBe(104_500);
        (await Query(new ListPromotionsQuery())).Count.ShouldBe(2);
        // Hết khuyến mãi để các bước sau tính đúng giá cũ
        await Db(db => db.Promotions.ExecuteDeleteAsync());

        // Khách lẻ không được nợ
        await Should.ThrowAsync<DomainException>(() => Send(new CheckoutSaleCommand(null,
            [new CheckoutLine(productId, bar.Id, 1)], [])));

        // Thu nợ 500.000
        var collected = await Send(new CollectCustomerDebtCommand(workerId, 500_000, PaymentMethod.Cash));
        collected.Allocations.ShouldHaveSingleItem().Amount.ShouldBe(500_000);
        var outstanding = await Db(db => db.DebtItems.Where(d => d.PartyId == workerId).ToListAsync());
        outstanding.Single().Outstanding.ShouldBe(new Money(300_000));

        // Chi vặt và chốt ca: 500k + 300k (bán) + 500k (thu nợ) − 4tr (trả NCC) − 50k = −2.750.000 lý thuyết
        await Send(new RecordExpenseCommand(50_000, "Tiền xăng"));
        var shift = await Query(new GetCurrentShiftQuery());
        shift!.ExpectedCash.ShouldBe(500_000 + 300_000 + 500_000 - 4_000_000 - 50_000);
        shift.BankTransfer.ShouldBe(115_000);
    }

    [Fact]
    public async Task Selling_more_than_stock_is_rejected_when_negative_stock_disabled()
    {
        var owner = await Send(new CreateOwnerAccountCommand("di", "Dì Ba", "matkhau123"));
        _user.SignIn(owner);
        var productId = await Send(new CreateProductCommand("CO21", "Co PVC 21 Bình Minh", "cái", [],
            [new PriceInput("cái", PriceTier.Retail, 3_000)], []));
        var unitId = (await Query(new SearchProductsQuery("co 21"))).Single().Units.Single().Id;
        await Send(new OpenShiftCommand(0));

        await Should.ThrowAsync<DomainException>(() => Send(new CheckoutSaleCommand(null,
            [new CheckoutLine(productId, unitId, 5)], [new CheckoutPayment(PaymentMethod.Cash, 15_000)])));

        // Transaction rollback: không có hóa đơn và không cấp số hóa đơn
        (await Db(db => db.SalesInvoices.CountAsync())).ShouldBe(0);
        (await Db(db => db.DocumentSequences.CountAsync())).ShouldBe(0);
    }


    [Fact]
    public async Task Invoice_shows_previous_debt_and_cancel_reverses_stock_debt_and_cash()
    {
        var owner = await Send(new CreateOwnerAccountCommand("di", "Dì Ba", "matkhau123"));
        _user.SignIn(owner);
        var productId = await Send(new CreateProductCommand("ONG21", "Ống PVC 21", "cây", [],
            [new PriceInput("cây", PriceTier.Retail, 20_000), new PriceInput("cây", PriceTier.Contractor, 18_000)], []));
        var unitId = (await Query(new SearchProductsQuery("ong 21"))).Single().Units.Single().Id;

        // Khách mới tự cấp mã KH0001, KH0002
        var c1 = await Send(new SaveCustomerCommand(null, null, "Cty Xây dựng An Phú", "0281234567", null, PriceTier.Contractor, 10_000_000, 45, null));
        var c2 = await Send(new SaveCustomerCommand(null, null, "Chú Năm", null, null, PriceTier.Retail, 0, null, null));
        (await Query(new GetCustomerQuery(c1)))!.Code.ShouldBe("KH0001");
        (await Query(new GetCustomerQuery(c2)))!.Code.ShouldBe("KH0002");
        (await Query(new GetSalePricesQuery(c1, [unitId])))[unitId].Price.ShouldBe(18_000);

        await Send(new OpenShiftCommand(0));
        await Send(new ReceiveGoodsCommand(await Send(new SaveSupplierCommand(null, null, "Bình Minh", null, null, null)),
            [new ReceiveLine(productId, unitId, 100, 15_000)], PaidAmount: 0));

        // Hai hóa đơn nợ: 10 cây (180k nợ hết), rồi 5 cây trả 40k (nợ 50k)
        var first = await Send(new CheckoutSaleCommand(c1, [new CheckoutLine(productId, unitId, 10)], []));
        var second = await Send(new CheckoutSaleCommand(c1, [new CheckoutLine(productId, unitId, 5)], [new CheckoutPayment(PaymentMethod.Cash, 40_000)]));

        var detail = (await Query(new GetInvoiceQuery(second.InvoiceId)))!;
        detail.Total.ShouldBe(90_000);
        detail.Debt.ShouldBe(50_000);
        detail.PreviousDebt.ShouldBe(180_000);
        detail.TotalDebtAfter.ShouldBe(230_000);
        (await Query(new GetCustomerCreditQuery(c1))).Remaining.ShouldBe(10_000_000 - 230_000);

        // In được ra PDF và ảnh K80
        await using (var scope = _sp.CreateAsyncScope())
        {
            var renderer = scope.ServiceProvider.GetRequiredService<IDocumentRenderer>();
            renderer.RenderPdf(new InvoicePrint(detail), PaperSize.A5).Length.ShouldBeGreaterThan(1000);
            renderer.RenderImages(new InvoicePrint(detail), PaperSize.K80, 203).ShouldNotBeEmpty();
        }

        // Hủy hóa đơn thứ hai: trả lại kho, xóa nợ, hoàn tiền trong ca
        await Send(new CancelInvoiceCommand(second.InvoiceId, "Khách đổi ý"));
        (await Db(db => db.StockItems.SingleAsync(s => s.ProductId == productId))).OnHand.Value.ShouldBe(90m);
        (await Query(new GetCustomerCreditQuery(c1))).CurrentDebt.ShouldBe(180_000);
        (await Query(new GetCurrentShiftQuery()))!.ExpectedCash.ShouldBe(0);
        (await Query(new GetInvoiceQuery(second.InvoiceId)))!.Status.ShouldBe(HardwareHub.Domain.Sales.SalesInvoiceStatus.Cancelled);
    }


    [Fact]
    public async Task Close_out_counts_denominations_compares_with_theoretical_cash_and_prints()
    {
        var owner = await Send(new CreateOwnerAccountCommand("kt", "Thu ngân", "matkhau123"));
        _user.SignIn(owner);
        var productId = await Send(new CreateProductCommand("KT01", "Bóng đèn LED 9W", "cái", [],
            [new PriceInput("cái", PriceTier.Retail, 45_000)], []));
        var unit = (await Query(new SearchProductsQuery("KT01"))).Single().Units.Single();

        // Đăng nhập là có ca: tự mở với tiền dự phòng (mặc định 1.765.000), gọi lại không mở ca thứ hai
        var shiftId = await Send(new EnsureShiftOpenCommand());
        (await Send(new EnsureShiftOpenCommand())).ShouldBe(shiftId);
        await Send(new ReceiveGoodsCommand(await Send(new SaveSupplierCommand(null, null, "Rạng Đông", null, null, null)),
            [new ReceiveLine(productId, unit.Id, 50, 30_000)], PaidAmount: 0)); // nhập nợ, không chi tiền ca

        await Send(new CheckoutSaleCommand(null, [new CheckoutLine(productId, unit.Id, 10)], [new CheckoutPayment(PaymentMethod.Cash, 450_000)]));
        await Send(new CheckoutSaleCommand(null, [new CheckoutLine(productId, unit.Id, 2)], [new CheckoutPayment(PaymentMethod.MoMo, 90_000)]));
        // Trả kết hợp: 20.000 tiền mặt + 25.000 chuyển khoản cho 1 cái 45.000
        var split = await Send(new CheckoutSaleCommand(null, [new CheckoutLine(productId, unit.Id, 1)],
            [new CheckoutPayment(PaymentMethod.Cash, 20_000), new CheckoutPayment(PaymentMethod.BankTransfer, 25_000)]));
        split.Debt.ShouldBe(0);
        await Send(new RecordExpenseCommand(30_000, "Tiền xăng"));

        var preview = (await Query(new GetCloseOutQuery()))!;
        preview.Float.ShouldBe(1_765_000);
        preview.CashRevenue.ShouldBe(470_000);
        preview.CashOut.ShouldBe(30_000);
        preview.ExpectedCash.ShouldBe(1_765_000 + 470_000 - 30_000);
        preview.Revenue.ShouldBe(585_000);
        preview.RevenueByMethod.Single(p => p.Method == PaymentMethod.BankTransfer).Amount.ShouldBe(25_000);
        preview.RevenueByMethod.Single(p => p.Method == PaymentMethod.MoMo).Amount.ShouldBe(90_000);

        // Đếm 2.180.000 (thiếu 25.000): 4 tờ 500k, 1 tờ 100k, 4 tờ 20k
        var count = CashCounts.Denominations.Select(d => new CashCountLine(d, d switch { 500_000 => 4, 100_000 => 1, 20_000 => 4, _ => 0 })).ToList();
        var closed = await Send(new CloseOutShiftCommand(count));
        closed.CountedCash.ShouldBe(2_180_000);
        closed.Variance.ShouldBe(-25_000);
        closed.CashToHandIn.ShouldBe(2_180_000 - 1_765_000);
        closed.Count.Single(l => l.Denomination == 500_000).Count.ShouldBe(4);
        (await Query(new GetCloseOutQuery())).ShouldBeNull();

        await using var scope = _sp.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<IDocumentRenderer>()
            .RenderPdf(new CloseOutPrint(closed, "Thu ngân"), PaperSize.K80).Length.ShouldBeGreaterThan(1000);
        scope.ServiceProvider.GetRequiredService<IDocumentRenderer>()
            .RenderPdf(new CloseOutPrint(closed, "Thu ngân"), PaperSize.A5).Length.ShouldBeGreaterThan(1000);

        // Ca sau: mở lại ca mới
        (await Send(new EnsureShiftOpenCommand())).ShouldNotBe(shiftId);
    }

    [Fact]
    public async Task Supplier_payment_statement_and_purchase_queries()
    {
        var owner = await Send(new CreateOwnerAccountCommand("di", "Dì Ba", "matkhau123"));
        _user.SignIn(owner);
        var productId = await Send(new CreateProductCommand("DAY25", "Dây điện Cadivi 2.5", "m", [new UnitInput("cuộn", 100)],
            [new PriceInput("m", PriceTier.Retail, 9_000)], []));
        var units = (await Query(new SearchProductsQuery("cadivi"))).Single().Units;
        var roll = units.Single(u => u.Name == "cuộn");
        var supplierId = await Send(new SaveSupplierCommand(null, null, "Cadivi Miền Nam", null, null, null));
        await Send(new OpenShiftCommand(1_000_000));

        var r1 = await Send(new ReceiveGoodsCommand(supplierId, [new ReceiveLine(productId, roll.Id, 3, 650_000)], PaidAmount: 0));
        var r2 = await Send(new ReceiveGoodsCommand(supplierId, [new ReceiveLine(productId, roll.Id, 2, 660_000)], PaidAmount: 320_000, PaymentMethod: PaymentMethod.Cash));
        (await Query(new GetLastPurchaseCostQuery(roll.Id))).ShouldBe(660_000);
        (await Query(new GetPurchaseQuery(r2.ReceiptId)))!.Payable.ShouldBe(1_000_000);
        (await Query(new SearchPurchasesQuery(DateOnly.FromDateTime(DateTime.Now), DateOnly.FromDateTime(DateTime.Now)))).Count.ShouldBe(2);

        var debtor = (await Query(new GetDebtorsQuery(HardwareHub.Domain.Debts.PartyType.Supplier))).ShouldHaveSingleItem();
        debtor.Outstanding.ShouldBe(2_950_000);

        // Trả quá số nợ bị chặn; trả 2.000.000 trừ hết phiếu 1 rồi 50.000 phiếu 2
        await Should.ThrowAsync<DomainException>(() => Send(new PaySupplierCommand(supplierId, 3_000_000, PaymentMethod.Cash)));
        var paid = await Send(new PaySupplierCommand(supplierId, 2_000_000, PaymentMethod.Cash));
        paid.Number.ShouldStartWith("PC-");
        paid.Allocations.Select(a => a.Amount).ShouldBe([1_950_000, 50_000]);

        var today = DateOnly.FromDateTime(DateTime.Now);
        var statement = await Query(new GetDebtStatementQuery(HardwareHub.Domain.Debts.PartyType.Supplier, supplierId, today, today));
        statement.OpeningBalance.ShouldBe(0);
        statement.Lines.Count.ShouldBe(3);
        statement.ClosingBalance.ShouldBe(950_000);
        (await Query(new GetOpenDebtItemsQuery(HardwareHub.Domain.Debts.PartyType.Supplier, supplierId))).ShouldHaveSingleItem().Outstanding.ShouldBe(950_000);

        var slip = (await Query(new GetDebtPaymentQuery(paid.PaymentId)))!;
        slip.BalanceAfter.ShouldBe(950_000);
        (await Query(new GetCurrentShiftQuery()))!.ExpectedCash.ShouldBe(1_000_000 - 320_000 - 2_000_000);

        await using var scope = _sp.CreateAsyncScope();
        var renderer = scope.ServiceProvider.GetRequiredService<IDocumentRenderer>();
        renderer.RenderPdf(new DebtStatementPrint(statement), PaperSize.A4).Length.ShouldBeGreaterThan(1000);
        renderer.RenderImages(new DebtPaymentPrint(slip), PaperSize.K80, 203).ShouldNotBeEmpty();
        renderer.RenderPdf(new PurchasePrint((await Query(new GetPurchaseQuery(r1.ReceiptId)))!), PaperSize.A5).Length.ShouldBeGreaterThan(1000);
    }


    [Fact]
    public async Task Edit_product_units_prices_and_bulk_change()
    {
        var owner = await Send(new CreateOwnerAccountCommand("di", "Dì Ba", "matkhau123"));
        _user.SignIn(owner);
        var steel = await Send(new AddCategoryCommand("Thép xây dựng"));
        var p10 = await Send(new CreateProductCommand("TC10", "Thép cây phi 10", "kg", [new UnitInput("cây", 7.21m)],
            [new PriceInput("kg", PriceTier.Retail, 16_000), new PriceInput("cây", PriceTier.Retail, 115_000)], [], CategoryId: steel));
        var p12 = await Send(new CreateProductCommand("TC12", "Thép cây phi 12", "kg", [], [new PriceInput("kg", PriceTier.Retail, 16_000)], [], CategoryId: steel));
        await Send(new CreateProductCommand("CO21", "Co PVC 21", "cái", [], [new PriceInput("cái", PriceTier.Retail, 3_000)], []));

        // Thêm đơn vị "bó" (10 cây), đổi tên gọi tắt, đặt giá Thợ cho cây
        var d = (await Query(new GetProductDetailQuery(p10)))!;
        await Send(new UpdateProductCommand(p10, d.Name, "sat 10", null, steel, null, 50, "Kho A", true, false, false,
            [.. d.Units.Select(u => new UnitEdit(u.Id, u.Name, u.Factor)), new UnitEdit(null, "bó", 72.1m)], ["893100"]));
        d = (await Query(new GetProductDetailQuery(p10)))!;
        d.Units.Select(u => u.Name).ShouldBe(["kg", "cây", "bó"]);
        (await Query(new SearchProductsQuery("sat 10"))).ShouldHaveSingleItem();
        var bar = d.Units.Single(u => u.Name == "cây").Id;
        var kg = d.Units.Single(u => u.IsBase).Id;

        (await Send(new SetProductPricesCommand(p10, [new PriceChange(bar, PriceTier.Retail, 115_000), new PriceChange(bar, PriceTier.Worker, 110_000)], "Giá thợ"))).ShouldBe(1);

        // Nhà máy tăng 200đ/kg cho cả nhóm thép: giá cây tăng 200 x 7,21 = 1.442 → làm tròn 1.400
        var preview = await Query(new BulkPriceChangeQuery(steel, null, null, [PriceTier.Retail, PriceTier.Worker], 200, null));
        preview.Select(r => r.ProductId).Distinct().Count().ShouldBe(2);
        preview.Single(r => r.ProductUnitId == bar && r.Tier == PriceTier.Retail).NewPrice.ShouldBe(116_400);
        preview.Single(r => r.ProductUnitId == kg).NewPrice.ShouldBe(16_200);
        (await Send(new ApplyBulkPriceChangeCommand(preview, "Nhà máy tăng 200đ/kg"))).ShouldBe(4);

        var after = (await Query(new GetProductDetailQuery(p12)))!;
        after.Prices.Single().Price.ShouldBe(16_200);
        (await Query(new GetPriceHistoryQuery(p10))).Count.ShouldBe(6); // 2 khởi tạo + 1 giá thợ + 3 đổi hàng loạt
    }


    [Fact]
    public async Task Import_products_customers_suppliers_and_opening_stock_from_excel()
    {
        var owner = await Send(new CreateOwnerAccountCommand("di", "Dì Ba", "matkhau123"));
        _user.SignIn(owner);
        await using var scope = _sp.CreateAsyncScope();
        var excel = scope.ServiceProvider.GetRequiredService<ISpreadsheetService>();

        // File "cũ": có tiêu đề cửa hàng ở trên, tên cột viết kiểu khác, số gõ tay kiểu Việt Nam
        SheetData Sheet(IReadOnlyList<SheetColumn> cols, string[] headers, params object?[][] rows)
        {
            var bytes = excel.Write(new ExportTable("Sheet1", "Sổ cũ", null, headers.Select(h => new ExportColumn(h)).ToList(), rows));
            return excel.Read(new MemoryStream(bytes), cols);
        }

        var products = Sheet(ImportTemplates.Products, ["STT", "Mã", "Tên hàng", "Đơn vị tính", "Hệ số", "Giá bán lẻ", "Giá thợ", "Nhóm"],
            [1, "tc10", "Thép cây phi 10", "Kg", null, "16.000", 15500, "Thép"],
            [2, "TC10", "", "Cây", "7,21", "115.000", "110k", null],
            [3, "ONG21", "Ống nhựa Bình Minh 21", "cây", null, 32000, null, "Ống nước"],
            [4, "", "Hàng thiếu mã", "c", null, 1000, null, null],
            [5, "CO21", "Co 21", "c", null, "abc", null, "Ống nước"]);
        products.MissingColumns.ShouldBeEmpty();
        var preview = await Query(new PreviewImportQuery(ImportKind.Products, products.Rows));
        preview.Valid.ShouldBe(3);
        preview.Rows.Count(r => r.Status == RowStatus.Error).ShouldBe(2);
        (await Send(new ImportDataCommand(ImportKind.Products, products.Rows))).Valid.ShouldBe(3);

        var steel = (await Query(new SearchProductsQuery("thep phi 10"))).Single();
        steel.BaseUnit.ShouldBe("kg");
        steel.Units.Single(u => u.Name == "cây").Factor.ShouldBe(7.21m);
        steel.Units.Single(u => u.Name == "cây").RetailPrice.ShouldBe(115_000);
        (await Query(new GetSalePricesQuery(null, [steel.Units.Single(u => u.IsBase).Id])))[steel.Units.Single(u => u.IsBase).Id].Price.ShouldBe(16_000);
        // Nhập lại lần nữa: trùng mã, không nhân đôi
        (await Query(new PreviewImportQuery(ImportKind.Products, products.Rows))).Valid.ShouldBe(0);

        var customers = Sheet(ImportTemplates.Customers, ["Họ tên", "SĐT", "Loại khách", "Còn nợ"],
            ["Anh Tư hồ", "0909 111 222", "thợ", "1.250.000"],
            ["Cty An Phú", "0909111222 / 0283", "Nhà thầu", null],
            ["Chị Năm", null, "VIP", null]);
        var cp = await Query(new PreviewImportQuery(ImportKind.Customers, customers.Rows));
        cp.Rows.Select(r => r.Status).ShouldBe([RowStatus.Ok, RowStatus.Duplicate, RowStatus.Error]);
        await Send(new ImportDataCommand(ImportKind.Customers, customers.Rows));
        var tu = (await Query(new SearchCustomersQuery("anh tu"))).Single();
        tu.Code.ShouldBe("KH0001");
        tu.Tier.ShouldBe(PriceTier.Worker);
        tu.CurrentDebt.ShouldBe(1_250_000);
        tu.CreditLimit.ShouldBe(1_250_000);

        var suppliers = Sheet(ImportTemplates.Suppliers, ["Tên NCC", "Phải trả"], ["Đại lý thép Minh Phát", "45tr"]);
        await Send(new ImportDataCommand(ImportKind.Suppliers, suppliers.Rows));
        (await Query(new SearchSuppliersQuery("minh phat"))).Single().Payable.ShouldBe(45_000_000);

        var stock = Sheet(ImportTemplates.OpeningStock, ["Mã hàng", "ĐVT", "Tồn cuối", "Giá nhập"],
            ["TC10", "cây", 100, 101_000], ["ONG21", null, 40, 25_000], ["XXX", null, 1, 1]);
        var sp = await Query(new PreviewImportQuery(ImportKind.OpeningStock, stock.Rows));
        sp.Valid.ShouldBe(2);
        await Send(new ImportDataCommand(ImportKind.OpeningStock, stock.Rows));
        var item = await Db(db => db.StockItems.SingleAsync(s => s.ProductId == steel.Id));
        item.OnHand.Value.ShouldBe(721m);
        Math.Round(item.AverageCost, 2).ShouldBe(Math.Round(101_000m / 7.21m, 2));
        (await Query(new PreviewImportQuery(ImportKind.OpeningStock, stock.Rows))).Valid.ShouldBe(0);
    }


    [Fact]
    public async Task Reports_compute_gross_profit_stock_aging_and_exports_open()
    {
        var owner = await Send(new CreateOwnerAccountCommand("di", "Dì Ba", "matkhau123"));
        _user.SignIn(owner);
        var productId = await Send(new CreateProductCommand("VAN21", "Van khóa 21", "cái", [],
            [new PriceInput("cái", PriceTier.Retail, 50_000), new PriceInput("cái", PriceTier.Worker, 45_000)], [], MinStock: 10));
        var unitId = (await Query(new SearchProductsQuery("van 21"))).Single().Units.Single().Id;
        var supplierId = await Send(new SaveSupplierCommand(null, null, "NCC Van", null, null, null));
        var worker = await Send(new SaveCustomerCommand(null, null, "Anh Ba thợ", "0911", null, PriceTier.Worker, 1_000_000, 30, null));
        await Send(new OpenShiftCommand(0));
        await Send(new ReceiveGoodsCommand(supplierId, [new ReceiveLine(productId, unitId, 20, 30_000)], PaidAmount: 0));

        await Send(new CheckoutSaleCommand(null, [new CheckoutLine(productId, unitId, 2)], [new CheckoutPayment(PaymentMethod.Cash, 100_000)]));
        await Send(new CheckoutSaleCommand(worker, [new CheckoutLine(productId, unitId, 10)], [new CheckoutPayment(PaymentMethod.BankTransfer, 50_000)]));
        await Send(new RecordExpenseCommand(20_000, "Nước uống"));

        var today = DateOnly.FromDateTime(DateTime.Now);
        var sales = await Query(new SalesReportQuery(today, today));
        sales.Revenue.ShouldBe(100_000 + 450_000);
        sales.Cost.ShouldBe(12 * 30_000);
        sales.GrossProfit.ShouldBe(550_000 - 360_000);
        sales.CashExpenses.ShouldBe(20_000);
        var day = sales.Days.ShouldHaveSingleItem();
        (day.Cash, day.Transfer, day.Debt).ShouldBe((100_000L, 50_000L, 400_000L));
        sales.Products.ShouldHaveSingleItem().BaseQuantity.ShouldBe(12);

        var low = await Query(new StockReportQuery(OnlyLow: true));
        low.ShouldHaveSingleItem().OnHand.ShouldBe(8);
        low[0].Value.ShouldBe(8 * 30_000);

        var aging = await Query(new DebtAgingQuery(HardwareHub.Domain.Debts.PartyType.Customer));
        aging.ShouldHaveSingleItem().Current.ShouldBe(400_000);
        (await Query(new DashboardQuery())).Payables.ShouldBe(600_000);

        foreach (var kind in Enum.GetValues<ExportKind>())
            (await Query(new ExportQuery(kind, today, today))).Content.Length.ShouldBeGreaterThan(3000);
        foreach (var kind in Enum.GetValues<ImportKind>())
        {
            var template = await Query(new GetImportTemplateQuery(kind));
            await using var scope = _sp.CreateAsyncScope();
            var read = scope.ServiceProvider.GetRequiredService<ISpreadsheetService>().Read(new MemoryStream(template.Content), ImportTemplates.For(kind));
            read.MissingColumns.ShouldBeEmpty();
            read.Rows.ShouldNotBeEmpty();
        }
        (await Query(new ExportStatementQuery(HardwareHub.Domain.Debts.PartyType.Customer, worker, today, today))).Content.Length.ShouldBeGreaterThan(3000);

        // Thu ngân không xem được báo cáo lãi
        _user.SignIn(owner with { Roles = Role.Cashier });
        await Should.ThrowAsync<HardwareHub.Application.Abstractions.ForbiddenException>(() => Query(new SalesReportQuery(today, today)));
        (await Query(new StockReportQuery())).Single().Value.ShouldBe(0);
    }


    [Fact]
    public async Task Owner_manages_users_audit_log_records_commands_and_backup_works()
    {
        var owner = await Send(new CreateOwnerAccountCommand("di", "Dì Ba", "matkhau123"));
        _user.SignIn(owner);
        var cashierId = await Send(new SaveUserCommand(null, "Lan", "Chị Lan", Role.Cashier, 5, true, "thungan1"));
        (await Query(new SignInQuery("lan", "thungan1"))).Roles.ShouldBe(Role.Cashier);
        await Should.ThrowAsync<DomainException>(() => Send(new SaveUserCommand(null, "lan", "Trùng", Role.Cashier, 0, true, "abcdef")));
        await Should.ThrowAsync<DomainException>(() => Send(new SaveUserCommand(owner.Id, "di", "Dì Ba", Role.Manager, 100, true, null)));

        // Khóa tài khoản: không đăng nhập được; đổi vai trò và mật khẩu
        await Send(new SaveUserCommand(cashierId, "lan", "Chị Lan", Role.Cashier | Role.Warehouse, 3, false, null));
        await Should.ThrowAsync<HardwareHub.Application.Abstractions.ForbiddenException>(() => Query(new SignInQuery("lan", "thungan1")));
        await Send(new SaveUserCommand(cashierId, "lan", "Chị Lan", Role.Cashier | Role.Warehouse, 3, true, "matkhaumoi"));
        var lan = await Query(new SignInQuery("lan", "matkhaumoi"));
        (await Query(new ListUsersQuery())).Count.ShouldBe(2);

        // Thu ngân không quản lý người dùng được; tự đổi mật khẩu được
        _user.SignIn(lan);
        await Should.ThrowAsync<HardwareHub.Application.Abstractions.ForbiddenException>(() => Send(new SaveUserCommand(null, "x", "X", Role.Owner, 0, true, "123456")));
        await Should.ThrowAsync<HardwareHub.Application.Abstractions.ForbiddenException>(() => Query(new ListUsersQuery()));
        await Should.ThrowAsync<DomainException>(() => Send(new ChangeOwnPasswordCommand("sai", "matkhau3")));
        await Send(new ChangeOwnPasswordCommand("matkhaumoi", "matkhau3"));
        (await Query(new SignInQuery("lan", "matkhau3"))).Id.ShouldBe(cashierId);

        _user.SignIn(owner);
        var today = DateOnly.FromDateTime(DateTime.Now);
        var log = await Query(new SearchAuditQuery(today, today));
        log.Count.ShouldBe(5); // tạo chủ, 3 lần lưu người dùng thành công, đổi mật khẩu; lỗi thì không ghi
        log.ShouldContain(a => a.Action == "ChangeOwnPassword" && a.UserName == "Chị Lan");
        log.ShouldAllBe(a => a.Details == null || !a.Details.Contains("matkhau"));
        (await Query(new SearchAuditQuery(today, today, "Lan"))).ShouldNotBeEmpty();

        await using var scope = _sp.CreateAsyncScope();
        var backup = scope.ServiceProvider.GetRequiredService<IBackupService>();
        var info = await backup.BackupAsync(default);
        File.Exists(info.Path).ShouldBeTrue();
        info.SizeBytes.ShouldBeGreaterThan(100_000);
        backup.List().ShouldContain(b => b.Path == info.Path);
    }


    [Fact]
    public async Task Customer_and_supplier_returns_adjust_stock_debt_cash_and_revenue()
    {
        var owner = await Send(new CreateOwnerAccountCommand("di", "Dì Ba", "matkhau123"));
        _user.SignIn(owner);
        var productId = await Send(new CreateProductCommand("CB16", "CB 16A", "cái", [],
            [new PriceInput("cái", PriceTier.Retail, 100_000)], []));
        var unitId = (await Query(new SearchProductsQuery("cb 16"))).Single().Units.Single().Id;
        var supplierId = await Send(new SaveSupplierCommand(null, null, "Điện Quang", null, null, null));
        var customer = await Send(new SaveCustomerCommand(null, null, "Anh Tư thợ điện", "0909", null, PriceTier.Retail, 5_000_000, 30, null));
        await Send(new OpenShiftCommand(0));
        await Send(new ReceiveGoodsCommand(supplierId, [new ReceiveLine(productId, unitId, 20, 60_000)], PaidAmount: 0));

        // Bán nợ 10 cái, giảm cả đơn 50k → mỗi cái hoàn 95k
        var sale = await Send(new CheckoutSaleCommand(customer, [new CheckoutLine(productId, unitId, 10)], [], OrderDiscount: 50_000));
        sale.Debt.ShouldBe(950_000);
        var returnable = await Query(new GetReturnableInvoiceQuery(sale.InvoiceId));
        var line = returnable.Lines.ShouldHaveSingleItem();
        line.RefundUnitPrice.ShouldBe(95_000);

        // Trả 3 cái trừ nợ (2 nhập lại kho, 1 hỏng)
        var r1 = await Send(new CreateSalesReturnCommand(sale.InvoiceId, null,
            [new ReturnLineRequest(line.InvoiceLineId, 2), new ReturnLineRequest(line.InvoiceLineId, 1, Restock: false)], null, 0, RefundMethod.DebtCredit, "Dư hàng"));
        r1.Refund.ShouldBe(285_000);
        r1.Number.ShouldStartWith("TH-");
        (await Query(new GetCustomerCreditQuery(customer))).CurrentDebt.ShouldBe(950_000 - 285_000);
        (await Db(db => db.StockItems.SingleAsync(s => s.ProductId == productId))).OnHand.Value.ShouldBe(12m);

        // Trả thêm 2 cái lấy tiền mặt, trừ phí 10k; không được trả quá số đã mua
        var r2 = await Send(new CreateSalesReturnCommand(sale.InvoiceId, null, [new ReturnLineRequest(line.InvoiceLineId, 2)], null, 10_000, RefundMethod.Cash, null));
        r2.Refund.ShouldBe(180_000);
        (await Query(new GetCurrentShiftQuery()))!.ExpectedCash.ShouldBe(-180_000);
        await Should.ThrowAsync<DomainException>(() => Send(new CreateSalesReturnCommand(sale.InvoiceId, null,
            [new ReturnLineRequest(line.InvoiceLineId, 6)], null, 0, RefundMethod.Cash, null)));
        (await Query(new GetReturnableInvoiceQuery(sale.InvoiceId))).Lines[0].Remaining.ShouldBe(5);

        // Khách lẻ không trừ nợ được; trả không hóa đơn thì thu ngân cần chủ duyệt
        var walkInSale = await Send(new CheckoutSaleCommand(null, [new CheckoutLine(productId, unitId, 1)], [new CheckoutPayment(PaymentMethod.Cash, 100_000)]));
        var walkInLine = (await Query(new GetReturnableInvoiceQuery(walkInSale.InvoiceId))).Lines[0].InvoiceLineId;
        await Should.ThrowAsync<DomainException>(() => Send(new CreateSalesReturnCommand(walkInSale.InvoiceId, null,
            [new ReturnLineRequest(walkInLine, 1)], null, 0, RefundMethod.DebtCredit, null)));

        var cashierId = await Send(new SaveUserCommand(null, "lan", "Chị Lan", Role.Cashier, 5, true, "thungan1"));
        _user.SignIn(await Query(new SignInQuery("lan", "thungan1")));
        await Send(new OpenShiftCommand(0));
        await Should.ThrowAsync<HardwareHub.Application.Abstractions.ApprovalRequiredException>(() => Send(new CreateSalesReturnCommand(null, customer, [],
            [new FreeReturnLine(productId, unitId, 1, 90_000)], 0, RefundMethod.DebtCredit, "Không còn hóa đơn")));
        await Send(new CreateSalesReturnCommand(null, customer, [], [new FreeReturnLine(productId, unitId, 1, 90_000)], 0, RefundMethod.DebtCredit,
            "Không còn hóa đơn", new ApprovalCredentials("di", "matkhau123")));
        (await Query(new GetCustomerCreditQuery(customer))).CurrentDebt.ShouldBe(950_000 - 285_000 - 90_000);

        // Báo cáo: doanh thu 950k + 100k − 285k − 180k − 90k; giá vốn chỉ trừ phần nhập lại kho
        _user.SignIn(owner);
        var today = DateOnly.FromDateTime(DateTime.Now);
        var report = await Query(new SalesReportQuery(today, today));
        report.Revenue.ShouldBe(950_000 + 100_000 - 285_000 - 180_000 - 90_000);
        report.Cost.ShouldBe(11 * 60_000 - 5 * 60_000);
        report.Days.Single().Returns.ShouldBe(555_000);
        report.Products.Single().BaseQuantity.ShouldBe(11 - 6);

        // Trả NCC 4 cái: trừ kho, giảm nợ phải trả
        var pr = await Send(new CreatePurchaseReturnCommand(supplierId, null, [new SupplierReturnLine(productId, unitId, 4, 60_000)], RefundMethod.DebtCredit, "Hàng lỗi"));
        pr.Number.ShouldStartWith("TN-");
        (await Query(new DashboardQuery())).Payables.ShouldBe(20 * 60_000 - 4 * 60_000);
        (await Db(db => db.StockItems.SingleAsync(s => s.ProductId == productId))).OnHand.Value.ShouldBe(20 - 11 + 5 - 4);
        (await Query(new SearchReturnsQuery(today, today))).Count.ShouldBe(4);
    }


    [Fact]
    public async Task Stock_count_adjusts_by_variance_even_with_sales_during_counting()
    {
        var owner = await Send(new CreateOwnerAccountCommand("di", "Dì Ba", "matkhau123"));
        _user.SignIn(owner);
        var unitOf = new Dictionary<Guid, Guid>();
        async Task<Guid> Product(string code, string name)
        {
            var id = await Send(new CreateProductCommand(code, name, "cây", [], [new PriceInput("cây", PriceTier.Retail, 100_000)], []));
            unitOf[id] = (await Query(new SearchProductsQuery(code))).Single().Units.Single().Id;
            return id;
        }
        var phi10 = await Product("THEP10", "Thép phi 10");
        var phi12 = await Product("THEP12", "Thép phi 12");
        var ong = await Product("ONG27", "Ống PVC 27");
        var supplier = await Send(new SaveSupplierCommand(null, null, "Hòa Phát", null, null, null));
        await Send(new OpenShiftCommand(0));
        await Send(new ReceiveGoodsCommand(supplier, [new ReceiveLine(phi10, unitOf[phi10], 50, 70_000), new ReceiveLine(phi12, unitOf[phi12], 30, 90_000),
            new ReceiveLine(ong, unitOf[ong], 10, 20_000)], PaidAmount: 0));

        // Kiểm riêng thép: chụp phi 10 = 50, phi 12 = 30, không có ống
        var countId = await Send(new StartStockCountCommand(null, null, "thep"));
        var count = await Query(new GetStockCountQuery(countId));
        count.Number.ShouldStartWith("KK-");
        count.Lines.Select(l => l.Code).ShouldBe(["THEP10", "THEP12"]);

        // Đang kiểm vẫn bán 5 cây phi 10
        await Send(new CheckoutSaleCommand(null, [new CheckoutLine(phi10, unitOf[phi10], 5)], [new CheckoutPayment(PaymentMethod.Cash, 500_000)]));

        // Đếm được phi 10 = 48 (thiếu 2 so với lúc chụp), phi 12 = 31 (thừa 1)
        var l10 = count.Lines.Single(l => l.Code == "THEP10").Id;
        var l12 = count.Lines.Single(l => l.Code == "THEP12").Id;
        await Send(new RecordStockCountsCommand(countId, [new CountEntry(l10, 48, "Mất 2 cây"), new CountEntry(l12, 31)]));
        count = await Query(new GetStockCountQuery(countId));
        count.Shortage.ShouldBe(-140_000);
        count.Surplus.ShouldBe(90_000);

        // Quản lý không tự duyệt được, cần chủ
        await Send(new SaveUserCommand(null, "quanly", "Anh Hai", Role.Manager, 5, true, "quanly1"));
        _user.SignIn(await Query(new SignInQuery("quanly", "quanly1")));
        (await Query(new GetStockCountQuery(countId))).Lines.ShouldAllBe(l => l.VarianceValue == 0);
        await Should.ThrowAsync<HardwareHub.Application.Abstractions.ApprovalRequiredException>(() => Send(new ApproveStockCountCommand(countId, null)));
        (await Send(new ApproveStockCountCommand(countId, "Kiểm cuối tháng", new ApprovalCredentials("di", "matkhau123")))).ShouldBe(2);

        // Tồn = hiện tại + chênh lệch: phi 10 = 50 − 5 bán − 2 thiếu = 43; phi 12 = 31; ống không đổi
        _user.SignIn(owner);
        var stock = await Db(db => db.StockItems.ToDictionaryAsync(s => s.ProductId, s => s.OnHand.Value));
        stock[phi10].ShouldBe(43m);
        stock[phi12].ShouldBe(31m);
        stock[ong].ShouldBe(10m);
        (await Db(db => db.StockMovements.CountAsync(m => m.SourceDocumentId == countId))).ShouldBe(2);
        await Should.ThrowAsync<DomainException>(() => Send(new RecordStockCountsCommand(countId, [new CountEntry(l10, 1)])));
        (await Query(new ListStockCountsQuery())).Single().Status.ShouldBe(HardwareHub.Domain.Inventory.StockCountStatus.Approved);

        await using var scope = _sp.CreateAsyncScope();
        var renderer = scope.ServiceProvider.GetRequiredService<IDocumentRenderer>();
        var final = await Query(new GetStockCountQuery(countId));
        renderer.RenderPdf(new StockCountPrint(final, false), PaperSize.A4).Length.ShouldBeGreaterThan(1000);
        renderer.RenderPdf(new StockCountPrint(final, true), PaperSize.A4).Length.ShouldBeGreaterThan(1000);
    }


    [Fact]
    public async Task Quotation_keeps_quoted_price_converts_to_invoice_once_and_prints()
    {
        var owner = await Send(new CreateOwnerAccountCommand("di", "Dì Ba", "matkhau123"));
        _user.SignIn(owner);
        var steel = await Send(new CreateProductCommand("THEP10", "Thép cây phi 10", "cây", [], [new PriceInput("cây", PriceTier.Retail, 110_000)], []));
        var steelUnit = (await Query(new SearchProductsQuery("THEP10"))).Single().Units.Single().Id;
        var pipe = await Send(new CreateProductCommand("ONG21", "Ống PVC 21", "cây", [], [new PriceInput("cây", PriceTier.Retail, 20_000)], []));
        var pipeUnit = (await Query(new SearchProductsQuery("ONG21"))).Single().Units.Single().Id;
        var contractor = await Send(new SaveCustomerCommand(null, null, "Nhà thầu Minh", "0912", null, PriceTier.Retail, 50_000_000, 30, null));

        // Có thép → hiệu lực mặc định 3 ngày; chỉ ống → 15 ngày
        var today = DateOnly.FromDateTime(DateTime.Now);
        var q = await Send(new SaveQuotationCommand(null, contractor,
            [new CheckoutLine(steel, steelUnit, 100), new CheckoutLine(pipe, pipeUnit, 50, LineDiscount: 50_000)], OrderDiscount: 100_000, ShippingFee: 300_000));
        q.Number.ShouldStartWith("BG-");
        q.ValidUntil.ShouldBe(today.AddDays(3));
        q.Total.ShouldBe(11_000_000 + 1_000_000 - 50_000 - 100_000 + 300_000);
        (await Send(new SaveQuotationCommand(null, null, [new CheckoutLine(pipe, pipeUnit, 1)], ContactName: "Anh Bảy"))).ValidUntil.ShouldBe(today.AddDays(15));

        var detail = await Query(new GetQuotationQuery(q.Id));
        detail.State.ShouldBe(QuotationState.Open);
        detail.Lines.Count.ShouldBe(2);
        (await Query(new SearchQuotationsQuery(today, today, "minh"))).ShouldHaveSingleItem().Id.ShouldBe(q.Id);
        await using (var scope = _sp.CreateAsyncScope())
            scope.ServiceProvider.GetRequiredService<IDocumentRenderer>().RenderPdf(new QuotationPrint(detail), PaperSize.A4).Length.ShouldBeGreaterThan(1000);

        // Giá thép tăng sau khi báo; chuyển đơn vẫn giữ giá báo (giá sửa tay = giá báo), chuyển một phần (chỉ thép)
        await Send(new SetProductPricesCommand(steel, [new PriceChange(steelUnit, PriceTier.Retail, 120_000)], "Nhà máy tăng giá"));
        await Send(new OpenShiftCommand(0));
        var supplier = await Send(new SaveSupplierCommand(null, null, "Hòa Phát", null, null, null));
        await Send(new ReceiveGoodsCommand(supplier, [new ReceiveLine(steel, steelUnit, 200, 90_000)], PaidAmount: 0));
        var sale = await Send(new CheckoutSaleCommand(contractor, [new CheckoutLine(steel, steelUnit, 100, UnitPriceOverride: 110_000)], [],
            QuotationId: q.Id));
        sale.Total.ShouldBe(11_000_000);
        var converted = await Query(new GetQuotationQuery(q.Id));
        converted.State.ShouldBe(QuotationState.Converted);
        converted.InvoiceNumber.ShouldBe(sale.Number);

        // Không chuyển đơn lần hai, không sửa được nữa; hóa đơn rollback khi lỗi
        await Should.ThrowAsync<DomainException>(() => Send(new CheckoutSaleCommand(contractor, [new CheckoutLine(steel, steelUnit, 1)], [], QuotationId: q.Id)));
        await Should.ThrowAsync<DomainException>(() => Send(new SaveQuotationCommand(q.Id, contractor, [new CheckoutLine(steel, steelUnit, 1)])));
        (await Query(new SearchInvoicesQuery(today, today))).Count.ShouldBe(1);
    }


    [Fact]
    public async Task Delivery_issues_stock_on_dispatch_supports_split_shortfall_cod_and_cancellation()
    {
        var owner = await Send(new CreateOwnerAccountCommand("di", "Dì Ba", "matkhau123"));
        _user.SignIn(owner);
        var steel = await Send(new CreateProductCommand("THEP10", "Thép cây phi 10", "cây", [], [new PriceInput("cây", PriceTier.Retail, 100_000)], []));
        var steelUnit = (await Query(new SearchProductsQuery("THEP10"))).Single().Units.Single().Id;
        var pipe = await Send(new CreateProductCommand("ONG21", "Ống PVC 21", "cây", [], [new PriceInput("cây", PriceTier.Retail, 20_000)], []));
        var pipeUnit = (await Query(new SearchProductsQuery("ONG21"))).Single().Units.Single().Id;
        var supplier = await Send(new SaveSupplierCommand(null, null, "Hòa Phát", null, null, null));
        await Send(new ReceiveGoodsCommand(supplier, [new ReceiveLine(steel, steelUnit, 200, 80_000), new ReceiveLine(pipe, pipeUnit, 100, 15_000)], PaidAmount: 0));
        await Send(new OpenShiftCommand(0));
        async Task<decimal> OnHand(Guid id) => (await Db(db => db.StockItems.SingleAsync(x => x.ProductId == id))).OnHand.Value;

        // Khách lẻ đặt giao: 100 thép + 50 ống, phí giao 200.000, chưa trả → tài xế thu hộ; giao nhiều đợt nên không lập sẵn phiếu
        var sale = await Send(new CheckoutSaleCommand(null, [new CheckoutLine(steel, steelUnit, 100), new CheckoutLine(pipe, pipeUnit, 50)], [],
            Delivery: new DeliveryRequest(new DeliveryDetails("Công trình 12 Lê Lợi", "Anh Tư", "0909"), Fee: 200_000, PlanAllNow: false)));
        sale.Total.ShouldBe(10_000_000 + 1_000_000 + 200_000);
        sale.Debt.ShouldBe(sale.Total);
        (await OnHand(steel)).ShouldBe(200); // chưa trừ kho khi lập đơn
        var found = (await Query(new SearchProductsQuery("THEP10"))).Single();
        found.AwaitingDelivery.ShouldBe(100);
        found.Available.ShouldBe(100);
        (await Query(new ListAwaitingDeliveryQuery())).ShouldHaveSingleItem().InvoiceId.ShouldBe(sale.InvoiceId);

        // Đợt 1: thép. Không lập quá số còn chờ giao
        var plan = await Query(new GetDeliverableInvoiceQuery(sale.InvoiceId));
        var steelLine = plan.Lines.Single(l => l.ProductName.StartsWith("Thép")).InvoiceLineId;
        var pipeLine = plan.Lines.Single(l => l.ProductName.StartsWith("Ống")).InvoiceLineId;
        await Should.ThrowAsync<DomainException>(() => Send(new PlanDeliveryCommand(sale.InvoiceId, [new DeliveryLineInput(steelLine, 101)],
            new DeliveryDetails("Công trình 12 Lê Lợi"))));
        var first = await Send(new PlanDeliveryCommand(sale.InvoiceId, [new DeliveryLineInput(steelLine, 100)],
            new DeliveryDetails(plan.DefaultAddress ?? "Công trình 12 Lê Lợi", DriverName: "Chú Năm", Vehicle: "Xe tải 1T5"), CodAmount: 5_000_000));
        first.Number.ShouldStartWith("GH-");
        await Send(new DispatchDeliveryCommand(first.Id));
        (await OnHand(steel)).ShouldBe(100);

        // Khách nhận 95 cây, trả lại 5; tài xế thu 5 triệu → nhập lại 5, thu tiền vào ca, trừ nợ hóa đơn
        var firstLine = (await Query(new GetDeliveryQuery(first.Id))).Lines.Single().Id;
        await Send(new ConfirmDeliveryCommand(first.Id, [new DeliveryLineInput(firstLine, 95)], Collected: 5_000_000));
        (await OnHand(steel)).ShouldBe(105);
        (await Query(new GetCurrentShiftQuery()))!.ExpectedCash.ShouldBe(5_000_000);
        var debt = await Db(db => db.DebtItems.SingleAsync(d => d.SourceDocumentId == sale.InvoiceId));
        debt.Outstanding.ShouldBe(new Money(sale.Total - 5_000_000));
        plan = await Query(new GetDeliverableInvoiceQuery(sale.InvoiceId));
        plan.Lines.Single(l => l.InvoiceLineId == steelLine).Remaining.ShouldBe(5);
        (await Query(new SearchProductsQuery("THEP10"))).Single().AwaitingDelivery.ShouldBe(5);

        // Trả hàng đơn giao: chỉ trả được phần khách đã nhận (95 thép), ống chưa giao thì chưa trả được
        var returnable = await Query(new GetReturnableInvoiceQuery(sale.InvoiceId));
        returnable.Lines.Single(l => l.InvoiceLineId == steelLine).ShouldSatisfyAllConditions(
            l => l.Delivered.ShouldBe(95), l => l.Remaining.ShouldBe(95));
        returnable.Lines.Single(l => l.InvoiceLineId == pipeLine).Remaining.ShouldBe(0);
        (await Should.ThrowAsync<DomainException>(() => Send(new CreateSalesReturnCommand(sale.InvoiceId, null,
            [new ReturnLineRequest(steelLine, 96, Restock: false)], null, 0, RefundMethod.Cash, null)))).Message.ShouldContain("đã giao 95");
        await Should.ThrowAsync<DomainException>(() => Send(new CreateSalesReturnCommand(sale.InvoiceId, null,
            [new ReturnLineRequest(pipeLine, 1, Restock: false)], null, 0, RefundMethod.Cash, null)));
        await Send(new CreateSalesReturnCommand(sale.InvoiceId, null, [new ReturnLineRequest(steelLine, 2, Restock: false)], null, 0, RefundMethod.Cash, null));
        (await Query(new GetReturnableInvoiceQuery(sale.InvoiceId))).Lines.Single(l => l.InvoiceLineId == steelLine).Remaining.ShouldBe(93);

        // Đợt 2 lập rồi hủy phiếu; đợt 3 giao nốt 50 ống + 5 thép
        var second = await Send(new PlanDeliveryCommand(sale.InvoiceId, [new DeliveryLineInput(pipeLine, 50)], new DeliveryDetails("Công trình 12 Lê Lợi")));
        await Send(new CancelDeliveryCommand(second.Id));
        var third = await Send(new PlanDeliveryCommand(sale.InvoiceId, [new DeliveryLineInput(pipeLine, 50), new DeliveryLineInput(steelLine, 5)],
            new DeliveryDetails("Công trình 12 Lê Lợi")));
        await Send(new DispatchDeliveryCommand(third.Id));
        (await OnHand(pipe)).ShouldBe(50);
        (await OnHand(steel)).ShouldBe(100);
        await Send(new ConfirmDeliveryCommand(third.Id, []));
        (await Query(new ListAwaitingDeliveryQuery())).ShouldBeEmpty();

        // Đơn khác: xuất kho một phần rồi hủy hóa đơn → kho hoàn đúng phần đã xuất, phiếu hủy theo
        var other = await Send(new CheckoutSaleCommand(null, [new CheckoutLine(steel, steelUnit, 30), new CheckoutLine(pipe, pipeUnit, 20)], [],
            Delivery: new DeliveryRequest(new DeliveryDetails("Hẻm 9"), PlanAllNow: false)));
        var otherSteel = (await Query(new GetDeliverableInvoiceQuery(other.InvoiceId))).Lines.Single(l => l.ProductName.StartsWith("Thép")).InvoiceLineId;
        var partial = await Send(new PlanDeliveryCommand(other.InvoiceId, [new DeliveryLineInput(otherSteel, 30)], new DeliveryDetails("Hẻm 9")));
        await Send(new DispatchDeliveryCommand(partial.Id));
        var partialLine = (await Query(new GetDeliveryQuery(partial.Id))).Lines.Single().Id;
        await Send(new ConfirmDeliveryCommand(partial.Id, [new DeliveryLineInput(partialLine, 20)]));
        (await OnHand(steel)).ShouldBe(80);
        var pending = await Send(new PlanDeliveryCommand(other.InvoiceId, [new DeliveryLineInput(otherSteel, 10)], new DeliveryDetails("Hẻm 9")));
        await Send(new DispatchDeliveryCommand(pending.Id));
        (await OnHand(steel)).ShouldBe(70);
        await Send(new CancelInvoiceCommand(other.InvoiceId, "Khách hủy công trình"));
        (await OnHand(steel)).ShouldBe(100);
        (await OnHand(pipe)).ShouldBe(50);
        (await Query(new GetDeliveryQuery(pending.Id))).Status.ShouldBe(DeliveryStatus.Cancelled);

        // Đơn giao lập sẵn một phiếu cho toàn bộ hàng, khách lẻ thì thu hộ bằng phần chưa trả
        var full = await Send(new CheckoutSaleCommand(null, [new CheckoutLine(pipe, pipeUnit, 10)], [new CheckoutPayment(PaymentMethod.Cash, 50_000)],
            Delivery: new DeliveryRequest(new DeliveryDetails("Hẻm 5 Trần Phú"))));
        var auto = (await Query(new SearchDeliveriesQuery(DateOnly.FromDateTime(DateTime.Today), DateOnly.FromDateTime(DateTime.Today))))
            .Single(d => d.InvoiceNumber == full.Number);
        auto.Status.ShouldBe(DeliveryStatus.Planned);
        auto.CodAmount.ShouldBe(150_000);
        await using (var scope = _sp.CreateAsyncScope())
            scope.ServiceProvider.GetRequiredService<IDocumentRenderer>()
                .RenderPdf(new DeliveryPrint(await Query(new GetDeliveryQuery(auto.Id))), PaperSize.A5).Length.ShouldBeGreaterThan(1000);
    }

    [Fact]
    public async Task Sample_data_loads_cleanly_with_six_digit_codes_by_category()
    {
        _user.SignIn(await Send(new CreateOwnerAccountCommand("chu", "Chủ", "matkhau123")));

        var products = await Send(new ImportDataCommand(ImportKind.Products, SampleData.ProductRows()));
        products.Rows.ShouldAllBe(r => r.Status == RowStatus.Ok);
        (await Send(new ImportDataCommand(ImportKind.Suppliers, SampleData.SupplierRows()))).Valid.ShouldBe(SampleData.Suppliers.Count);
        var stock = await Send(new ImportDataCommand(ImportKind.OpeningStock, SampleData.OpeningStockRows()));
        stock.Rows.ShouldAllBe(r => r.Status == RowStatus.Ok && r.Message == null);

        var codes = await Db(db => db.Products.Select(p => p.Code).ToListAsync());
        codes.Count.ShouldBe(SampleData.ProductCount);
        codes.ShouldAllBe(c => c.Length == 6 && c.All(char.IsAsciiDigit));
        var categories = await Db(db => db.Categories.ToListAsync());
        categories.ShouldAllBe(c => c.CodePrefix != null);
        var steel = categories.Single(c => c.CodePrefix == "10");
        steel.Name.ShouldBe("Thép xây dựng");
        (await Query(new SearchProductsQuery("100003"))).ShouldHaveSingleItem().Units.Single(u => u.Name == "cây").RetailPrice.ShouldBe(116_000);

        // Quét/nhập mã 6 số ở màn hình bán hàng: khớp đúng mã, không khớp một phần.
        (await Query(new FindProductByScanQuery(" 100003 "))).ShouldNotBeNull().Product.Code.ShouldBe("100003");
        (await Query(new FindProductByScanQuery("10000"))).ShouldBeNull();

        // Bỏ trống mã khi thêm hàng: tự cấp số kế tiếp trong nhóm
        var lastSteel = codes.Where(c => c.StartsWith("10")).Max()!;
        var newId = await Send(new CreateProductCommand("", "Thép vằn D22 Pomina CB400", "kg", [], [], [], CategoryId: steel.Id));
        (await Db(db => db.Products.Where(p => p.Id == newId).Select(p => p.Code).SingleAsync()))
            .ShouldBe("10" + (int.Parse(lastSteel[2..]) + 1).ToString("D4"));

        // Nhóm mới nhận đầu mã kế tiếp sau đầu mã lớn nhất
        var paintId = await Send(new AddCategoryCommand("Thiết bị năng lượng mặt trời"));
        (await Db(db => db.Categories.Where(c => c.Id == paintId).Select(c => c.CodePrefix).SingleAsync())).ShouldBe("51");
    }

    [Fact]
    public async Task Legacy_pbkdf2_password_is_upgraded_to_argon2id_on_sign_in()
    {
        var salt = System.Security.Cryptography.RandomNumberGenerator.GetBytes(16);
        var hash = System.Security.Cryptography.Rfc2898DeriveBytes.Pbkdf2("matkhau123", salt, 100_000,
            System.Security.Cryptography.HashAlgorithmName.SHA256, 32);
        var legacy = $"v1.100000.{Convert.ToBase64String(salt)}.{Convert.ToBase64String(hash)}";
        await Db(async db =>
        {
            db.Users.Add(User.Create("chu", "Chủ", legacy, Role.Owner));
            return await db.SaveChangesAsync();
        });

        await Should.ThrowAsync<ForbiddenException>(() => Query(new SignInQuery("chu", "saimatkhau")));
        (await Db(db => db.Users.Select(u => u.PasswordHash).SingleAsync())).ShouldBe(legacy);

        (await Query(new SignInQuery("chu", "matkhau123"))).Username.ShouldBe("chu");
        var upgraded = await Db(db => db.Users.Select(u => u.PasswordHash).SingleAsync());
        upgraded.ShouldStartWith("$argon2id$v=19$m=65536,t=3,p=4$");

        (await Query(new SignInQuery("chu", "matkhau123"))).Username.ShouldBe("chu");
        (await Db(db => db.Users.Select(u => u.PasswordHash).SingleAsync())).ShouldBe(upgraded);
    }

    private sealed class TestUser : ICurrentUser
    {
        private SignedInUser? _user;
        public void SignIn(SignedInUser user) => _user = user;
        public Guid UserId => _user?.Id ?? Guid.Empty;
        public string DisplayName => _user?.DisplayName ?? "test";
        public Role Roles => _user?.Roles ?? Role.None;
        public decimal MaxDiscountPercent => _user?.MaxDiscountPercent ?? 0;
        public bool IsAuthenticated => _user is not null;
    }
}
