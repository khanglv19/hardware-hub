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
    public async Task<IReadOnlyList<StockRow>> GetStockAsync(string[] terms, Guid? categoryId, bool onlyLow, CancellationToken ct)
    {
        var q = db.Products.AsNoTracking().Where(p => !p.IsDiscontinued);
        if (categoryId is { } c) q = q.Where(p => p.CategoryId == c);
        foreach (var t in terms) q = q.Where(p => p.SearchKey.Contains(t));
        var products = await q.OrderBy(p => p.Code).ToListAsync(ct);
        var ids = products.Select(p => p.Id).ToList();
        var stock = await db.StockItems.AsNoTracking().Where(s => ids.Contains(s.ProductId)).ToDictionaryAsync(s => s.ProductId, ct);
        var categories = await db.Categories.AsNoTracking().ToDictionaryAsync(x => x.Id, x => x.Name, ct);

        var rows = products.Select(p =>
        {
            var s = stock.GetValueOrDefault(p.Id);
            var onHand = s?.OnHand.Value ?? 0;
            var avg = s?.AverageCost ?? 0;
            return new StockRow(p.Id, p.Code, p.Name, p.CategoryId is { } cid ? categories.GetValueOrDefault(cid) : null,
                p.Units.Single(u => u.IsBase).Name, onHand, p.MinStock.Value, avg, (long)Math.Round(Math.Max(0, onHand) * avg),
                p.MinStock.Value > 0 && onHand <= p.MinStock.Value, onHand < 0);
        });
        return (onlyLow ? rows.Where(r => r.IsLow || r.IsNegative) : rows).ToList();
    }

    public async Task<SalesReport> GetSalesAsync(DateOnly from, DateOnly to, CancellationToken ct)
    {
        var start = from.ToDateTime(TimeOnly.MinValue);
        var end = to.AddDays(1).ToDateTime(TimeOnly.MinValue);
        var invoices = await db.SalesInvoices.AsNoTracking()
            .Where(i => (i.Status == SalesInvoiceStatus.Completed || i.Status == SalesInvoiceStatus.Cancelled) && i.CompletedAt >= start && i.CompletedAt < end)
            .ToListAsync(ct);
        var done = invoices.Where(i => i.Status == SalesInvoiceStatus.Completed).ToList();
        var ids = done.Select(i => i.Id).ToList();

        // Giá vốn hàng bán = số lượng đã xuất × giá vốn bình quân lúc xuất (ghi sẵn trên sổ kho).
        var movements = await db.StockMovements.AsNoTracking()
            .Where(m => m.Type == StockMovementType.Sale && m.SourceDocumentId != null && ids.Contains(m.SourceDocumentId.Value))
            .ToListAsync(ct);
        var costByInvoice = movements.GroupBy(m => m.SourceDocumentId!.Value).ToDictionary(g => g.Key, g => -g.Sum(m => m.CostAmount.Amount));
        var costByProduct = movements.GroupBy(m => m.ProductId).ToDictionary(g => g.Key, g => -g.Sum(m => m.CostAmount.Amount));

        var missingCost = movements.Where(m => m.CostAmount.IsZero).Select(m => m.ProductId).ToHashSet();

        // Hàng khách trả trong kỳ: giảm doanh thu theo tiền hoàn, giảm giá vốn theo phần nhập lại kho
        var returns = await db.SalesReturns.AsNoTracking().Where(r => r.ReturnedAt >= start && r.ReturnedAt < end).ToListAsync(ct);
        var returnIds = returns.Select(r => r.Id).ToList();
        var restocked = await db.StockMovements.AsNoTracking()
            .Where(m => m.Type == StockMovementType.SaleReturn && m.SourceDocumentId != null && returnIds.Contains(m.SourceDocumentId.Value))
            .ToListAsync(ct);
        var restockByReturn = restocked.GroupBy(m => m.SourceDocumentId!.Value).ToDictionary(g => g.Key, g => g.Sum(m => m.CostAmount.Amount));
        var restockByProduct = restocked.GroupBy(m => m.ProductId).ToDictionary(g => g.Key, g => g.Sum(m => m.CostAmount.Amount));

        var dates = done.Select(i => DateOnly.FromDateTime(i.CompletedAt!.Value))
            .Concat(returns.Select(r => DateOnly.FromDateTime(r.ReturnedAt))).Distinct().Order();
        var days = dates.Select(date =>
        {
            var g = done.Where(i => DateOnly.FromDateTime(i.CompletedAt!.Value) == date).ToList();
            var dayReturns = returns.Where(r => DateOnly.FromDateTime(r.ReturnedAt) == date).ToList();
            var returned = dayReturns.Sum(r => r.RefundAmount.Amount);
            var revenue = g.Sum(i => i.Total.Amount) - returned;
            var cost = g.Sum(i => costByInvoice.GetValueOrDefault(i.Id)) - dayReturns.Sum(r => restockByReturn.GetValueOrDefault(r.Id));
            var discounts = g.Sum(i => i.Lines.Sum(l => l.Discount.Amount) + i.OrderDiscount.Amount); // làm tròn tổng không phải giảm giá
            var payments = g.SelectMany(i => i.Payments).ToList();
            return new SalesDayRow(date, g.Count, revenue, discounts, cost, revenue - cost,
                payments.Where(p => p.Method == PaymentMethod.Cash).Sum(p => p.Amount.Amount),
                payments.Where(p => p.Method != PaymentMethod.Cash).Sum(p => p.Amount.Amount),
                g.Sum(i => i.DebtAmount.Amount), returned);
        }).ToList();

        var returnLines = returns.SelectMany(r => r.Lines.Select(l => (l, Share: r.GoodsAmount.IsZero ? 0m : (decimal)r.RefundAmount.Amount / r.GoodsAmount.Amount))).ToList();
        var productIds = done.SelectMany(i => i.Lines.Select(l => l.ProductId)).Concat(returnLines.Select(x => x.l.ProductId)).Distinct().ToList();
        var products = await db.Products.AsNoTracking().Where(p => productIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id, ct);
        var byProduct = productIds.Select(id =>
        {
            var sold = done.SelectMany(i => i.Lines).Where(l => l.ProductId == id).ToList();
            var back = returnLines.Where(x => x.l.ProductId == id).ToList();
            var p = products.GetValueOrDefault(id);
            var revenue = sold.Sum(l => l.Amount.Amount) - back.Sum(x => (long)Math.Round(x.l.Amount.Amount * x.Share));
            var cost = costByProduct.GetValueOrDefault(id) - restockByProduct.GetValueOrDefault(id);
            return new ProductSalesRow(id, p?.Code ?? "", p?.Name ?? sold.Concat([]).Select(l => l.ProductName).FirstOrDefault() ?? back.First().l.ProductName,
                p?.Units.Single(u => u.IsBase).Name ?? "",
                sold.Sum(l => l.BaseQuantity.Value) - back.Sum(x => x.l.BaseQuantity.Value), revenue, cost, revenue - cost) { MissingCost = missingCost.Contains(id) };
        }).OrderByDescending(r => r.Revenue).ToList();

        var expenses = await db.Shifts.AsNoTracking()
            .SelectMany(s => s.Transactions)
            .Where(t => t.Category == CashCategory.Expense && t.OccurredAt >= start && t.OccurredAt < end)
            .ToListAsync(ct);

        return new SalesReport(from, to, days, byProduct, invoices.Count - done.Count, -expenses.Sum(e => e.SignedAmount.Amount), true);
    }

    public async Task<IReadOnlyList<DebtAgingRow>> GetDebtAgingAsync(PartyType type, DateOnly today, CancellationToken ct)
    {
        var items = await db.DebtItems.AsNoTracking()
            .Where(d => d.PartyType == type && !d.IsVoided && d.OriginalAmount != d.SettledAmount).ToListAsync(ct);
        var ids = items.Select(i => i.PartyId).Distinct().ToList();
        var parties = type == PartyType.Customer
            ? await db.Customers.AsNoTracking().IgnoreAutoIncludes().Where(c => ids.Contains(c.Id)).ToDictionaryAsync(c => c.Id, c => (c.Code, c.Name, c.Phone), ct)
            : await db.Suppliers.AsNoTracking().Where(s => ids.Contains(s.Id)).ToDictionaryAsync(s => s.Id, s => (s.Code, s.Name, s.Phone), ct);

        return items.GroupBy(i => i.PartyId).Select(g =>
        {
            long Bucket(int min, int max) => g.Where(i => Age(i) >= min && Age(i) <= max).Sum(i => i.Outstanding.Amount);
            int Age(DebtItem i) => today.DayNumber - DateOnly.FromDateTime(i.IncurredAt).DayNumber;
            var (code, name, phone) = parties.GetValueOrDefault(g.Key, ("", "?", null));
            return new DebtAgingRow(g.Key, code, name, phone, g.Sum(i => i.Outstanding.Amount),
                Bucket(int.MinValue, 30), Bucket(31, 60), Bucket(61, 90), Bucket(91, int.MaxValue),
                g.Where(i => i.IsOverdue(today)).Sum(i => i.Outstanding.Amount));
        }).OrderByDescending(r => r.Overdue).ThenByDescending(r => r.Total).ToList();
    }
}
