using HardwareHub.Application.Abstractions;
using HardwareHub.Application.Abstractions.Messaging;
using HardwareHub.Application.Abstractions.Persistence;
using HardwareHub.Application.Abstractions.Services;
using HardwareHub.Application.Behaviors;
using HardwareHub.Application.Cash;
using HardwareHub.Domain.Common;
using HardwareHub.Domain.Debts;
using HardwareHub.Domain.Identity;

namespace HardwareHub.Application.Debts;

/// <summary>Một dòng trong danh sách công nợ: ai đang nợ bao nhiêu, quá hạn bao nhiêu.</summary>
public sealed record DebtorDto(Guid PartyId, string Code, string Name, string? Phone, long Outstanding, long Overdue,
    DateTime? OldestOpenAt, long CreditLimit);

public sealed record OpenDebtItemDto(Guid Id, string DocumentNumber, DateTime IncurredAt, DateOnly? DueDate,
    long Original, long Settled, long Outstanding, bool IsOverdue, string? ProjectName, string? Note);

public sealed record StatementLineDto(DateTime At, string DocumentNumber, string Description, long Increase, long Decrease, long Balance);

public sealed record DebtStatementDto(PartyType PartyType, Guid PartyId, string PartyCode, string PartyName, string? Phone, string? Address,
    DateOnly From, DateOnly To, long OpeningBalance, IReadOnlyList<StatementLineDto> Lines, long ClosingBalance);

public sealed record DebtPaymentDto(Guid Id, string Number, DateTime PaidAt, PartyType PartyType, Guid PartyId, string PartyName,
    long Amount, PaymentMethod? Method, bool IsWriteOff, string CreatedByName, string? Note,
    IReadOnlyList<AllocationDto> Allocations, long BalanceAfter);

public interface IDebtReadService
{
    Task<IReadOnlyList<DebtorDto>> GetDebtorsAsync(PartyType type, string[] terms, bool onlyWithDebt, DateOnly today, CancellationToken ct);
    Task<IReadOnlyList<OpenDebtItemDto>> GetOpenItemsAsync(PartyType type, Guid partyId, DateOnly today, CancellationToken ct);
    Task<DebtStatementDto> GetStatementAsync(PartyType type, Guid partyId, DateOnly from, DateOnly to, CancellationToken ct);
    Task<DebtPaymentDto?> GetPaymentAsync(Guid id, CancellationToken ct);
}

public sealed record GetDebtorsQuery(PartyType PartyType, string? Text = null, bool OnlyWithDebt = true) : IQuery<IReadOnlyList<DebtorDto>>;

internal sealed class GetDebtorsHandler(IDebtReadService reader, IClock clock) : IQueryHandler<GetDebtorsQuery, IReadOnlyList<DebtorDto>>
{
    public Task<IReadOnlyList<DebtorDto>> HandleAsync(GetDebtorsQuery q, CancellationToken ct) =>
        reader.GetDebtorsAsync(q.PartyType, SearchTerms.Split(q.Text), q.OnlyWithDebt, clock.Today, ct);
}

public sealed record GetOpenDebtItemsQuery(PartyType PartyType, Guid PartyId) : IQuery<IReadOnlyList<OpenDebtItemDto>>;

internal sealed class GetOpenDebtItemsHandler(IDebtReadService reader, IClock clock) : IQueryHandler<GetOpenDebtItemsQuery, IReadOnlyList<OpenDebtItemDto>>
{
    public Task<IReadOnlyList<OpenDebtItemDto>> HandleAsync(GetOpenDebtItemsQuery q, CancellationToken ct) =>
        reader.GetOpenItemsAsync(q.PartyType, q.PartyId, clock.Today, ct);
}

public sealed record GetDebtStatementQuery(PartyType PartyType, Guid PartyId, DateOnly From, DateOnly To) : IQuery<DebtStatementDto>;

internal sealed class GetDebtStatementHandler(IDebtReadService reader) : IQueryHandler<GetDebtStatementQuery, DebtStatementDto>
{
    public Task<DebtStatementDto> HandleAsync(GetDebtStatementQuery q, CancellationToken ct)
    {
        if (q.To < q.From) throw new ValidationException(["Ngày kết thúc phải sau ngày bắt đầu."]);
        return reader.GetStatementAsync(q.PartyType, q.PartyId, q.From, q.To, ct);
    }
}

public sealed record GetDebtPaymentQuery(Guid Id) : IQuery<DebtPaymentDto?>;

