using Microsoft.EntityFrameworkCore;
using HardwareHub.Application.Reports;
using HardwareHub.Domain.Cash;
using HardwareHub.Domain.Common;
using HardwareHub.Domain.Debts;
using HardwareHub.Domain.Inventory;
using HardwareHub.Domain.Sales;
using HardwareHub.Infrastructure.Persistence;

namespace HardwareHub.Infrastructure.ReadServices;

internal sealed class ReportReadService(HardwareHubDbContext db) : IReportReadService
{
    private sealed record ProductSold(Guid ProductId, [property: Precision(18, Domain.Common.Quantity.Scale)] decimal Quantity, long Amount);
    private sealed record CostOfSales(DateOnly? Day, Guid? ProductId, long Cost, bool Missing);

    public async Task<IReadOnlyList<StockRow>> GetStockAsync(string[] terms, Guid? categoryId, bool onlyLow, CancellationToken ct)
    {
        var q = db.Products.AsNoTracking().Where(p => !p.IsDiscontinued);
        if (categoryId is { } c) q = q.Where(p => p.CategoryId == c);
        foreach (var t in terms) q = q.Where(p => p.SearchKey.Contains(t));
        var rows = await q.OrderBy(p => p.Code)
            .LeftJoin(db.StockItems, p => p.Id, s => s.ProductId, (p, s) => new
            {
                p.Id, p.Code, p.Name, p.MinStock, OnHand = (Quantity?)s!.OnHand, AverageCost = (decimal?)s.AverageCost,
                Category = db.Categories.Where(x => x.Id == p.CategoryId).Select(x => x.Name).FirstOrDefault(),
                BaseUnit = p.Units.Where(u => u.IsBase).Select(u => u.Name).First(),
            }).ToListAsync(ct);

        var stock = rows.Select(r => StockRow.Of(r.Id, r.Code, r.Name, r.Category, r.BaseUnit, r.OnHand?.Value ?? 0, r.MinStock.Value, r.AverageCost ?? 0));
        return (onlyLow ? stock.Where(r => r.IsLow || r.IsNegative) : stock).ToList();
    }

    public async Task<StockTotals> GetStockTotalsAsync(CancellationToken ct)
    {
        var rows = await db.Products.AsNoTracking().Where(p => !p.IsDiscontinued)
            .LeftJoin(db.StockItems, p => p.Id, s => s.ProductId, (p, s) => new { p.MinStock, OnHand = (Quantity?)s!.OnHand, AverageCost = (decimal?)s.AverageCost })
            .ToListAsync(ct);
        return StockTotals.Of(rows.Select(r => StockRow.Of(Guid.Empty, "", "", null, "", r.OnHand?.Value ?? 0, r.MinStock.Value, r.AverageCost ?? 0)));
    }

