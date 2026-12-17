using HardwareHub.Application.Abstractions;
using HardwareHub.Application.Abstractions.Messaging;
using HardwareHub.Application.Abstractions.Persistence;
using HardwareHub.Application.Abstractions.Services;
using HardwareHub.Application.Behaviors;
using HardwareHub.Domain.Cash;
using HardwareHub.Domain.Common;
using HardwareHub.Domain.Identity;

namespace HardwareHub.Application.Cash;

public sealed record OpenShiftCommand(long OpeningCash) : ICommand<Guid>, IRequirePermission
{
    public Permission RequiredPermission => Permission.ManageShift;
}

internal sealed class OpenShiftHandler(IShiftRepository shifts, ICurrentUser user, IClock clock) : ICommandHandler<OpenShiftCommand, Guid>
{
    public async Task<Guid> HandleAsync(OpenShiftCommand cmd, CancellationToken ct)
    {
        if (await shifts.GetOpenShiftAsync(user.UserId, ct) is not null)
            throw new DomainException("Bạn đang có ca chưa chốt.");
        var shift = Shift.Open(user.UserId, new Money(cmd.OpeningCash), clock.Now);
        shifts.Add(shift);
        return shift.Id;
    }
}

public sealed record RecordExpenseCommand(long Amount, string Note, PaymentMethod Method = PaymentMethod.Cash) : ICommand<Unit>, IRequirePermission
{
    public Permission RequiredPermission => Permission.ManageShift;
}

internal sealed class RecordExpenseHandler(IShiftRepository shifts, ICurrentUser user, IClock clock) : ICommandHandler<RecordExpenseCommand, Unit>
{
    public async Task<Unit> HandleAsync(RecordExpenseCommand cmd, CancellationToken ct)
    {
        var shift = await shifts.GetOpenShiftAsync(user.UserId, ct) ?? throw new DomainException("Chưa mở ca.");
        shift.Record(CashDirection.Out, CashCategory.Expense, cmd.Method, new Money(cmd.Amount), clock.Now, cmd.Note);
        return Unit.Value;
    }
}

public sealed record CloseShiftCommand(long CountedCash, string? VarianceNote) : ICommand<ShiftSummary>, IRequirePermission
{
    public Permission RequiredPermission => Permission.ManageShift;
}

public sealed record ShiftSummary(Guid ShiftId, DateTime OpenedAt, long OpeningCash, long ExpectedCash, long BankTransfer, long? CountedCash, long? Variance, ShiftStatus Status);

internal sealed class CloseShiftHandler(IShiftRepository shifts, ICurrentUser user, IClock clock) : ICommandHandler<CloseShiftCommand, ShiftSummary>
{
    public async Task<ShiftSummary> HandleAsync(CloseShiftCommand cmd, CancellationToken ct)
    {
        var shift = await shifts.GetOpenShiftAsync(user.UserId, ct) ?? throw new DomainException("Không có ca đang mở.");
        shift.Close(new Money(cmd.CountedCash), cmd.VarianceNote, clock.Now);
        return shift.ToSummary();
    }
}

public sealed record GetCurrentShiftQuery : IQuery<ShiftSummary?>;

internal sealed class GetCurrentShiftHandler(IShiftRepository shifts, ICurrentUser user) : IQueryHandler<GetCurrentShiftQuery, ShiftSummary?>
{
    public async Task<ShiftSummary?> HandleAsync(GetCurrentShiftQuery query, CancellationToken ct) =>
        (await shifts.GetOpenShiftAsync(user.UserId, ct))?.ToSummary();
}

internal static class ShiftMapping
{
    public static ShiftSummary ToSummary(this Shift s) => new(s.Id, s.OpenedAt, s.OpeningCash.Amount, s.ExpectedCash.Amount,
        s.TotalBankTransfer.Amount, s.CountedCash?.Amount, s.Variance?.Amount, s.Status);
}
