using Microsoft.EntityFrameworkCore;
using HardwareHub.Domain.Common;
using HardwareHub.Application.Debts;
using HardwareHub.Application.Purchasing;
using HardwareHub.Domain.Debts;
using HardwareHub.Domain.Purchasing;
using HardwareHub.Infrastructure.Persistence;

namespace HardwareHub.Infrastructure.ReadServices;

internal sealed class DebtReadService(HardwareHubDbContext db) : IDebtReadService
{
    private sealed record Party(Guid Id, string Code, string Name, string? Phone, string? Address, long CreditLimit);

    private async Task<List<Party>> PartiesAsync(PartyType type, string[] terms, IReadOnlyCollection<Guid>? only, CancellationToken ct)
    {
        var ids = only?.ToList();
        if (type == PartyType.Customer)
        {
            var q = db.Customers.AsNoTracking().Where(c => !c.IsWalkIn);
            if (ids is not null) q = q.Where(c => EF.Parameter(ids).Contains(c.Id));
            foreach (var t in terms) q = q.Where(c => c.SearchKey.Contains(t));
            return (await q.Select(c => new { c.Id, c.Code, c.Name, c.Phone, c.Address, c.CreditLimit }).ToListAsync(ct))
                .Select(c => new Party(c.Id, c.Code, c.Name, c.Phone, c.Address, c.CreditLimit.Amount)).ToList();
        }
        var s = db.Suppliers.AsNoTracking();
        if (ids is not null) s = s.Where(x => EF.Parameter(ids).Contains(x.Id));
        foreach (var t in terms) s = s.Where(x => x.SearchKey.Contains(t));
        return await s.Select(x => new Party(x.Id, x.Code, x.Name, x.Phone, x.Address, 0)).ToListAsync(ct);
    }

    public async Task<IReadOnlyList<DebtorDto>> GetDebtorsAsync(PartyType type, string[] terms, bool onlyWithDebt, DateOnly today, CancellationToken ct)
    {
        var open = (await db.OpenDebts(type).ToListAsync(ct)).ToLookup(i => i.PartyId);
        var parties = await PartiesAsync(type, terms, onlyWithDebt ? open.Select(g => g.Key).ToList() : null, ct);
        return parties.Select(p => new DebtorDto(p.Id, p.Code, p.Name, p.Phone,
                open[p.Id].Sum(i => i.Outstanding), open[p.Id].Where(i => i.IsOverdue(today)).Sum(i => i.Outstanding),
                open[p.Id].Min(i => (DateTime?)i.IncurredAt), p.CreditLimit))
            .OrderByDescending(d => d.Overdue).ThenByDescending(d => d.Outstanding).ThenBy(d => d.Name).ToList();
    }

    public async Task<IReadOnlyList<OpenDebtItemDto>> GetOpenItemsAsync(PartyType type, Guid partyId, DateOnly today, CancellationToken ct)
    {
        var items = await db.DebtItems.AsNoTracking()
            .Where(d => d.PartyType == type && d.PartyId == partyId && !d.IsVoided && d.OriginalAmount != d.SettledAmount)
            .OrderBy(d => d.IncurredAt).ToListAsync(ct);
        var projects = type == PartyType.Customer
            ? (await db.Customers.AsNoTracking().FirstOrDefaultAsync(c => c.Id == partyId, ct))?.Projects.ToDictionary(p => p.Id, p => p.Name) ?? []
            : [];
        return items.Select(i => new OpenDebtItemDto(i.Id, i.SourceDocumentNumber, i.IncurredAt, i.DueDate,
            i.OriginalAmount.Amount, i.SettledAmount.Amount, i.Outstanding.Amount, i.IsOverdue(today),
            i.CustomerProjectId is { } pid ? projects.GetValueOrDefault(pid) : null, i.Note)).ToList();
    }

    public async Task<DebtStatementDto> GetStatementAsync(PartyType type, Guid partyId, DateOnly from, DateOnly to, CancellationToken ct)
    {
        var party = (await PartiesAsync(type, [], [partyId], ct)).SingleOrDefault()
            ?? throw new Application.Abstractions.NotFoundException(type == PartyType.Customer ? "khách hàng" : "nhà cung cấp", partyId);
        var start = from.ToDateTime(TimeOnly.MinValue);
        var end = to.AddDays(1).ToDateTime(TimeOnly.MinValue);

        var items = await db.DebtItems.AsNoTracking()
            .Where(d => d.PartyType == type && d.PartyId == partyId && !d.IsVoided && d.IncurredAt < end).ToListAsync(ct);
        var payments = await db.DebtPayments.AsNoTracking()
            .Where(p => p.PartyType == type && p.PartyId == partyId && p.PaidAt < end).ToListAsync(ct);

        var opening = items.Where(i => i.IncurredAt < start).Sum(i => i.OriginalAmount.Amount)
                    - payments.Where(p => p.PaidAt < start).Sum(p => p.Amount.Amount);

        var events = items.Where(i => i.IncurredAt >= start)
            .Select(i => (At: i.IncurredAt, Number: i.SourceDocumentNumber, Text: Describe(i), Inc: i.OriginalAmount.Amount, Dec: 0L))
            .Concat(payments.Where(p => p.PaidAt >= start)
                .Select(p => (At: p.PaidAt, Number: p.Number, Text: Describe(type, p), Inc: 0L, Dec: p.Amount.Amount)))
            .OrderBy(e => e.At).ToList();

        var balance = opening;
        var lines = new List<StatementLineDto>(events.Count);
        foreach (var e in events)
        {
            balance += e.Inc - e.Dec;
            lines.Add(new StatementLineDto(e.At, e.Number, e.Text, e.Inc, e.Dec, balance));
        }
        return new DebtStatementDto(type, partyId, party.Code, party.Name, party.Phone, party.Address, from, to, opening, lines, balance);
    }

