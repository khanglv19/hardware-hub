using Microsoft.EntityFrameworkCore;
using HardwareHub.Application.Sales;
using HardwareHub.Domain.Common;
using HardwareHub.Domain.Debts;
using HardwareHub.Domain.Sales;
using HardwareHub.Infrastructure.Persistence;

namespace HardwareHub.Infrastructure.ReadServices;

internal sealed class ReturnReadService(HardwareHubDbContext db) : IReturnReadService
{
    public async Task<IReadOnlyDictionary<Guid, Quantity>> GetReturnedByInvoiceLineAsync(Guid invoiceId, CancellationToken ct)
    {
        var lines = await db.SalesReturns.AsNoTracking().Where(r => r.InvoiceId == invoiceId)
            .SelectMany(r => r.Lines).Select(l => new { l.InvoiceLineId, l.Quantity }).ToListAsync(ct);
        return lines.Where(l => l.InvoiceLineId != null)
            .GroupBy(l => l.InvoiceLineId!.Value)
            .ToDictionary(g => g.Key, g => g.Aggregate(Quantity.Zero, (s, l) => s + l.Quantity));
    }

    public async Task<IReadOnlyDictionary<Guid, Quantity>> GetDeliveredByInvoiceLineAsync(Guid invoiceId, CancellationToken ct)
    {
        var lines = await db.DeliveryNotes.AsNoTracking()
            .Where(d => d.InvoiceId == invoiceId && d.Status == DeliveryStatus.Delivered)
            .SelectMany(d => d.Lines).Select(l => new { l.InvoiceLineId, l.Quantity, l.DeliveredQuantity }).ToListAsync(ct);
        return lines.GroupBy(l => l.InvoiceLineId)
            .ToDictionary(g => g.Key, g => g.Aggregate(Quantity.Zero, (s, l) => s + (l.DeliveredQuantity ?? l.Quantity)));
    }

    public async Task<ReturnableInvoiceDto?> GetReturnableAsync(Guid invoiceId, CancellationToken ct)
    {
        var invoice = await db.SalesInvoices.AsNoTracking().SingleOrDefaultAsync(i => i.Id == invoiceId && i.Status == SalesInvoiceStatus.Completed, ct);
        if (invoice is null) return null;
        var customer = await db.Customers.AsNoTracking().Where(c => c.Id == invoice.CustomerId).Select(c => new { c.Name, c.IsWalkIn }).SingleAsync(ct);
        var debt = (await db.DebtItems.AsNoTracking()
                .Where(d => d.PartyType == PartyType.Customer && d.PartyId == invoice.CustomerId && !d.IsVoided)
                .Select(d => new { d.OriginalAmount, d.SettledAmount }).ToListAsync(ct))
            .Sum(d => d.OriginalAmount.Amount - d.SettledAmount.Amount);
        var returned = await GetReturnedByInvoiceLineAsync(invoiceId, ct);
        var delivered = invoice.ForDelivery ? await GetDeliveredByInvoiceLineAsync(invoiceId, ct) : null;
        var factor = invoice.Subtotal.IsZero ? 0m : (decimal)invoice.Total.Amount / invoice.Subtotal.Amount;
        var lines = invoice.Lines.Select(l =>
        {
            var r = returned.GetValueOrDefault(l.Id).Value;
            decimal? got = delivered is null ? null : delivered.GetValueOrDefault(l.Id).Value;
            return new ReturnableLineDto(l.Id, l.ProductId, l.ProductName, l.UnitName, l.Quantity.Value, r, Math.Max(0, (got ?? l.Quantity.Value) - r),
                l.Quantity.IsZero ? 0 : Math.Round(l.Amount.Amount * factor / l.Quantity.Value, 2), got);
        }).ToList();
        return new ReturnableInvoiceDto(invoice.Id, invoice.Number!, invoice.CompletedAt!.Value, invoice.CustomerId, customer.Name, customer.IsWalkIn, debt, lines);
    }

    public async Task<IReadOnlyList<ReturnListItem>> SearchAsync(DateTime from, DateTime to, CancellationToken ct)
    {
        var sales = await db.SalesReturns.AsNoTracking().Where(r => r.ReturnedAt >= from && r.ReturnedAt < to)
            .Join(db.Customers, r => r.CustomerId, c => c.Id, (r, c) => new { r, c.Name }).ToListAsync(ct);
        var purchases = await db.PurchaseReturns.AsNoTracking().Where(r => r.ReturnedAt >= from && r.ReturnedAt < to)
            .Join(db.Suppliers, r => r.SupplierId, s => s.Id, (r, s) => new { r, s.Name }).ToListAsync(ct);
        return sales.Select(x => new ReturnListItem(x.r.Id, x.r.Number, x.r.ReturnedAt, x.Name, x.r.InvoiceNumber, x.r.GoodsAmount.Amount,
                x.r.ReturnFee.Amount, x.r.RefundAmount.Amount, x.r.RefundMethod, x.r.Reason, false))
            .Concat(purchases.Select(x => new ReturnListItem(x.r.Id, x.r.Number, x.r.ReturnedAt, x.Name, x.r.ReceiptNumber, x.r.Total.Amount,
                0, x.r.Total.Amount, x.r.RefundMethod, x.r.Reason, true)))
            .OrderByDescending(x => x.ReturnedAt).ToList();
    }
}
