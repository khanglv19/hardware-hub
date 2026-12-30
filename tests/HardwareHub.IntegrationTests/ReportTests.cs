using HardwareHub.Application.Catalog;
using HardwareHub.Application.Identity;
using HardwareHub.Application.Inventory;
using HardwareHub.Application.Partners;
using HardwareHub.Application.Purchasing;
using HardwareHub.Application.Reports;
using HardwareHub.Application.Sales;
using HardwareHub.Domain.Common;
using HardwareHub.Domain.Inventory;
using HardwareHub.Domain.Pricing;
using HardwareHub.Domain.Sales;
using Microsoft.EntityFrameworkCore;

namespace HardwareHub.IntegrationTests;

/// <summary>Báo cáo cộng thẳng trên SQL Server phải ra đúng số mà quy tắc ở Domain tính, kể cả cách làm tròn từng dòng.</summary>
public sealed class ReportTests() : ApplicationTest("HardwareHub_Report")
{
    private static readonly DateOnly Today = DateOnly.FromDateTime(ShopTime.Now);

    [Fact]
    public async Task Reports_match_the_domain_rules_line_by_line()
    {
        var owner = await Send(new CreateOwnerAccountCommand("di", "Dì Ba", "matkhau123"));
        Current.SignIn(owner.User);
        await OpenShift(0);
        // Số lẻ cố ý: 0,125 kg × 12.300đ = 1.537,5đ và 0,125 × 8.100đ = 1.012,5đ, đúng chỗ làm tròn lên hay xuống
        var (nail, kg, box) = await NewProduct("DINH", "Đinh 5 phân", "kg", 12_300, new UnitInput("thùng", 18.333m), 200_000);
        var (pipe, bar, _) = await NewProduct("ONG", "Ống 21", "cây", 27_900);
        var (free, piece, _) = await NewProduct("TANG", "Hàng tặng kèm", "cái", 5_000);
        await NewProduct("CHUANHAP", "Chưa nhập lần nào", "cái", 1_000);
        var supplier = await Send(new SaveSupplierCommand(null, null, "Kho Tân", null, null, null));
        await Send(new ReceiveGoodsCommand(supplier,
            [new ReceiveLine(nail, kg, 60.5m, 8_100), new ReceiveLine(pipe, bar, 12, 21_000), new ReceiveLine(free, piece, 3, 0)], PaidAmount: 0));
        var worker = await Send(new SaveCustomerCommand(null, null, "Anh Bảy", "0911", null, PriceTier.Retail, 9_000_000, 30, null));

        await Sell(null, [(nail, kg, 0.125m), (pipe, bar, 1)], [new CheckoutPayment(PaymentMethod.Cash, 29_000)]);
        var credit = await Sell(worker, [(nail, box!.Value, 1.5m), (pipe, bar, 3), (free, piece, 2)],
            [new CheckoutPayment(PaymentMethod.Cash, 40_000), new CheckoutPayment(PaymentMethod.BankTransfer, 60_000)]);
        var cancelled = await Sell(worker, [(pipe, bar, 2)], []);
        await Send(new CancelInvoiceCommand(cancelled.InvoiceId, "Bấm nhầm khách"));
        var lines = (await Query(new GetReturnableInvoiceQuery(credit.InvoiceId))).Lines;
        await Send(new CreateSalesReturnCommand(credit.InvoiceId, null,
            [new ReturnLineRequest(lines[0].InvoiceLineId, 0.333m), new ReturnLineRequest(lines[1].InvoiceLineId, 1)], null, 3_000, RefundMethod.DebtCredit, "Dư"));

        var (invoices, returns, movements) = await Db(async db => (await db.SalesInvoices.AsNoTracking().ToListAsync(),
            await db.SalesReturns.AsNoTracking().ToListAsync(), await db.StockMovements.AsNoTracking().ToListAsync()));
        var done = invoices.Where(i => i.Status == SalesInvoiceStatus.Completed).ToList();
        var back = returns.Single();
        long Cost(StockMovementType type, Guid? product = null) => movements
            .Where(m => m.Type == type && (product is null || m.ProductId == product) && m.SourceDocumentId != cancelled.InvoiceId).Sum(m => m.CostAmount.Amount);

        var report = await Query(new SalesReportQuery(Today, Today));
        var day = report.Days.ShouldHaveSingleItem();
        day.Date.ShouldBe(Today);
        day.Invoices.ShouldBe(2);
        report.CancelledInvoices.ShouldBe(1);
        day.Returns.ShouldBe(back.RefundAmount.Amount);
        day.Revenue.ShouldBe(done.Sum(i => i.Total.Amount) - back.RefundAmount.Amount);
        day.Cost.ShouldBe(-Cost(StockMovementType.Sale) - Cost(StockMovementType.SaleReturn));
        day.GrossProfit.ShouldBe(day.Revenue - day.Cost);
        day.Discounts.ShouldBe(done.Sum(i => i.Lines.Sum(l => l.Discount.Amount) + i.OrderDiscount.Amount));
        (day.Cash, day.Transfer).ShouldBe((69_000L, 60_000L));
        day.Debt.ShouldBe(done.Sum(i => i.DebtAmount.Amount));

        report.Products.Select(p => p.Code).ShouldBe(report.Products.OrderByDescending(p => p.Revenue).Select(p => p.Code));
        report.Products.Count.ShouldBe(3);
        foreach (var row in report.Products)
        {
            var sold = done.SelectMany(i => i.Lines).Where(l => l.ProductId == row.ProductId).ToList();
            var returned = back.Lines.Where(l => l.ProductId == row.ProductId).ToList();
            var share = (decimal)back.RefundAmount.Amount / back.GoodsAmount.Amount;
            row.BaseQuantity.ShouldBe(sold.Sum(l => l.BaseQuantity.Value) - returned.Sum(l => l.BaseQuantity.Value));
            row.Revenue.ShouldBe(sold.Sum(l => l.Amount.Amount) - returned.Sum(l => (long)Math.Round(l.Amount.Amount * share)));
            row.Cost.ShouldBe(-Cost(StockMovementType.Sale, row.ProductId) - Cost(StockMovementType.SaleReturn, row.ProductId));
            row.MissingCost.ShouldBe(row.ProductId == free);
        }
        var nails = report.Products.Single(p => p.ProductId == nail);
        (nails.Code, nails.Name, nails.BaseUnit).ShouldBe(("DINH", "Đinh 5 phân", "kg"));

        // Tổng quan dùng cách tính gọn hơn nhưng phải ra cùng số với các báo cáo đầy đủ
        var stock = await Query(new StockReportQuery());
        stock.Count.ShouldBe(4);
        stock.Single(s => s.Code == "CHUANHAP").OnHand.ShouldBe(0);
        var board = await Query(new DashboardQuery());
        (board.TodayRevenue, board.TodayInvoices, board.TodayGrossProfit).ShouldBe((day.Revenue, 2, day.GrossProfit));
        (board.StockValue, board.LowStockCount, board.NegativeStockCount).ShouldBe((stock.Sum(s => s.Value), stock.Count(s => s.IsLow), 0));
        board.MonthMissingCost.ShouldBe(1);
        (await Query(new StockReportQuery(OnlyLow: true))).ShouldBe(stock.Where(s => s.IsLow));

        var listed = await Query(new SearchInvoicesQuery(Today, Today));
        listed.Select(i => i.Id).ShouldBe(invoices.OrderByDescending(i => i.CompletedAt).Select(i => i.Id));
        foreach (var row in listed)
        {
            var invoice = invoices.Single(i => i.Id == row.Id);
            (row.Total, row.Paid, row.Debt).ShouldBe((invoice.Total.Amount, invoice.PaidAmount.Amount, invoice.DebtAmount.Amount));
            (row.Number, row.Status, row.CashierName).ShouldBe((invoice.Number, invoice.Status, "Dì Ba"));
        }
        listed.Count(i => i.CustomerName == "Anh Bảy").ShouldBe(2);
        (await Query(new SearchInvoicesQuery(Today, Today, worker, Take: 1))).ShouldHaveSingleItem().Id.ShouldBe(cancelled.InvoiceId);
        (await Query(new SearchInvoicesQuery(Today, Today, Number: ".0002"))).ShouldHaveSingleItem().Id.ShouldBe(credit.InvoiceId);
        (await Query(new SearchInvoicesQuery(Today, Today, Number: "%"))).ShouldBeEmpty();
    }

