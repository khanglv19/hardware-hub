using Microsoft.EntityFrameworkCore;
using HardwareHub.Application.Sales;
using HardwareHub.Domain.Sales;
using HardwareHub.Infrastructure.Persistence;

namespace HardwareHub.Infrastructure.ReadServices;

internal sealed class DeliveryRepository(HardwareHubDbContext db) : IDeliveryRepository
{
    public async Task<IReadOnlyList<DeliveryNote>> GetByInvoiceAsync(Guid invoiceId, CancellationToken ct) =>
        await db.DeliveryNotes.Where(n => n.InvoiceId == invoiceId).ToListAsync(ct);
}

internal sealed class DeliveryReadService(HardwareHubDbContext db) : IDeliveryReadService
{
    /// <summary>Số đã giao và đang giao/đang soạn theo từng dòng hóa đơn.</summary>
    private static (Dictionary<Guid, decimal> Delivered, Dictionary<Guid, decimal> InProgress) Committed(IEnumerable<DeliveryNote> notes)
    {
        var delivered = new Dictionary<Guid, decimal>();
        var inProgress = new Dictionary<Guid, decimal>();
        foreach (var n in notes.Where(n => n.Status != DeliveryStatus.Cancelled))
        foreach (var l in n.Lines)
        {
            if (n.Status == DeliveryStatus.Delivered)
                delivered[l.InvoiceLineId] = delivered.GetValueOrDefault(l.InvoiceLineId) + (l.DeliveredQuantity?.Value ?? l.Quantity.Value);
            else
                inProgress[l.InvoiceLineId] = inProgress.GetValueOrDefault(l.InvoiceLineId) + l.Quantity.Value;
        }
        return (delivered, inProgress);
    }

    public async Task<IReadOnlyList<AwaitingDeliveryItem>> ListAwaitingAsync(CancellationToken ct)
    {
        var since = DateTime.Today.AddDays(-365);
        var invoices = await db.SalesInvoices.AsNoTracking()
            .Where(i => i.ForDelivery && i.Status == SalesInvoiceStatus.Completed && i.CompletedAt >= since).ToListAsync(ct);
        var ids = invoices.Select(i => i.Id).ToList();
        var notes = (await db.DeliveryNotes.AsNoTracking().Where(n => ids.Contains(n.InvoiceId)).ToListAsync(ct)).ToLookup(n => n.InvoiceId);
        var customerIds = invoices.Select(i => i.CustomerId).Distinct().ToList();
        var customers = await db.Customers.AsNoTracking().Where(c => customerIds.Contains(c.Id)).ToDictionaryAsync(c => c.Id, ct);

        var result = new List<AwaitingDeliveryItem>();
        foreach (var inv in invoices.OrderBy(i => i.CompletedAt))
        {
            var (delivered, inProgress) = Committed(notes[inv.Id]);
            var open = notes[inv.Id].Count(n => n.Status is DeliveryStatus.Planned or DeliveryStatus.Dispatched);
            var pending = inv.Lines.Any(l => l.Quantity.Value - delivered.GetValueOrDefault(l.Id) - inProgress.GetValueOrDefault(l.Id) > 0);
            if (!pending && open == 0) continue;
            var c = customers[inv.CustomerId];
            result.Add(new AwaitingDeliveryItem(inv.Id, inv.Number!, inv.CompletedAt!.Value, c.Name, DefaultAddress(c, inv), inv.ReceiverName,
                inv.Total.Amount, inv.DebtAmount.Amount, open));
        }
        return result;
    }

    private static string? DefaultAddress(Domain.Partners.Customer c, SalesInvoice inv) =>
        c.Projects.FirstOrDefault(p => p.Id == inv.CustomerProjectId)?.Address ?? c.Address;

