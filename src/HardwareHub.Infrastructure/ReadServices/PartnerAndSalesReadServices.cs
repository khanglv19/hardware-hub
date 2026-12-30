using Microsoft.EntityFrameworkCore;
using HardwareHub.Application.Partners;
using HardwareHub.Application.Sales;
using HardwareHub.Domain.Common;
using HardwareHub.Domain.Debts;
using HardwareHub.Domain.Partners;
using HardwareHub.Domain.Sales;
using HardwareHub.Infrastructure.Persistence;

namespace HardwareHub.Infrastructure.ReadServices;

internal sealed record PartyAmount(Guid PartyId, long Amount);

/// <summary>Khoản nợ chưa trả hết, chỉ những cột cần để cộng và xếp tuổi nợ.</summary>
internal sealed record OpenDebt(Guid PartyId, DateTime IncurredAt, DateOnly? DueDate, Money Original, Money Settled)
{
    public long Outstanding => (Original - Settled).Amount;
    public bool IsOverdue(DateOnly today) => DueDate is { } due && today > due;
}

internal static class DebtSql
{
    /// <summary>Tổng còn nợ của những đối tượng này, tính thẳng trên SQL Server.</summary>
    public static async Task<Dictionary<Guid, long>> OutstandingAsync(HardwareHubDbContext db, PartyType type, IReadOnlyCollection<Guid> ids, CancellationToken ct)
    {
        if (ids.Count == 0) return [];
        var wanted = ids.ToList();
        return await db.Database.SqlQuery<PartyAmount>($"""
            SELECT PartyId, SUM(OriginalAmount - SettledAmount) AS Amount
            FROM debts.DebtItems
            WHERE PartyType = {(int)type} AND IsVoided = 0
            GROUP BY PartyId
            """).Where(r => EF.Parameter(wanted).Contains(r.PartyId)).ToDictionaryAsync(r => r.PartyId, r => r.Amount, ct);
    }

    public static IQueryable<OpenDebt> OpenDebts(this HardwareHubDbContext db, PartyType type) => db.DebtItems.AsNoTracking()
        .Where(d => d.PartyType == type && !d.IsVoided && d.OriginalAmount != d.SettledAmount)
        .Select(d => new OpenDebt(d.PartyId, d.IncurredAt, d.DueDate, d.OriginalAmount, d.SettledAmount));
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
        return c?.Projects.Select(p => new CustomerProjectDto(p.Id, p.Name, p.Address)).ToList() ?? [];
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
        var q = db.InvoiceAmounts()
            .Where(i => i.Status == SalesInvoiceStatus.Completed || i.Status == SalesInvoiceStatus.Cancelled)
            .Where(i => i.CompletedAt >= start && i.CompletedAt < end);
        if (customerId is { } cid) q = q.Where(i => i.CustomerId == cid);
        if (!string.IsNullOrWhiteSpace(number)) q = q.Where(i => i.Number!.Contains(number));

        return await q.OrderByDescending(i => i.CompletedAt).Take(take)
            .Join(db.Customers, i => i.CustomerId, c => c.Id, (i, c) => new { i, Customer = c.Name })
            .Join(db.Users, x => x.i.CashierId, u => u.Id, (x, u) => new { x.i, x.Customer, Cashier = u.DisplayName })
            .OrderByDescending(x => x.i.CompletedAt)
            .Select(x => new InvoiceListItem(x.i.Id, x.i.Number, x.i.CompletedAt, x.Customer, x.i.Total, x.i.Paid,
                x.i.Total > x.i.Paid ? x.i.Total - x.i.Paid : 0, x.i.Status, x.Cashier)).ToListAsync(ct);
    }
}