    private static string Describe(DebtItem i) => i.Source switch
    {
        DebtSource.OpeningBalance => "Nợ đầu kỳ" + (i.Note is { Length: > 0 } n ? $" ({n})" : ""),
        DebtSource.SalesInvoice => "Mua hàng",
        DebtSource.PurchaseReceipt => "Nhập hàng",
        _ => "",
    };

    private static string Describe(PartyType type, DebtPayment p) => p.Kind switch
    {
        DebtPaymentKind.WriteOff => $"Xóa nợ: {p.Note}",
        DebtPaymentKind.ReturnCredit => "Trả hàng, trừ vào nợ",
        _ => (type == PartyType.Customer ? "Trả nợ" : "Trả tiền NCC") + $" ({(p.Method ?? PaymentMethod.Cash).DisplayName().ToLowerInvariant()})",
    };

    public async Task<DebtPaymentDto?> GetPaymentAsync(Guid id, CancellationToken ct)
    {
        var p = await db.DebtPayments.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        if (p is null) return null;
        var party = (await PartiesAsync(p.PartyType, [], [p.PartyId], ct)).Single();
        var by = await db.Users.AsNoTracking().Where(u => u.Id == p.CreatedBy).Select(u => u.DisplayName).FirstOrDefaultAsync(ct) ?? "";
        var balance = (await DebtSql.OutstandingAsync(db, p.PartyType, [p.PartyId], ct)).GetValueOrDefault(p.PartyId);
        return new DebtPaymentDto(p.Id, p.Number, p.PaidAt, p.PartyType, p.PartyId, party.Name, p.Amount.Amount, p.Method,
            p.Kind == DebtPaymentKind.WriteOff, by, p.Note,
            p.Allocations.Select(a => new AllocationDto(a.DebtDocumentNumber, a.Amount.Amount)).ToList(), balance);
    }
}

internal sealed class PurchaseReadService(HardwareHubDbContext db) : IPurchaseReadService
{
    private sealed record PurchaseAmounts(Guid Id, string? Number, DateTime ReceivedAt, Guid SupplierId, string SupplierName, string? SupplierReference,
        PurchaseReceiptStatus Status, long Paid, long Total);

    public async Task<IReadOnlyList<PurchaseListItem>> SearchAsync(DateOnly from, DateOnly to, Guid? supplierId, int take, CancellationToken ct)
    {
        var start = from.ToDateTime(TimeOnly.MinValue);
        var end = to.AddDays(1).ToDateTime(TimeOnly.MinValue);
        // Tổng tiền hàng cộng thẳng trên SQL Server, giống PurchaseReceipt.Total
        var q = db.Database.SqlQuery<PurchaseAmounts>($"""
            SELECT r.Id, r.Number, r.ReceivedAt, r.SupplierId, s.Name AS SupplierName, r.SupplierReference, r.Status, r.PaidAmount AS Paid,
                r.FreightCost + ISNULL((SELECT SUM(CAST(ROUND(l.Quantity * l.UnitCost, 0) AS bigint)) FROM purchasing.PurchaseReceiptLines l WHERE l.PurchaseReceiptId = r.Id), 0) AS Total
            FROM purchasing.PurchaseReceipts r JOIN partners.Suppliers s ON s.Id = r.SupplierId
            """).Where(r => r.Status == PurchaseReceiptStatus.Completed && r.ReceivedAt >= start && r.ReceivedAt < end);
        if (supplierId is { } sid) q = q.Where(r => r.SupplierId == sid);
        return await q.OrderByDescending(r => r.ReceivedAt).Take(take)
            .Select(r => new PurchaseListItem(r.Id, r.Number, r.ReceivedAt, r.SupplierName, r.SupplierReference, r.Total, r.Paid, r.Total - r.Paid, r.Status)).ToListAsync(ct);
    }

    public async Task<PurchaseDetailDto?> GetAsync(Guid id, CancellationToken ct)
    {
        var r = await db.PurchaseReceipts.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        if (r is null) return null;
        var s = await db.Suppliers.AsNoTracking().FirstAsync(x => x.Id == r.SupplierId, ct);
        var by = await db.Users.AsNoTracking().Where(u => u.Id == r.CreatedBy).Select(u => u.DisplayName).FirstOrDefaultAsync(ct) ?? "";
        return new PurchaseDetailDto(r.Id, r.Number, r.ReceivedAt, s.Id, s.Name, s.Phone, r.SupplierReference, by,
            r.Lines.Select(l => new PurchaseLineDto(l.ProductName, l.UnitName, l.Quantity.Value, l.UnitCost.Amount,
                l.ActualBaseQuantity?.Value, l.BaseQuantity.Value, l.Amount.Amount)).ToList(),
            r.GoodsAmount.Amount, r.FreightCost.Amount, r.Total.Amount, r.PaidAmount.Amount, r.PaymentMethod, r.PayableAmount.Amount);
    }

    public async Task<long?> GetLastCostAsync(Guid productUnitId, CancellationToken ct)
    {
        var cost = await db.PurchaseReceipts.AsNoTracking()
            .Where(r => r.Status == PurchaseReceiptStatus.Completed)
            .SelectMany(r => r.Lines.Select(l => new { r.ReceivedAt, l.ProductUnitId, l.UnitCost }))
            .Where(x => x.ProductUnitId == productUnitId)
            .OrderByDescending(x => x.ReceivedAt)
            .Select(x => x.UnitCost)
            .Take(1).ToListAsync(ct);
        return cost.Count == 0 ? null : cost[0].Amount;
    }
}
