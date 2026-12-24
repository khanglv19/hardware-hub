using HardwareHub.Application.Abstractions;
using HardwareHub.Application.Abstractions.Messaging;
using HardwareHub.Application.Abstractions.Persistence;
using HardwareHub.Application.Abstractions.Services;
using HardwareHub.Application.Behaviors;
using HardwareHub.Domain.Common;
using HardwareHub.Domain.Debts;
using HardwareHub.Domain.Identity;

namespace HardwareHub.Application.Debts;

/// <param name="ChosenDebtItemIds">Chọn tay các khoản cần trừ; bỏ trống = trừ khoản cũ nhất trước (FIFO).</param>
public sealed record CollectCustomerDebtCommand(
    Guid CustomerId,
    long Amount,
    PaymentMethod Method,
    IReadOnlyList<Guid>? ChosenDebtItemIds = null,
    string? Note = null,
    string? IdempotencyKey = null) : ICommand<CollectDebtResult>, IRequirePermission, IValidatable, IIdempotentCommand
{
    public Permission RequiredPermission => Permission.CollectDebt;

    public IEnumerable<string> Validate()
    {
        if (Amount <= 0) yield return "Số tiền thu phải lớn hơn 0.";
    }
}

public sealed record AllocationDto(string DocumentNumber, long Amount);

public sealed record CollectDebtResult(Guid PaymentId, string Number, IReadOnlyList<AllocationDto> Allocations, long Unallocated);

internal sealed class CollectCustomerDebtHandler(
    ICustomerRepository customers,
    IDebtRepository debts,
    IShiftRepository shifts,
    IDocumentNumberGenerator numbers,
    ICurrentUser user,
    IClock clock) : ICommandHandler<CollectCustomerDebtCommand, CollectDebtResult>
{
    public async Task<CollectDebtResult> HandleAsync(CollectCustomerDebtCommand cmd, CancellationToken ct)
    {
        var now = clock.Now;
        var customer = await customers.FindAsync(cmd.CustomerId, ct) ?? throw new NotFoundException("khách hàng", cmd.CustomerId);
        if (customer.IsWalkIn) throw new DomainException("Khách lẻ không có công nợ.");

        var shift = await shifts.GetOpenShiftAsync(user.UserId, ct);
        if (shift is null && cmd.Method == PaymentMethod.Cash)
            throw new DomainException("Thu tiền mặt cần mở ca trước.");

        var open = await debts.GetOpenItemsAsync(PartyType.Customer, customer.Id, ct);
        var number = await numbers.NextAsync(DocumentType.CustomerReceipt, now, ct);

        var payment = DebtPayment.Record(number, PartyType.Customer, customer.Id, new Money(cmd.Amount), cmd.Method,
            open, user.UserId, now, shift?.Id, cmd.ChosenDebtItemIds, cmd.Note);
        debts.AddPayment(payment);

        return new CollectDebtResult(payment.Id, number,
            payment.Allocations.Select(a => new AllocationDto(a.DebtDocumentNumber, a.Amount.Amount)).ToList(),
            payment.UnallocatedAmount.Amount);
    }
}