    public async Task<SalesReport> GetSalesAsync(DateOnly from, DateOnly to, CancellationToken ct)
    {
        var (start, end) = Range(from, to);
        var returns = await ReturnsAsync(start, end, ct);
        var costs = await CostsAsync(start, end, ct);
        var days = await DaysAsync(start, end, returns, costs, ct);

        var sold = await db.Database.SqlQuery<ProductSold>($"""
            SELECT l.ProductId, SUM(CAST(ROUND(l.Quantity * l.ConversionFactor, 3) AS decimal(18, 3))) AS Quantity,
                SUM(CAST(ROUND(l.Quantity * l.UnitPrice, 0) AS bigint) - l.Discount) AS Amount
            FROM sales.SalesInvoices i JOIN sales.SalesInvoiceLines l ON l.SalesInvoiceId = i.Id
            WHERE i.Status = {(int)SalesInvoiceStatus.Completed} AND i.CompletedAt >= {start} AND i.CompletedAt < {end}
            GROUP BY l.ProductId
            OPTION (LOOP JOIN)
            """).ToDictionaryAsync(x => x.ProductId, ct);
        // Tiền hoàn chia cho từng dòng hàng trả theo tỷ lệ, vì phiếu trả có thể trừ phí
        var returned = returns.SelectMany(r => r.Lines.Select(l => (l.ProductId, Quantity: l.BaseQuantity.Value,
                Amount: (long)Math.Round(l.Amount.Amount * (r.GoodsAmount.IsZero ? 0m : (decimal)r.RefundAmount.Amount / r.GoodsAmount.Amount)))))
            .ToLookup(x => x.ProductId);
        var ids = sold.Keys.Union(returned.Select(g => g.Key)).ToList();
        var names = await db.Products.AsNoTracking().Where(p => EF.Parameter(ids).Contains(p.Id))
            .Select(p => new { p.Id, p.Code, p.Name, Unit = p.Units.Where(u => u.IsBase).Select(u => u.Name).First() }).ToListAsync(ct);
        var costOf = costs.Where(c => c.ProductId is not null).ToDictionary(c => c.ProductId!.Value);
        var products = names.Select(p =>
        {
            var s = sold.GetValueOrDefault(p.Id);
            var cost = costOf.GetValueOrDefault(p.Id);
            var revenue = (s?.Amount ?? 0) - returned[p.Id].Sum(x => x.Amount);
            return new ProductSalesRow(p.Id, p.Code, p.Name, p.Unit, (s?.Quantity ?? 0) - returned[p.Id].Sum(x => x.Quantity),
                revenue, cost?.Cost ?? 0, revenue - (cost?.Cost ?? 0)) { MissingCost = cost?.Missing ?? false };
        }).OrderByDescending(r => r.Revenue).ThenBy(r => r.Code).ToList();

        var cancelled = await db.SalesInvoices.CountAsync(i => i.Status == SalesInvoiceStatus.Cancelled && i.CompletedAt >= start && i.CompletedAt < end, ct);
        var expenses = await db.Set<CashTransaction>().AsNoTracking()
            .Where(t => t.Category == CashCategory.Expense && t.OccurredAt >= start && t.OccurredAt < end)
            .Select(t => new { t.Direction, t.Amount }).ToListAsync(ct);
        return new SalesReport(from, to, days, products, cancelled, expenses.Sum(e => e.Direction == CashDirection.Out ? e.Amount.Amount : -e.Amount.Amount), true);
    }

    public async Task<SalesDays> GetSalesDaysAsync(DateOnly from, DateOnly to, CancellationToken ct)
    {
        var (start, end) = Range(from, to);
        var costs = await CostsAsync(start, end, ct);
        return new SalesDays(await DaysAsync(start, end, await ReturnsAsync(start, end, ct), costs, ct), costs.Count(c => c is { ProductId: not null, Missing: true }));
    }

    private static (DateTime Start, DateTime End) Range(DateOnly from, DateOnly to) => (from.ToDateTime(TimeOnly.MinValue), to.AddDays(1).ToDateTime(TimeOnly.MinValue));

    /// <summary>Hàng khách trả trong kỳ: giảm doanh thu theo tiền hoàn, giảm giá vốn theo phần nhập lại kho.</summary>
    private Task<List<SalesReturn>> ReturnsAsync(DateTime start, DateTime end, CancellationToken ct) =>
        db.SalesReturns.AsNoTracking().Where(r => r.ReturnedAt >= start && r.ReturnedAt < end).ToListAsync(ct);

    /// <summary>
    /// Giá vốn hàng bán đã trừ phần khách trả nhập lại kho, một dòng cho mỗi ngày và một dòng cho mỗi mặt hàng.
    /// Tính bằng số lượng đã xuất × giá vốn bình quân lúc xuất, ghi sẵn trên sổ kho (xuất là số âm, nhập lại là số dương).
    /// LOOP JOIN: để tự chọn thì SQL Server đọc hết sổ kho nhiều năm rồi mới lọc, chậm hơn nhiều với kỳ một ngày đến một quý.
    /// </summary>
    private Task<List<CostOfSales>> CostsAsync(DateTime start, DateTime end, CancellationToken ct) => db.Database.SqlQuery<CostOfSales>($"""
        SELECT d.Day, m.ProductId, -SUM(c.Amount) AS Cost, CAST(MAX(CASE WHEN m.Type = {(int)StockMovementType.Sale} AND c.Amount = 0 THEN 1 ELSE 0 END) AS bit) AS Missing
        FROM (SELECT Id, CAST(CompletedAt AS date) AS Day, {(int)StockMovementType.Sale} AS Type FROM sales.SalesInvoices
              WHERE Status = {(int)SalesInvoiceStatus.Completed} AND CompletedAt >= {start} AND CompletedAt < {end}
              UNION ALL
              SELECT Id, CAST(ReturnedAt AS date), {(int)StockMovementType.SaleReturn} FROM sales.SalesReturns WHERE ReturnedAt >= {start} AND ReturnedAt < {end}) d
        JOIN inventory.StockMovements m ON m.SourceDocumentId = d.Id AND m.Type = d.Type
        CROSS APPLY (SELECT CAST(ROUND(m.Quantity * m.UnitCost, 0) AS bigint) AS Amount) c
        GROUP BY GROUPING SETS ((d.Day), (m.ProductId))
        OPTION (LOOP JOIN)
        """).ToListAsync(ct);

