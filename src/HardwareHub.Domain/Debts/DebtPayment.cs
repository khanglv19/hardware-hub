using HardwareHub.Domain.Common;

namespace HardwareHub.Domain.Debts;

public enum DebtPaymentKind
{
    Payment = 1,  // Tiền mặt/chuyển khoản
    WriteOff = 2, // Xóa nợ lẻ, cần lý do
    ReturnCredit = 3, // Trả hàng, trừ vào công nợ
}

/// <summary>
/// Phiếu thu nợ khách (PT) hoặc phiếu chi trả nợ NCC (PC). Phân bổ vào các khoản nợ mở.
/// Phần chưa phân bổ hết được giữ làm số dư trả trước của khách.
/// </summary>
public sealed class DebtPayment : AggregateRoot
{
    private readonly List<DebtAllocation> _allocations = [];

    public string Number { get; private set; } = null!;
    public PartyType PartyType { get; private set; }
    public Guid PartyId { get; private set; }
    public DateTime PaidAt { get; private set; }
    public Money Amount { get; private set; }
    public DebtPaymentKind Kind { get; private set; }
    public PaymentMethod? Method { get; private set; }
    public Guid? ShiftId { get; private set; }
    public Guid CreatedBy { get; private set; }
    public string? Note { get; private set; }

    public IReadOnlyList<DebtAllocation> Allocations => _allocations;
    public Money UnallocatedAmount => Amount - _allocations.Aggregate(Money.Zero, (s, a) => s + a.Amount);

    private DebtPayment() { }

    /// <summary>Lập phiếu và phân bổ: nếu không chỉ định khoản, trừ vào khoản cũ nhất trước.</summary>
    public static DebtPayment Record(string number, PartyType partyType, Guid partyId, Money amount,
        PaymentMethod method, IReadOnlyList<DebtItem> openItems, Guid createdBy, DateTime at,
        Guid? shiftId = null, IReadOnlyList<Guid>? chosenItemIds = null, string? note = null)
    {
        var payment = Create(number, partyType, partyId, amount, DebtPaymentKind.Payment, method, createdBy, at, shiftId, note);
        payment.Allocate(openItems, chosenItemIds);
        payment.Raise(new DebtPaymentRecorded(payment.Id, payment.Number, partyType, partyId, amount, method, shiftId, at));
        return payment;
    }

    /// <summary>Xóa nợ lẻ ("bỏ 35.000đ"), bắt buộc có lý do.</summary>
    public static DebtPayment WriteOff(string number, PartyType partyType, Guid partyId, Money amount,
        IReadOnlyList<DebtItem> openItems, Guid approvedBy, DateTime at, string reason)
    {
        var payment = Create(number, partyType, partyId, amount, DebtPaymentKind.WriteOff, null, approvedBy, at, null,
            Guard.NotBlank(reason, "Lý do xóa nợ"));
        payment.Allocate(openItems, null);
        if (payment.UnallocatedAmount.IsPositive) throw new DomainException("Số tiền xóa nợ lớn hơn số đang nợ.");
        return payment;
    }

    /// <summary>
    /// Trả hàng trừ vào công nợ: trừ khoản của chứng từ gốc trước (nếu còn mở), rồi các khoản cũ nhất.
    /// Không phát sinh tiền nên không vào quỹ ca.
    /// </summary>
    public static DebtPayment ReturnCredit(string number, PartyType partyType, Guid partyId, Money amount,
        IReadOnlyList<DebtItem> openItems, Guid? preferredSourceDocumentId, Guid createdBy, DateTime at, string note)
    {
        var payment = Create(number, partyType, partyId, amount, DebtPaymentKind.ReturnCredit, null, createdBy, at, null, note);
        var order = openItems
            .OrderBy(i => i.SourceDocumentId == preferredSourceDocumentId ? 0 : 1)
            .ThenBy(i => i.IncurredAt).ThenBy(i => i.SourceDocumentNumber)
            .Select(i => i.Id).ToList();
        payment.Allocate(openItems, order);
        if (payment.UnallocatedAmount.IsPositive)
            throw new DomainException($"Chỉ trừ được {amount - payment.UnallocatedAmount} vào công nợ (số đang nợ). Chọn hoàn tiền mặt hoặc chuyển khoản.");
        return payment;
    }

    private static DebtPayment Create(string number, PartyType partyType, Guid partyId, Money amount, DebtPaymentKind kind,
        PaymentMethod? method, Guid createdBy, DateTime at, Guid? shiftId, string? note)
    {
        if (!amount.IsPositive) throw new DomainException("Số tiền phải lớn hơn 0.");
        return new DebtPayment
        {
            Number = Guard.NotBlank(number, "Số phiếu"),
            PartyType = partyType,
            PartyId = partyId,
            Amount = amount,
            Kind = kind,
            Method = method,
            CreatedBy = createdBy,
            PaidAt = at,
            ShiftId = shiftId,
            Note = note,
        };
    }

    private void Allocate(IReadOnlyList<DebtItem> openItems, IReadOnlyList<Guid>? chosenItemIds)
    {
        if (openItems.Any(i => i.PartyId != PartyId || i.PartyType != PartyType))
            throw new DomainException("Có khoản nợ không thuộc đối tượng này.");

        var ordered = chosenItemIds is { Count: > 0 }
            ? chosenItemIds.Select(id => openItems.SingleOrDefault(i => i.Id == id)
                                         ?? throw new DomainException("Khoản nợ được chọn không còn mở.")).ToList()
            : openItems.OrderBy(i => i.IncurredAt).ThenBy(i => i.SourceDocumentNumber).ToList();

        foreach (var (item, amount) in FifoAllocator.Allocate(Amount, ordered))
        {
            item.Settle(amount);
            _allocations.Add(DebtAllocation.Create(item.Id, item.SourceDocumentNumber, amount));
        }
    }
}

public sealed class DebtAllocation : Entity
{
    public Guid DebtItemId { get; private set; }
    public string DebtDocumentNumber { get; private set; } = null!;
    public Money Amount { get; private set; }

    private DebtAllocation() { }

    internal static DebtAllocation Create(Guid itemId, string documentNumber, Money amount) =>
        new() { DebtItemId = itemId, DebtDocumentNumber = documentNumber, Amount = amount };
}

/// <summary>Đã thu nợ khách hoặc trả nợ NCC: module Quỹ ghi tiền vào ca.</summary>
public sealed record DebtPaymentRecorded(
    Guid PaymentId,
    string Number,
    PartyType PartyType,
    Guid PartyId,
    Money Amount,
    PaymentMethod Method,
    Guid? ShiftId,
    DateTime OccurredAt) : IDomainEvent;
