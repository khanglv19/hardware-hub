using HardwareHub.Application.Cash;
using HardwareHub.Application.Sales;
using HardwareHub.Domain.Cash;
using HardwareHub.Domain.Sales;
using HardwareHub.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace HardwareHub.Infrastructure.ReadServices;

internal sealed class CounterLogReadService(HardwareHubDbContext db) : ICounterLogReadService
{
    private static readonly CounterActionKind[] RemovalKinds =
        [CounterActionKind.RemoveLine, CounterActionKind.ClearOrder, CounterActionKind.DiscardHeldOrder];

    public async Task<IReadOnlyList<OpenShiftItem>> GetOpenShiftsAsync(CancellationToken ct) =>
        await db.Shifts.AsNoTracking().Where(s => s.Status == ShiftStatus.Open).OrderBy(s => s.OpenedAt)
            .Join(db.Users, s => s.CashierId, u => u.Id, (s, u) => new OpenShiftItem(s.Id, u.DisplayName, s.OpenedAt)).ToListAsync(ct);

    public async Task<IReadOnlyList<CounterActionDto>> SearchAsync(DateTime from, DateTime to, Guid? shiftId, CounterActionKind? kind,
        string? text, int take, CancellationToken ct)
    {
        var q = db.CounterActions.AsNoTracking().Where(a => a.At >= from && a.At < to);
        if (shiftId is { } shift) q = q.Where(a => a.ShiftId == shift);
        if (kind is { } k) q = q.Where(a => a.Kind == k);
        if (!string.IsNullOrWhiteSpace(text))
            q = q.Where(a => a.DocumentNumber.Contains(text) || a.CashierName.Contains(text) || (a.ProductName != null && a.ProductName.Contains(text)));
        var rows = await q.OrderByDescending(a => a.At).ThenByDescending(a => a.Id).Take(take).ToListAsync(ct);
        return rows.Select(a => new CounterActionDto(a.At, a.CashierName, a.ShiftId, a.DocumentNumber, a.Kind, a.ProductName, a.UnitName,
            a.QuantityBefore?.Value, a.QuantityAfter?.Value, a.Details)).ToList();
    }

    public async Task<IReadOnlyList<ShiftReviewDto>> GetShiftReviewsAsync(DateTime from, DateTime to, ShiftReviewRules rules, CancellationToken ct)
    {
        var shifts = await db.Shifts.AsNoTracking().Where(s => s.OpenedAt >= from && s.OpenedAt < to).OrderByDescending(s => s.OpenedAt).ToListAsync(ct);
        var shiftIds = shifts.Select(s => s.Id).ToList();
        var cashierIds = shifts.Select(s => s.CashierId).Distinct().ToList();
        var cashiers = await db.Users.AsNoTracking().Where(u => cashierIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.DisplayName, ct);

        var actions = await db.CounterActions.AsNoTracking().Where(a => a.ShiftId != null && shiftIds.Contains(a.ShiftId.Value))
            .GroupBy(a => new { a.ShiftId, a.Kind }).Select(g => new { g.Key.ShiftId, g.Key.Kind, Count = g.Count() }).ToListAsync(ct);
        int Count(Guid shiftId, params CounterActionKind[] kinds) => actions.Where(a => a.ShiftId == shiftId && kinds.Contains(a.Kind)).Sum(a => a.Count);

        var returns = await db.SalesReturns.AsNoTracking()
            .Where(r => r.ShiftId != null && shiftIds.Contains(r.ShiftId.Value))
            .Join(db.SalesInvoices, r => r.InvoiceId, i => i.Id, (r, i) => new { ShiftId = r.ShiftId!.Value, r.ReturnedAt, i.CompletedAt })
            .ToListAsync(ct);
        var window = TimeSpan.FromMinutes(rules.QuickReturnMinutes);

        return shifts.Select(s =>
        {
            var removals = Count(s.Id, RemovalKinds);
            var quickReturns = returns.Count(r => r.ShiftId == s.Id && r.ReturnedAt - r.CompletedAt <= window);
            // Ca chưa kết toán thì chưa có tiền lý thuyết để xem, giữ đúng nguyên tắc đếm mù
            var closed = s.Status != ShiftStatus.Open;
            var variance = s.Variance?.Amount;
            return new ShiftReviewDto(s.Id, cashiers.GetValueOrDefault(s.CashierId, ""), s.OpenedAt, s.ClosedAt,
                closed ? s.ExpectedCash.Amount : null, s.CountedCash?.Amount, variance, s.ExpenseTotal.Amount, s.Expenses.Count,
                removals, Count(s.Id, CounterActionKind.Reprint), quickReturns, rules.Evaluate(variance, removals, quickReturns));
        }).ToList();
    }

    public async Task<IReadOnlyList<ShiftExpenseDto>?> GetShiftExpensesAsync(Guid shiftId, CancellationToken ct) =>
        await db.Shifts.AsNoTracking().FirstOrDefaultAsync(s => s.Id == shiftId, ct) is { } shift ? ShiftExpenseDto.ListOf(shift) : null;
}
