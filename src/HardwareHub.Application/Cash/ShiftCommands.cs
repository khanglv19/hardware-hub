using HardwareHub.Application.Abstractions.Messaging;
using HardwareHub.Application.Abstractions.Persistence;
using HardwareHub.Application.Abstractions.Services;
using HardwareHub.Application.Behaviors;
using HardwareHub.Application.Settings;
using HardwareHub.Domain.Cash;
using HardwareHub.Domain.Common;
using HardwareHub.Domain.Identity;

namespace HardwareHub.Application.Cash;

/// <summary>
/// Đăng nhập là vào bán hàng ngay: chưa có ca đang mở thì tự mở ca với tiền dự phòng trong cài đặt.
/// Trả về id ca đang mở (mới hoặc cũ).
/// </summary>
public sealed record EnsureShiftOpenCommand : ICommand<Guid>, IRequirePermission
{
    public Permission RequiredPermission => Permission.ManageShift;
}

internal sealed class EnsureShiftOpenHandler(IShiftRepository shifts, ICurrentUser user, IClock clock, IStoreSettings settings)
    : ICommandHandler<EnsureShiftOpenCommand, Guid>
{
    public async Task<Guid> HandleAsync(EnsureShiftOpenCommand cmd, CancellationToken ct)
    {
        if (await shifts.GetOpenShiftAsync(user.UserId, ct) is { } open) return open.Id;
        var store = await settings.GetStoreAsync(ct);
        var shift = Shift.Open(user.UserId, new Money(Math.Max(0, store.CashFloat)), clock.Now);
        shifts.Add(shift);
        return shift.Id;
    }
}

// ---------- Chi vặt ----------

/// <summary>Một khoản chi vặt lấy từ két; <paramref name="CancelReason"/> khác null là đã hủy.</summary>
public sealed record ShiftExpenseDto(string Number, DateTime At, long Amount, string Note, string? CancelReason)
{
    public static List<ShiftExpenseDto> ListOf(Shift shift) => shift.Expenses.Select(From).ToList();
    public static ShiftExpenseDto From(ShiftExpense e) => new(e.Number, e.SpentAt, e.Amount.Amount, e.Note, e.CancelReason);
}

/// <summary>Ghi khoản chi lấy tiền trong két của ca đang mở. Không cần duyệt, quản trị xem lại từng khoản ở Các ca bán hàng.</summary>
public sealed record RecordExpenseCommand(long Amount, string Note, string? IdempotencyKey = null)
    : ICommand<ShiftExpenseDto>, IRequirePermission, IValidatable, IIdempotentCommand
{
    internal const int MaxTextLength = 200;

    public Permission RequiredPermission => Permission.ManageShift;

    public IEnumerable<string> Validate()
    {
        if (Amount <= 0) yield return "Số tiền chi phải lớn hơn 0.";
        if (string.IsNullOrWhiteSpace(Note)) yield return "Khoản chi cần ghi nội dung.";
        else if (Note.Trim().Length > MaxTextLength) yield return $"Nội dung chi dài tối đa {MaxTextLength} ký tự.";
    }
}

internal sealed class RecordExpenseHandler(IShiftRepository shifts, IDocumentNumberGenerator numbers, ICurrentUser user, IClock clock)
    : ICommandHandler<RecordExpenseCommand, ShiftExpenseDto>
{
    public async Task<ShiftExpenseDto> HandleAsync(RecordExpenseCommand cmd, CancellationToken ct)
    {
        var shift = await shifts.GetOpenShiftAsync(user.UserId, ct) ?? throw new DomainException("Chưa mở ca.");
        var now = clock.Now;
        var number = await numbers.NextAsync(DocumentType.PettyCash, now, ct);
        shift.RecordExpense(new Money(cmd.Amount), cmd.Note, number, now);
        return ShiftExpenseDto.From(shift.Expenses.Single(e => e.Number == number));
    }
}

