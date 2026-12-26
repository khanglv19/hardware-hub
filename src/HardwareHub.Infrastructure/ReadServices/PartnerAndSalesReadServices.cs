using Microsoft.EntityFrameworkCore;
using HardwareHub.Application.Partners;
using HardwareHub.Application.Sales;
using HardwareHub.Domain.Debts;
using HardwareHub.Domain.Partners;
using HardwareHub.Domain.Sales;
using HardwareHub.Infrastructure.Persistence;

namespace HardwareHub.Infrastructure.ReadServices;

internal sealed record PartyAmount(Guid PartyId, long Amount);

internal static class DebtSql
{
    /// <summary>Tổng còn nợ theo đối tượng, tính thẳng trên SQL Server.</summary>
    public static async Task<Dictionary<Guid, long>> OutstandingAsync(HardwareHubDbContext db, PartyType type, IReadOnlyCollection<Guid> ids, CancellationToken ct)
    {
        if (ids.Count == 0) return [];
        var rows = await db.Database.SqlQuery<PartyAmount>($"""
            SELECT PartyId, SUM(OriginalAmount - SettledAmount) AS Amount
            FROM debts.DebtItems
            WHERE PartyType = {(int)type} AND IsVoided = 0
            GROUP BY PartyId
            """).ToListAsync(ct);
        return rows.Where(r => ids.Contains(r.PartyId)).ToDictionary(r => r.PartyId, r => r.Amount);
    }
}

internal sealed class PartnerReadService(HardwareHubDbContext db) : IPartnerReadService
{
    public async Task<IReadOnlyList<CustomerDto>> SearchCustomersAsync(string[] terms, bool includeInactive, int take, CancellationToken ct)
    {
        var q = db.Customers.AsNoTracking().IgnoreAutoIncludes();
        if (!includeInactive) q = q.Where(c => c.IsActive);
        foreach (var t in terms) q = q.Where(c => c.SearchKey.Contains(t));
        var list = await q.OrderByDescending(c => c.IsWalkIn).ThenBy(c => c.Name).Take(take).ToListAsync(ct);
        var debts = await DebtSql.OutstandingAsync(db, PartyType.Customer, list.Select(c => c.Id).ToList(), ct);
        return list.Select(c => Map(c, debts.GetValueOrDefault(c.Id))).ToList();
    }

    public async Task<CustomerDto?> GetCustomerAsync(Guid id, CancellationToken ct)
    {
        var c = await db.Customers.AsNoTracking().IgnoreAutoIncludes().FirstOrDefaultAsync(x => x.Id == id, ct);
        if (c is null) return null;
        var debts = await DebtSql.OutstandingAsync(db, PartyType.Customer, [id], ct);
        return Map(c, debts.GetValueOrDefault(id));
    }

    public async Task<IReadOnlyList<CustomerProjectDto>> GetProjectsAsync(Guid customerId, CancellationToken ct)
    {
        var c = await db.Customers.AsNoTracking().FirstOrDefaultAsync(x => x.Id == customerId, ct);
        return c?.Projects.Select(p => new CustomerProjectDto(p.Id, p.Name, p.Address, p.IsClosed)).ToList() ?? [];
    }

    public async Task<IReadOnlyList<SupplierDto>> SearchSuppliersAsync(string[] terms, bool includeInactive, int take, CancellationToken ct)
    {
        var q = db.Suppliers.AsNoTracking();
        if (!includeInactive) q = q.Where(s => s.IsActive);
        foreach (var t in terms) q = q.Where(s => s.SearchKey.Contains(t));
        var list = await q.OrderBy(s => s.Name).Take(take).ToListAsync(ct);
        var debts = await DebtSql.OutstandingAsync(db, PartyType.Supplier, list.Select(s => s.Id).ToList(), ct);
        return list.Select(s => new SupplierDto(s.Id, s.Code, s.Name, s.Phone, s.Address, s.Note, s.IsActive, debts.GetValueOrDefault(s.Id))).ToList();
    }

    private static CustomerDto Map(Customer c, long debt) => new(c.Id, c.Code, c.Name, c.Phone, c.Address, c.Tier,
        c.CreditLimit.Amount, c.MaxDebtDays, c.IsActive, c.IsWalkIn, c.Note, debt);
}

