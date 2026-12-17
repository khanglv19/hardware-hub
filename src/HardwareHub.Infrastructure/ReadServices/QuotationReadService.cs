using Microsoft.EntityFrameworkCore;
using HardwareHub.Application.Sales;
using HardwareHub.Domain.Sales;
using HardwareHub.Infrastructure.Persistence;

namespace HardwareHub.Infrastructure.ReadServices;

internal sealed class QuotationReadService(HardwareHubDbContext db) : IQuotationReadService
{
    private static QuotationState State(Quotation q, DateOnly today) => q.Status switch
    {
        QuotationStatus.Converted => QuotationState.Converted,
        QuotationStatus.Cancelled => QuotationState.Cancelled,
        _ => q.IsExpired(today) ? QuotationState.Expired : QuotationState.Open,
    };

    public async Task<IReadOnlyList<QuotationListItem>> SearchAsync(DateTime from, DateTime to, string[] terms, DateOnly today, CancellationToken ct)
    {
        var rows = await db.Quotations.AsNoTracking().Where(q => q.CreatedAt >= from && q.CreatedAt < to)
            .Join(db.Customers.IgnoreAutoIncludes(), q => q.CustomerId, c => c.Id, (q, c) => new { q, c.Name, c.SearchKey })
            .OrderByDescending(x => x.q.CreatedAt).Take(500).ToListAsync(ct);
        return rows
            .Where(x => terms.All(t => x.q.Number.Contains(t, StringComparison.OrdinalIgnoreCase) || x.SearchKey.Contains(t)
                                       || (x.q.ContactName ?? "").Contains(t, StringComparison.OrdinalIgnoreCase)))
            .Select(x => new QuotationListItem(x.q.Id, x.q.Number, x.q.CreatedAt, x.q.ValidUntil, x.Name, x.q.ContactName, x.q.Total.Amount,
                State(x.q, today), x.q.ConvertedInvoiceNumber))
            .ToList();
    }

    public async Task<QuotationDetailDto?> GetAsync(Guid id, DateOnly today, CancellationToken ct)
    {
        var q = await db.Quotations.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct);
        if (q is null) return null;
        var c = await db.Customers.AsNoTracking().SingleAsync(x => x.Id == q.CustomerId, ct);
        var by = await db.Users.AsNoTracking().Where(u => u.Id == q.CreatedBy).Select(u => u.DisplayName).SingleOrDefaultAsync(ct) ?? "?";
        return new QuotationDetailDto(q.Id, q.Number, q.CreatedAt, q.ValidUntil, State(q, today), c.Id, c.Name, c.Phone, c.Address, c.IsWalkIn,
            q.ContactName, q.CustomerProjectId, c.Projects.FirstOrDefault(p => p.Id == q.CustomerProjectId)?.Name, by,
            q.Lines.Select(l => new QuotationLineDto(l.ProductId, l.ProductUnitId, l.ProductName, l.UnitName, l.Quantity.Value, l.UnitPrice.Amount,
                l.Discount.Amount, l.Amount.Amount)).ToList(),
            q.Subtotal.Amount, q.OrderDiscount.Amount, q.ShippingFee.Amount, q.Total.Amount, q.Note, q.ConvertedInvoiceNumber);
    }
}