/// <summary>Hủy khoản chi ghi nhầm trong ca đang mở của mình; ca đã kết toán thì không hủy được nữa.</summary>
public sealed record CancelExpenseCommand(string Number, string Reason, string? IdempotencyKey = null)
    : ICommand<Unit>, IRequirePermission, IValidatable, IIdempotentCommand
{
    public Permission RequiredPermission => Permission.ManageShift;

    public IEnumerable<string> Validate()
    {
        if (string.IsNullOrWhiteSpace(Reason)) yield return "Hủy khoản chi cần ghi lý do.";
        else if (Reason.Trim().Length > RecordExpenseCommand.MaxTextLength) yield return $"Lý do hủy dài tối đa {RecordExpenseCommand.MaxTextLength} ký tự.";
    }
}

internal sealed class CancelExpenseHandler(IShiftRepository shifts, ICurrentUser user, IClock clock) : ICommandHandler<CancelExpenseCommand, Unit>
{
    public async Task<Unit> HandleAsync(CancelExpenseCommand cmd, CancellationToken ct)
    {
        var shift = await shifts.GetOpenShiftAsync(user.UserId, ct) ?? throw new DomainException("Chưa mở ca.");
        shift.CancelExpense(cmd.Number, cmd.Reason, clock.Now);
        return Unit.Value;
    }
}

/// <summary>Các khoản chi mình đã ghi trong ca đang mở. Chỉ có số thu ngân tự nhập nên không lộ gì trước khi đếm tiền.</summary>
public sealed record GetMyExpensesQuery : IQuery<IReadOnlyList<ShiftExpenseDto>>;

internal sealed class GetMyExpensesHandler(IShiftRepository shifts, ICurrentUser user) : IQueryHandler<GetMyExpensesQuery, IReadOnlyList<ShiftExpenseDto>>
{
    public async Task<IReadOnlyList<ShiftExpenseDto>> HandleAsync(GetMyExpensesQuery query, CancellationToken ct) =>
        await shifts.GetOpenShiftAsync(user.UserId, ct) is { } shift ? ShiftExpenseDto.ListOf(shift) : [];
}

internal static class ShiftMapping
{
    public static CloseOutDto ToCloseOut(this Shift s)
    {
        var tx = s.Transactions;
        var sales = tx.Where(t => t.Category == CashCategory.Sale).ToList();
        var refunds = tx.Where(t => t.Category == CashCategory.SaleRefund).ToList();
        var byMethod = Enum.GetValues<PaymentMethod>()
            .Select(m => new PaymentMethodTotal(m,
                sales.Where(t => t.Method == m).Sum(t => t.Amount.Amount) - refunds.Where(t => t.Method == m).Sum(t => t.Amount.Amount)))
            .Where(p => p.Method == PaymentMethod.Cash || p.Amount != 0)
            .ToList();
        var cash = tx.Where(t => t.Method == PaymentMethod.Cash).ToList();
        return new CloseOutDto(
            s.Id, s.OpenedAt, s.ClosedAt, s.OpeningCash.Amount,
            Revenue: byMethod.Sum(p => p.Amount),
            CashRevenue: byMethod.First(p => p.Method == PaymentMethod.Cash).Amount,
            CashIn: cash.Where(t => t.Direction == CashDirection.In && t.Category is not (CashCategory.Sale or CashCategory.Expense)).Sum(t => t.Amount.Amount),
            CashOut: cash.Where(t => t.Direction == CashDirection.Out && t.Category is not (CashCategory.SaleRefund or CashCategory.Expense)).Sum(t => t.Amount.Amount)
                + s.ExpenseTotal.Amount,
            ExpectedCash: s.ExpectedCash.Amount,
            RevenueByMethod: byMethod,
            Expenses: ShiftExpenseDto.ListOf(s),
            Count: CashCounts.Parse(s.CashCount),
            CountedCash: s.CountedCash?.Amount);
    }
}

// ---------- Kết toán ----------

/// <summary>Mệnh giá tiền Việt Nam đếm khi kết toán và đếm dự phòng.</summary>
public static class CashCounts
{
    public static readonly long[] Denominations = [500_000, 200_000, 100_000, 50_000, 20_000, 10_000, 5_000, 2_000, 1_000];

    public static string? Format(IReadOnlyList<CashCountLine>? lines) =>
        lines is null || lines.All(l => l.Count == 0) ? null
            : string.Join(';', lines.Where(l => l.Count > 0).Select(l => $"{l.Denomination}x{l.Count}"));

