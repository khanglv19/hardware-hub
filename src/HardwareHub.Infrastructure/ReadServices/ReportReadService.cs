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

        var days = done.GroupBy(i => DateOnly.FromDateTime(i.CompletedAt!.Value)).OrderBy(g => g.Key).Select(g =>
        {
            var revenue = g.Sum(i => i.Total.Amount);
            var cost = g.Sum(i => costByInvoice.GetValueOrDefault(i.Id));
            var discounts = g.Sum(i => i.Lines.Sum(l => l.Discount.Amount) + i.OrderDiscount.Amount + i.RoundingDiscount.Amount);
            var payments = g.SelectMany(i => i.Payments).ToList();
            return new SalesDayRow(g.Key, g.Count(), revenue, discounts, cost, revenue - cost,
                payments.Where(p => p.Method == PaymentMethod.Cash).Sum(p => p.Amount.Amount),
                payments.Where(p => p.Method == PaymentMethod.BankTransfer).Sum(p => p.Amount.Amount),
                g.Sum(i => i.DebtAmount.Amount));
        }).ToList();

        var productIds = done.SelectMany(i => i.Lines.Select(l => l.ProductId)).Distinct().ToList();
        var products = await db.Products.AsNoTracking().Where(p => productIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id, ct);
        var byProduct = done.SelectMany(i => i.Lines).GroupBy(l => l.ProductId).Select(g =>
        {
            var p = products.GetValueOrDefault(g.Key);
            var revenue = g.Sum(l => l.Amount.Amount);
            var cost = costByProduct.GetValueOrDefault(g.Key);
            return new ProductSalesRow(g.Key, p?.Code ?? "", p?.Name ?? g.First().ProductName, p?.Units.Single(u => u.IsBase).Name ?? "",
                g.Sum(l => l.BaseQuantity.Value), revenue, cost, revenue - cost);
        }).OrderByDescending(r => r.Revenue).ToList();

        var expenses = await db.Shifts.AsNoTracking()
            .SelectMany(s => s.Transactions)
            .Where(t => t.Category == CashCategory.Expense && t.OccurredAt >= start && t.OccurredAt < end)
            .ToListAsync(ct);

        return new SalesReport(from, to, days, byProduct, invoices.Count - done.Count, expenses.Sum(e => e.Amount.Amount), true);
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