internal sealed class GetDebtPaymentHandler(IDebtReadService reader) : IQueryHandler<GetDebtPaymentQuery, DebtPaymentDto?>
{
    public Task<DebtPaymentDto?> HandleAsync(GetDebtPaymentQuery q, CancellationToken ct) => reader.GetPaymentAsync(q.Id, ct);
}

/// <summary>Trả nợ nhà cung cấp (phiếu chi PC), trừ vào phiếu nhập cũ nhất trước.</summary>
public sealed record PaySupplierCommand(
    Guid SupplierId,
    long Amount,
    PaymentMethod Method,
    IReadOnlyList<Guid>? ChosenDebtItemIds = null,
    string? Note = null,
    MoneySource? PaidFrom = null,
    Guid? PaidShiftId = null,
    string? IdempotencyKey = null) : ICommand<CollectDebtResult>, IRequirePermission, IValidatable, IIdempotentCommand
{
    public Permission RequiredPermission => Permission.ReceiveGoods;

    public IEnumerable<string> Validate()
    {
        if (Amount <= 0) yield return "Số tiền trả phải lớn hơn 0.";
        foreach (var error in DrawerCash.Validate(Method == PaymentMethod.Cash, PaidFrom, PaidShiftId)) yield return error;
    }
}

internal sealed class PaySupplierHandler(
    ISupplierRepository suppliers,
    IDebtRepository debts,
    IShiftRepository shifts,
    IDocumentNumberGenerator numbers,
    ICurrentUser user,
    IClock clock) : ICommandHandler<PaySupplierCommand, CollectDebtResult>
{
    public async Task<CollectDebtResult> HandleAsync(PaySupplierCommand cmd, CancellationToken ct)
    {
        var now = clock.Now;
        var supplier = await suppliers.FindAsync(cmd.SupplierId, ct) ?? throw new NotFoundException("nhà cung cấp", cmd.SupplierId);
        var open = await debts.GetOpenItemsAsync(PartyType.Supplier, supplier.Id, ct);
        var outstanding = open.Aggregate(Money.Zero, (s, i) => s + i.Outstanding);
        if (new Money(cmd.Amount) > outstanding)
            throw new DomainException($"Số tiền trả lớn hơn số đang nợ nhà cung cấp ({outstanding.Amount:N0}đ).");

        // Chỉ tiền mặt lấy từ két mới ghi vào ca
        var drawer = await shifts.FindShiftAsync(cmd.PaidFrom, cmd.PaidShiftId, ct);
        var number = await numbers.NextAsync(DocumentType.SupplierPayment, now, ct);
        var payment = DebtPayment.Record(number, PartyType.Supplier, supplier.Id, new Money(cmd.Amount), cmd.Method,
            open, user.UserId, now, drawer, cmd.ChosenDebtItemIds, cmd.Note);
        debts.AddPayment(payment);

        return new CollectDebtResult(payment.Id, number,
            payment.Allocations.Select(a => new AllocationDto(a.DebtDocumentNumber, a.Amount.Amount)).ToList(),
            payment.UnallocatedAmount.Amount);
    }
}

/// <summary>Xóa nợ lẻ cho khách ("bỏ 35.000đ"), chỉ chủ/quản lý.</summary>
public sealed record WriteOffCustomerDebtCommand(Guid CustomerId, long Amount, string Reason, string? IdempotencyKey = null)
    : ICommand<string>, IRequirePermission, IValidatable, IIdempotentCommand
{
    public Permission RequiredPermission => Permission.WriteOffDebt;

    public IEnumerable<string> Validate()
    {
        if (Amount <= 0) yield return "Số tiền xóa nợ phải lớn hơn 0.";
        if (string.IsNullOrWhiteSpace(Reason)) yield return "Cần ghi lý do xóa nợ.";
    }
}

internal sealed class WriteOffCustomerDebtHandler(IDebtRepository debts, IDocumentNumberGenerator numbers, ICurrentUser user, IClock clock)
    : ICommandHandler<WriteOffCustomerDebtCommand, string>
{
    public async Task<string> HandleAsync(WriteOffCustomerDebtCommand cmd, CancellationToken ct)
    {
        var now = clock.Now;
        var open = await debts.GetOpenItemsAsync(PartyType.Customer, cmd.CustomerId, ct);
        var number = await numbers.NextAsync(DocumentType.CustomerReceipt, now, ct);
        debts.AddPayment(DebtPayment.WriteOff(number, PartyType.Customer, cmd.CustomerId, new Money(cmd.Amount), open, user.UserId, now, cmd.Reason));
        return number;
    }
}
