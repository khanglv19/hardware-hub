using HardwareHub.Domain.Common;

namespace HardwareHub.Domain.Debts;

public enum PartyType
{
    Customer = 1, // Khách nợ cửa hàng (phải thu)
    Supplier = 2, // Cửa hàng nợ NCC (phải trả)
}

public enum DebtSource
{
    OpeningBalance = 1, // Nợ chuyển từ Excel
    SalesInvoice = 2,
    PurchaseReceipt = 3,
}

/// <summary>
/// Một khoản nợ mở (một hóa đơn còn nợ, hoặc nợ đầu kỳ). Công nợ của khách = tổng phần còn lại các khoản.
/// Phiếu thu phân bổ vào từng khoản, mặc định cũ nhất trước (FIFO).
/// </summary>
public sealed class DebtItem : AggregateRoot
{
    public PartyType PartyType { get; private set; }
    public Guid PartyId { get; private set; }
    public DebtSource Source { get; private set; }
    public Guid? SourceDocumentId { get; private set; }
    public string SourceDocumentNumber { get; private set; } = null!;
    public Guid? CustomerProjectId { get; private set; }
    public DateTime IncurredAt { get; private set; }
    public DateOnly? DueDate { get; private set; }
    public Money OriginalAmount { get; private set; }
    public Money SettledAmount { get; private set; }
    public string? Note { get; private set; }
    public bool IsVoided { get; private set; }

    public Money Outstanding => IsVoided ? Money.Zero : OriginalAmount - SettledAmount;
    public bool IsSettled => Outstanding.IsZero;

    public bool IsOverdue(DateOnly today) => !IsSettled && DueDate is { } due && today > due;

    private DebtItem() { }

    public static DebtItem Open(PartyType partyType, Guid partyId, DebtSource source, DocumentInfo document,
        DateTime incurredAt, Money amount, int? termDays = null, Guid? projectId = null, string? note = null)
    {
        if (!amount.IsPositive) throw new DomainException("Số tiền nợ phải lớn hơn 0.");
        return new DebtItem
        {
            PartyType = partyType,
            PartyId = partyId,
            Source = source,
            SourceDocumentId = document.Id,
            SourceDocumentNumber = Guard.NotBlank(document.Number, "Số chứng từ"),
            CustomerProjectId = projectId,
            IncurredAt = incurredAt,
            DueDate = termDays is { } d ? DateOnly.FromDateTime(incurredAt).AddDays(d) : null,
            OriginalAmount = amount,
            SettledAmount = Money.Zero,
            Note = note,
        };
    }

    internal void Settle(Money amount)
    {
        if (!amount.IsPositive) throw new DomainException("Số tiền trả phải lớn hơn 0.");
        if (amount > Outstanding) throw new DomainException($"Số tiền trả vượt số còn nợ của {SourceDocumentNumber}.");
        SettledAmount += amount;
    }

    /// <summary>Hủy khoản nợ khi hóa đơn gốc bị hủy. Không được hủy nếu đã có tiền trả vào.</summary>
    public void Void()
    {
        if (SettledAmount.IsPositive)
            throw new DomainException($"Khoản nợ {SourceDocumentNumber} đã được trả một phần, hãy hoàn tiền trước khi hủy.");
        IsVoided = true;
    }
}

public sealed record DocumentInfo(Guid? Id, string Number);