    public async Task<DeliverableInvoiceDto?> GetDeliverableAsync(Guid invoiceId, CancellationToken ct)
    {
        var inv = await db.SalesInvoices.AsNoTracking().SingleOrDefaultAsync(i => i.Id == invoiceId, ct);
        if (inv is null) return null;
        var c = await db.Customers.AsNoTracking().SingleAsync(x => x.Id == inv.CustomerId, ct);
        var notes = await db.DeliveryNotes.AsNoTracking().Where(n => n.InvoiceId == invoiceId).ToListAsync(ct);
        var (delivered, inProgress) = Committed(notes);
        var codPlanned = notes.Where(n => n.Status != DeliveryStatus.Cancelled).Sum(n => n.CodAmount.Amount);
        var debtItem = await db.DebtItems.AsNoTracking().Where(d => d.SourceDocumentId == invoiceId).ToListAsync(ct);
        var debt = debtItem.Sum(d => d.Outstanding.Amount);
        return new DeliverableInvoiceDto(inv.Id, inv.Number ?? "", c.Id, c.Name, c.IsWalkIn, DefaultAddress(c, inv), c.Phone, inv.ReceiverName,
            debt, codPlanned,
            inv.Lines.Select(l => new DeliverableLineDto(l.Id, l.ProductName, l.UnitName, l.Quantity.Value, delivered.GetValueOrDefault(l.Id),
                inProgress.GetValueOrDefault(l.Id))).ToList());
    }

    public async Task<IReadOnlyList<DeliveryListItem>> SearchAsync(DateTime from, DateTime to, string[] terms, DeliveryStatus? status, CancellationToken ct)
    {
        var q = db.DeliveryNotes.AsNoTracking().IgnoreAutoIncludes()
            .Where(n => (n.CreatedAt >= from && n.CreatedAt < to) || n.Status == DeliveryStatus.Planned || n.Status == DeliveryStatus.Dispatched);
        if (status is { } s) q = q.Where(n => n.Status == s);
        var rows = await q.Join(db.Customers.IgnoreAutoIncludes(), n => n.CustomerId, c => c.Id, (n, c) => new { n, c.Name, c.SearchKey })
            .OrderBy(x => x.n.Status).ThenByDescending(x => x.n.CreatedAt).Take(500).ToListAsync(ct);
        return rows
            .Where(x => terms.All(t => x.n.Number.Contains(t, StringComparison.OrdinalIgnoreCase) || x.n.InvoiceNumber.Contains(t, StringComparison.OrdinalIgnoreCase)
                                       || x.SearchKey.Contains(t) || (x.n.DriverName ?? "").Contains(t, StringComparison.OrdinalIgnoreCase)
                                       || x.n.Address.Contains(t, StringComparison.OrdinalIgnoreCase)))
            .Select(x => new DeliveryListItem(x.n.Id, x.n.Number, x.n.CreatedAt, x.n.ScheduledAt, x.n.InvoiceNumber, x.Name, x.n.Address,
                x.n.DriverName, x.n.Vehicle, x.n.Status, x.n.CodAmount.Amount, x.n.CollectedAmount.Amount))
            .ToList();
    }

    public async Task<DeliveryDetailDto?> GetAsync(Guid id, CancellationToken ct)
    {
        var n = await db.DeliveryNotes.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct);
        if (n is null) return null;
        var c = await db.Customers.AsNoTracking().IgnoreAutoIncludes().SingleAsync(x => x.Id == n.CustomerId, ct);
        return new DeliveryDetailDto(n.Id, n.Number, n.CreatedAt, n.Status, n.InvoiceId, n.InvoiceNumber, c.Name, c.Phone, n.Address, n.ReceiverName,
            n.ReceiverPhone, n.ScheduledAt, n.Vehicle, n.DriverName, n.CodAmount.Amount, n.CollectedAmount.Amount, n.DispatchedAt, n.DeliveredAt,
            n.Note, n.Lines.Select(l => new DeliveryLineDto(l.Id, l.ProductName, l.UnitName, l.Quantity.Value, l.DeliveredQuantity?.Value)).ToList());
    }
}