internal sealed class SalesReadService(HardwareHubDbContext db) : ISalesReadService
{
    public async Task<InvoiceDetailDto?> GetInvoiceAsync(Guid id, CancellationToken ct)
    {
        var inv = await db.SalesInvoices.AsNoTracking().FirstOrDefaultAsync(i => i.Id == id, ct);
        if (inv is null) return null;
        var customer = await db.Customers.AsNoTracking().FirstAsync(c => c.Id == inv.CustomerId, ct);
        var cashier = await db.Users.AsNoTracking().Where(u => u.Id == inv.CashierId).Select(u => u.DisplayName).FirstOrDefaultAsync(ct) ?? "";
        var cancelledBy = inv.CancelledBy is { } by ? await db.Users.AsNoTracking().Where(u => u.Id == by).Select(u => u.DisplayName).FirstOrDefaultAsync(ct) : null;

        var totalDebt = (await DebtSql.OutstandingAsync(db, PartyType.Customer, [customer.Id], ct)).GetValueOrDefault(customer.Id);
        var thisItem = await db.DebtItems.AsNoTracking().FirstOrDefaultAsync(d => d.SourceDocumentId == inv.Id && !d.IsVoided, ct);
        var thisOutstanding = thisItem?.Outstanding.Amount ?? 0;

        var lines = inv.Lines.Select(l => new InvoiceLineDto(l.ProductName, l.UnitName, l.Quantity.Value, l.BaseQuantity.Value,
            l.UnitPrice.Amount, l.Discount.Amount, l.Amount.Amount)).ToList();

        return new InvoiceDetailDto(inv.Id, inv.Number, inv.CreatedAt, inv.CompletedAt, inv.Status,
            customer.Id, customer.Name, customer.Phone, customer.Address, customer.IsWalkIn,
            customer.Projects.FirstOrDefault(p => p.Id == inv.CustomerProjectId)?.Name, inv.ReceiverName, cashier,
            lines, inv.Payments.Select(p => new InvoicePaymentDto(p.Method, p.Amount.Amount)).ToList(),
            lines.Sum(l => l.Amount + l.Discount), lines.Sum(l => l.Discount), inv.OrderDiscount.Amount, inv.RoundingDiscount.Amount,
            inv.Total.Amount, inv.PaidAmount.Amount, inv.DebtAmount.Amount,
            totalDebt - thisOutstanding, totalDebt, inv.CancelReason, inv.CancelledAt, cancelledBy, inv.RefundedFrom, inv.PrintCount);
    }

    public async Task<IReadOnlyList<InvoiceListItem>> SearchInvoicesAsync(DateOnly from, DateOnly to, Guid? customerId, string? number, int take, CancellationToken ct)
    {
        var start = from.ToDateTime(TimeOnly.MinValue);
        var end = to.AddDays(1).ToDateTime(TimeOnly.MinValue);
        var q = db.SalesInvoices.AsNoTracking()
            .Where(i => i.Status == SalesInvoiceStatus.Completed || i.Status == SalesInvoiceStatus.Cancelled)
            .Where(i => i.CompletedAt >= start && i.CompletedAt < end);
        if (customerId is { } cid) q = q.Where(i => i.CustomerId == cid);
        if (!string.IsNullOrWhiteSpace(number)) q = q.Where(i => i.Number!.Contains(number));

        var list = await q.OrderByDescending(i => i.CompletedAt).Take(take).ToListAsync(ct);
        var customerIds = list.Select(i => i.CustomerId).Distinct().ToList();
        var cashierIds = list.Select(i => i.CashierId).Distinct().ToList();
        var names = await db.Customers.AsNoTracking().IgnoreAutoIncludes().Where(c => customerIds.Contains(c.Id)).ToDictionaryAsync(c => c.Id, c => c.Name, ct);
        var cashiers = await db.Users.AsNoTracking().Where(u => cashierIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.DisplayName, ct);

        return list.Select(i => new InvoiceListItem(i.Id, i.Number, i.CompletedAt, names.GetValueOrDefault(i.CustomerId, ""),
            i.Total.Amount, i.PaidAmount.Amount, i.DebtAmount.Amount, i.Status, cashiers.GetValueOrDefault(i.CashierId, ""))).ToList();
    }
}