    public static IReadOnlyList<CashCountLine> Parse(string? text)
    {
        var counts = (text ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries)
            .Select(p => p.Split('x'))
            .Where(p => p.Length == 2 && long.TryParse(p[0], out _) && int.TryParse(p[1], out _))
            .ToDictionary(p => long.Parse(p[0]), p => int.Parse(p[1]));
        return Denominations.Select(d => new CashCountLine(d, counts.GetValueOrDefault(d))).ToList();
    }
}

public sealed record CashCountLine(long Denomination, int Count)
{
    public long Amount => Denomination * Count;
}

public sealed record PaymentMethodTotal(PaymentMethod Method, long Amount)
{
    public string Name => Method.DisplayName();
}

/// <summary>
/// Số liệu phiếu kết toán. Tiền lý thuyết = dự phòng + doanh thu tiền mặt + tiền thu khác − tiền chi.
/// Tiền cần nộp = tiền đếm được − dự phòng (dự phòng để lại két cho ca sau).
/// </summary>
public sealed record CloseOutDto(
    Guid ShiftId,
    DateTime OpenedAt,
    DateTime? ClosedAt,
    long Float,
    long Revenue,
    long CashRevenue,
    long CashIn,
    long CashOut,
    long ExpectedCash,
    IReadOnlyList<PaymentMethodTotal> RevenueByMethod,
    IReadOnlyList<ShiftExpenseDto> Expenses,
    IReadOnlyList<CashCountLine> Count,
    long? CountedCash)
{
    public long? Variance => CountedCash - ExpectedCash;
    public long? CashToHandIn => CountedCash is { } c ? Math.Max(0, c - Float) : null;
}

/// <summary>
/// Những gì thu ngân được biết trước khi đếm tiền. Kết toán đếm mù: không có doanh thu hay tiền lý thuyết,
/// số liệu đầy đủ chỉ trả về sau khi đã lưu số đếm.
/// </summary>
public sealed record OpenShiftDto(Guid ShiftId, DateTime OpenedAt, long Float);

public sealed record GetOpenShiftQuery : IQuery<OpenShiftDto?>;

internal sealed class GetOpenShiftHandler(IShiftRepository shifts, ICurrentUser user) : IQueryHandler<GetOpenShiftQuery, OpenShiftDto?>
{
    public async Task<OpenShiftDto?> HandleAsync(GetOpenShiftQuery query, CancellationToken ct) =>
        await shifts.GetOpenShiftAsync(user.UserId, ct) is { } s ? new OpenShiftDto(s.Id, s.OpenedAt, s.OpeningCash.Amount) : null;
}

/// <summary>Kết toán ca đang mở: lưu số tờ từng mệnh giá, chốt ca, trả về số liệu để in phiếu kết toán.</summary>
public sealed record CloseOutShiftCommand(IReadOnlyList<CashCountLine> Count, string? Note = null, string? IdempotencyKey = null)
    : ICommand<CloseOutDto>, IRequirePermission, IValidatable, IIdempotentCommand
{
    public Permission RequiredPermission => Permission.ManageShift;

    public IEnumerable<string> Validate()
    {
        if (Count is null) { yield return "Chưa nhập số tiền đếm được."; yield break; }
        if (Count.Any(l => l.Count < 0)) yield return "Số tờ không được âm.";
        if (Count.Any(l => !CashCounts.Denominations.Contains(l.Denomination))) yield return "Có mệnh giá không dùng để kết toán.";
        if (Count.DistinctBy(l => l.Denomination).Count() != Count.Count) yield return "Mỗi mệnh giá chỉ được nhập một lần.";
    }
}

internal sealed class CloseOutShiftHandler(IShiftRepository shifts, ICurrentUser user, IClock clock) : ICommandHandler<CloseOutShiftCommand, CloseOutDto>
{
    public async Task<CloseOutDto> HandleAsync(CloseOutShiftCommand cmd, CancellationToken ct)
    {
        var shift = await shifts.GetOpenShiftAsync(user.UserId, ct) ?? throw new DomainException("Không có ca đang mở để kết toán.");
        shift.Close(new Money(cmd.Count.Sum(l => l.Amount)), cmd.Note, clock.Now, CashCounts.Format(cmd.Count));
        return shift.ToCloseOut();
    }
}