    [Fact]
    public async Task Stock_count_list_shows_counted_and_different_lines()
    {
        var owner = await Send(new CreateOwnerAccountCommand("di", "Dì Ba", "matkhau123"));
        Current.SignIn(owner.User);
        foreach (var code in (string[])["A", "B", "C"]) await NewProduct(code, "Hàng " + code, "cái", 1_000);
        var id = await Send(new StartStockCountCommand(null, null, null));
        var lines = (await Query(new GetStockCountQuery(id))).Lines;
        await Send(new RecordStockCountsCommand(id, [new CountEntry(lines[0].Id, 0), new CountEntry(lines[1].Id, 4)]));

        var row = (await Query(new ListStockCountsQuery())).ShouldHaveSingleItem();
        (row.Id, row.Lines, row.Counted, row.Variances).ShouldBe((id, 3, 2, 1));
    }

    private async Task<(Guid Id, Guid Base, Guid? Other)> NewProduct(string code, string name, string unit, long price, UnitInput? other = null, long otherPrice = 0)
    {
        var id = await Send(new CreateProductCommand(code, name, unit, other is null ? [] : [other],
            other is null ? [new PriceInput(unit, PriceTier.Retail, price)] : [new PriceInput(unit, PriceTier.Retail, price), new PriceInput(other.Name, PriceTier.Retail, otherPrice)], []));
        var units = await Db(db => db.Products.AsNoTracking().Where(p => p.Id == id).Select(p => p.Units).SingleAsync());
        return (id, units.Single(u => u.IsBase).Id, units.FirstOrDefault(u => !u.IsBase)?.Id);
    }
}
