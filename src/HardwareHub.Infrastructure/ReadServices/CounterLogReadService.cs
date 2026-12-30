using HardwareHub.Application.Cash;
using HardwareHub.Application.Sales;
using HardwareHub.Domain.Cash;
using HardwareHub.Domain.Common;
using HardwareHub.Domain.Sales;
using HardwareHub.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace HardwareHub.Infrastructure.ReadServices;

internal sealed class CounterLogReadService(HardwareHubDbContext db) : ICounterLogReadService
{
    private sealed record ShiftCash(Guid ShiftId, long Amount);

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
        var inRange = db.Shifts.AsNoTracking().Where(s => s.OpenedAt >= from && s.OpenedAt < to);
        var shifts = await inRange.OrderByDescending(s => s.OpenedAt).Select(s => new
        {
            s.Id, s.OpenedAt, s.ClosedAt, s.Status, s.OpeningCash, s.CountedCash,
            Cashier = db.Users.Where(u => u.Id == s.CashierId).Select(u => u.DisplayName).First(),
            Removals = db.CounterActions.Count(a => a.ShiftId == s.Id && RemovalKinds.Contains(a.Kind)),
            Reprints = db.CounterActions.Count(a => a.ShiftId == s.Id && a.Kind == CounterActionKind.Reprint),
        }).ToListAsync(ct);

        // Tiền mặt lý thuyết = đầu ca + thu − chi, giống Shift.ExpectedCash nhưng không phải tải mọi lần thu của ca
        var cash = await db.Database.SqlQuery<ShiftCash>($"""
            SELECT t.ShiftId, SUM(t.Amount * t.Direction) AS Amount
            FROM cash.Shifts s JOIN cash.CashTransactions t ON t.ShiftId = s.Id
            WHERE s.OpenedAt >= {from} AND s.OpenedAt < {to} AND t.Method = {(int)PaymentMethod.Cash}
            GROUP BY t.ShiftId
            """).ToDictionaryAsync(c => c.ShiftId, c => c.Amount, ct);
        var expenses = (await inRange.SelectMany(s => s.Transactions.Where(t => t.Category == CashCategory.Expense)
                .Select(t => new { ShiftId = s.Id, t.Direction, t.Amount, t.DocumentNumber })).ToListAsync(ct)).ToLookup(t => t.ShiftId);

        var returns = await inRange.Join(db.SalesReturns, s => s.Id, r => r.ShiftId, (s, r) => r)
            .Join(db.SalesInvoices, r => r.InvoiceId, i => i.Id, (r, i) => new { r.ShiftId, r.ReturnedAt, i.CompletedAt })
            .ToListAsync(ct);
        var window = TimeSpan.FromMinutes(rules.QuickReturnMinutes);

        return shifts.Select(s =>
        {
            var quickReturns = returns.Count(r => r.ShiftId == s.Id && r.ReturnedAt - r.CompletedAt <= window);
            var spent = expenses[s.Id].Where(t => t.Direction == CashDirection.Out).ToList();
            var cancelled = expenses[s.Id].Where(t => t.Direction == CashDirection.In).Select(t => t.DocumentNumber).ToHashSet();
            var expected = s.OpeningCash.Amount + cash.GetValueOrDefault(s.Id);
            var variance = s.CountedCash?.Amount - expected;
            return new ShiftReviewDto(s.Id, s.Cashier, s.OpenedAt, s.ClosedAt,
                // Ca chưa kết toán thì chưa có tiền lý thuyết để xem, giữ đúng nguyên tắc đếm mù
                s.Status == ShiftStatus.Open ? null : expected, s.CountedCash?.Amount, variance,
                spent.Where(t => t.DocumentNumber is null || !cancelled.Contains(t.DocumentNumber)).Sum(t => t.Amount.Amount), spent.Count,
                s.Removals, s.Reprints, quickReturns, rules.Evaluate(variance, s.Removals, quickReturns));
        }).ToList();
    }

    public async Task<IReadOnlyList<ShiftExpenseDto>?> GetShiftExpensesAsync(Guid shiftId, CancellationToken ct) =>
        await db.Shifts.AsNoTracking().FirstOrDefaultAsync(s => s.Id == shiftId, ct) is { } shift ? ShiftExpenseDto.ListOf(shift) : null;
}