    private async Task<IReadOnlyList<SalesDayRow>> DaysAsync(DateTime start, DateTime end, List<SalesReturn> returns, List<CostOfSales> costs, CancellationToken ct)
    {
        // Ngày viết thẳng vào câu lệnh để SQL Server chọn cách đọc theo đúng độ dài kỳ: một ngày và cả năm cần hai cách khác nhau
        var sales = await db.InvoiceAmounts()
            .Where(i => i.Status == SalesInvoiceStatus.Completed && i.CompletedAt >= EF.Constant(start) && i.CompletedAt < EF.Constant(end))
            .GroupBy(i => i.CompletedAt!.Value.Date)
            .Select(g => new
            {
                Day = g.Key, Count = g.Count(), Total = g.Sum(i => i.Total), Discount = g.Sum(i => i.Discount), Cash = g.Sum(i => i.PaidInCash),
                Paid = g.Sum(i => i.Paid), Debt = g.Sum(i => i.Total > i.Paid ? i.Total - i.Paid : 0),
            }).ToDictionaryAsync(d => DateOnly.FromDateTime(d.Day), ct);
        var returned = returns.GroupBy(r => DateOnly.FromDateTime(r.ReturnedAt)).ToDictionary(g => g.Key, g => g.Sum(r => r.RefundAmount.Amount));
        var costOf = costs.Where(c => c.Day is not null).ToDictionary(c => c.Day!.Value, c => c.Cost);

        return sales.Keys.Union(returned.Keys).Order().Select(day =>
        {
            var s = sales.GetValueOrDefault(day);
            var back = returned.GetValueOrDefault(day);
            var revenue = (s?.Total ?? 0) - back;
            var cost = costOf.GetValueOrDefault(day);
            return new SalesDayRow(day, s?.Count ?? 0, revenue, s?.Discount ?? 0, cost, revenue - cost, s?.Cash ?? 0, (s?.Paid ?? 0) - (s?.Cash ?? 0), s?.Debt ?? 0, back);
        }).ToList();
    }

    public async Task<IReadOnlyList<DebtAgingRow>> GetDebtAgingAsync(PartyType type, DateOnly today, CancellationToken ct)
    {
        var items = await db.OpenDebts(type).ToListAsync(ct);
        var ids = items.Select(i => i.PartyId).Distinct().ToList();
        var parties = await (type == PartyType.Customer
            ? db.Customers.Where(c => EF.Parameter(ids).Contains(c.Id)).Select(c => new { c.Id, c.Code, c.Name, c.Phone })
            : db.Suppliers.Where(s => EF.Parameter(ids).Contains(s.Id)).Select(s => new { s.Id, s.Code, s.Name, s.Phone })).ToDictionaryAsync(p => p.Id, ct);

        return items.GroupBy(i => i.PartyId).Select(g =>
        {
            long Bucket(int min, int max) => g.Where(i => Age(i) >= min && Age(i) <= max).Sum(i => i.Outstanding);
            int Age(OpenDebt i) => today.DayNumber - DateOnly.FromDateTime(i.IncurredAt).DayNumber;
            var p = parties.GetValueOrDefault(g.Key);
            return new DebtAgingRow(g.Key, p?.Code ?? "", p?.Name ?? "?", p?.Phone, g.Sum(i => i.Outstanding),
                Bucket(int.MinValue, 30), Bucket(31, 60), Bucket(61, 90), Bucket(91, int.MaxValue),
                g.Where(i => i.IsOverdue(today)).Sum(i => i.Outstanding));
        }).OrderByDescending(r => r.Overdue).ThenByDescending(r => r.Total).ToList();
    }
}
