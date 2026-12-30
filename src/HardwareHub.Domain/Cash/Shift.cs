using HardwareHub.Domain.Common;

namespace HardwareHub.Domain.Cash;

public enum ShiftStatus
{
    Open = 1,
    Closed = 2,    // Thu ngân đã đếm tiền và chốt
}

public enum CashDirection
{
    In = 1,
    Out = -1,
}

public enum CashCategory
{
    Sale = 1,
    DebtCollection = 2,
    SupplierPayment = 4,
    Expense = 5,     // Chi vặt: xăng, ăn uống, bốc vác thuê; chiều thu là hủy khoản ghi nhầm
    SaleRefund = 6,
    SupplierRefund = 7, // NCC hoàn tiền khi trả hàng
    Other = 9,
}

/// <summary>
/// Ca bán hàng và quỹ tiền mặt của ca. Tiền mặt lý thuyết = đầu ca + thu tiền mặt − chi tiền mặt.
/// Sau khi chốt, không ghi thêm được giao dịch nào vào ca.
/// </summary>
public sealed class Shift : AggregateRoot
{
    private readonly List<CashTransaction> _transactions = [];

    public Guid CashierId { get; private set; }
    public DateTime OpenedAt { get; private set; }
    public Money OpeningCash { get; private set; }
    public ShiftStatus Status { get; private set; }
    public DateTime? ClosedAt { get; private set; }
    public Money? CountedCash { get; private set; }
    /// <summary>Không còn dùng: chênh lệch in trên phiếu, không bắt ghi lý do. Giữ cột để không mất dữ liệu cũ.</summary>
    public string? VarianceNote { get; private set; }

    /// <summary>Số tờ từng mệnh giá lúc kết toán, dạng "500000x5;200000x11" (để in lại phiếu kết toán).</summary>
    public string? CashCount { get; private set; }
    /// <summary>Không còn dùng: đã bỏ bước chủ xác nhận ca. Giữ cột để không mất dữ liệu cũ.</summary>
    public Guid? ConfirmedBy { get; private set; }

    public IReadOnlyList<CashTransaction> Transactions => _transactions;

    public Money ExpectedCash => OpeningCash + _transactions
        .Where(t => t.Method == PaymentMethod.Cash)
        .Aggregate(Money.Zero, (s, t) => s + t.SignedAmount);

    public Money? Variance => CountedCash is { } counted ? counted - ExpectedCash : null;

    private Shift() { }

    public static Shift Open(Guid cashierId, Money openingCash, DateTime now) => new()
    {
        CashierId = cashierId,
        OpenedAt = now,
        OpeningCash = Guard.NotNegative(openingCash, "Tiền đầu ca"),
        Status = ShiftStatus.Open,
    };

    public CashTransaction Record(CashDirection direction, CashCategory category, PaymentMethod method, Money amount,
        DateTime at, string? note = null, string? documentNumber = null)
    {
        if (Status != ShiftStatus.Open) throw new DomainException("Ca đã chốt, không ghi thêm thu chi được.");
        var tx = CashTransaction.Create(direction, category, method, amount, at, note, documentNumber);
        _transactions.Add(tx);
        return tx;
    }

    /// <summary>Chi vặt của ca, khoản đã hủy vẫn còn trong danh sách kèm lý do.</summary>
    public IReadOnlyList<ShiftExpense> Expenses => _transactions
        .Where(t => t is { Category: CashCategory.Expense, Direction: CashDirection.Out })
        .OrderBy(t => t.OccurredAt).ThenBy(t => t.DocumentNumber)
        .Select(t => new ShiftExpense(t.DocumentNumber ?? "", t.OccurredAt, t.Amount, t.Note ?? "", CancellationOf(t.DocumentNumber)?.Note))
        .ToList();

    public Money ExpenseTotal => Expenses.Where(e => e.CancelReason is null).Aggregate(Money.Zero, (s, e) => s + e.Amount);

    /// <summary>Chi vặt lấy tiền trong két: xăng, ăn uống, thuê bốc vác.</summary>
    public void RecordExpense(Money amount, string note, string number, DateTime at) =>
        Record(CashDirection.Out, CashCategory.Expense, PaymentMethod.Cash, amount, at, note, number);

    /// <summary>Ghi nhầm thì hủy kèm lý do: thêm một dòng thu lại đúng số tiền, dòng cũ giữ nguyên để quản trị thấy.</summary>
    public void CancelExpense(string number, string reason, DateTime at)
    {
        if (string.IsNullOrWhiteSpace(reason)) throw new DomainException("Hủy khoản chi cần ghi lý do.");
        var expense = Expenses.FirstOrDefault(e => e.Number == number) ?? throw new DomainException($"Không tìm thấy khoản chi {number} trong ca này.");
        if (expense.CancelReason is not null) throw new DomainException($"Khoản chi {number} đã hủy rồi.");
        Record(CashDirection.In, CashCategory.Expense, PaymentMethod.Cash, expense.Amount, at, reason, number);
    }

    private CashTransaction? CancellationOf(string? number) => number is null ? null
        : _transactions.FirstOrDefault(t => t is { Category: CashCategory.Expense, Direction: CashDirection.In } && t.DocumentNumber == number);

    /// <summary>Kết toán: chốt tiền mặt đếm được. Chênh lệch in trên phiếu kết toán để chủ xem, không bắt ghi lý do.</summary>
    public void Close(Money countedCash, DateTime now, string? cashCount = null)
    {
        if (Status != ShiftStatus.Open) throw new DomainException("Ca này đã chốt.");
        CountedCash = Guard.NotNegative(countedCash, "Tiền mặt đếm được");
        CashCount = cashCount;
        ClosedAt = now;
        Status = ShiftStatus.Closed;
        Raise(new ShiftClosed(Id, CashierId, ExpectedCash, countedCash, now));
    }
}

public sealed class CashTransaction : Entity
{
    public CashDirection Direction { get; private set; }
    public CashCategory Category { get; private set; }
    public PaymentMethod Method { get; private set; }
    public Money Amount { get; private set; }
    public DateTime OccurredAt { get; private set; }
    public string? Note { get; private set; }
    public string? DocumentNumber { get; private set; }

    public Money SignedAmount => Direction == CashDirection.In ? Amount : -Amount;

    private CashTransaction() { }

    internal static CashTransaction Create(CashDirection direction, CashCategory category, PaymentMethod method,
        Money amount, DateTime at, string? note, string? documentNumber)
    {
        if (!amount.IsPositive) throw new DomainException("Số tiền phải lớn hơn 0.");
        if (category == CashCategory.Expense && string.IsNullOrWhiteSpace(note))
            throw new DomainException("Khoản chi vặt cần ghi nội dung.");
        return new CashTransaction
        {
            Direction = direction, Category = category, Method = method, Amount = amount,
            OccurredAt = at, Note = note?.Trim(), DocumentNumber = documentNumber,
        };
    }
}

/// <param name="CancelReason">Khác null là khoản này đã hủy, tiền đã tính trả lại két.</param>
public sealed record ShiftExpense(string Number, DateTime SpentAt, Money Amount, string Note, string? CancelReason);

public sealed record ShiftClosed(Guid ShiftId, Guid CashierId, Money ExpectedCash, Money CountedCash, DateTime OccurredAt) : IDomainEvent;
