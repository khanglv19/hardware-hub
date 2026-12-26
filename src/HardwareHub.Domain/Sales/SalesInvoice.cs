using HardwareHub.Domain.Common;
using HardwareHub.Domain.Pricing;

namespace HardwareHub.Domain.Sales;

/// <summary>
/// Hóa đơn bán hàng. Vòng đời: Nháp ⇄ Giữ tạm → Hoàn tất → (Hủy).
/// Khi hoàn tất phát sinh <see cref="SaleCompleted"/>: module Kho trừ tồn, module Công nợ ghi nợ phần chưa trả,
/// module Quỹ ghi tiền mặt vào ca. Không xóa hóa đơn; sai thì hủy bằng lý do.
/// </summary>
public sealed class SalesInvoice : AggregateRoot
{
    private readonly List<SalesInvoiceLine> _lines = [];
    private readonly List<SalesPayment> _payments = [];

    public string? Number { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public DateTime? CompletedAt { get; private set; }
    public Guid CustomerId { get; private set; }
    public Guid? CustomerProjectId { get; private set; }
    public string? ReceiverName { get; private set; }
    public Guid CashierId { get; private set; }
    public Guid? ShiftId { get; private set; }
    public SalesInvoiceStatus Status { get; private set; }
    public Money OrderDiscount { get; private set; }
    /// <summary>Phần làm tròn tổng: số dương là làm tròn xuống (khách trả ít hơn), số âm là làm tròn lên.</summary>
    public Money RoundingDiscount { get; private set; }
    public DateTime? CancelledAt { get; private set; }
    public Guid? CancelledBy { get; private set; }
    public string? CancelReason { get; private set; }
    /// <summary>Tiền hoàn khi hủy lấy từ đâu; null nếu hóa đơn chưa thu đồng nào.</summary>
    public RefundSource? RefundedFrom { get; private set; }
    /// <summary>Số lần đã in. Từ lần thứ hai, bản in có chữ "Bản in lại".</summary>
    public int PrintCount { get; private set; }

    public IReadOnlyList<SalesInvoiceLine> Lines => _lines;
    public IReadOnlyList<SalesPayment> Payments => _payments;

    public Money Subtotal => _lines.Aggregate(Money.Zero, (sum, l) => sum + l.Amount);
    public Money Total => Subtotal - OrderDiscount - RoundingDiscount;
    public Money PaidAmount => _payments.Aggregate(Money.Zero, (sum, p) => sum + p.Amount);
    public Money DebtAmount => Money.Max(Money.Zero, Total - PaidAmount);

    private SalesInvoice() { }

    public static SalesInvoice Start(Guid customerId, Guid cashierId, DateTime now) => new()
    {
        CustomerId = customerId,
        CashierId = cashierId,
        CreatedAt = now,
        Status = SalesInvoiceStatus.Draft,
        OrderDiscount = Money.Zero,
        RoundingDiscount = Money.Zero,
    };

    public void ChangeCustomer(Guid customerId, Guid? projectId = null, string? receiverName = null)
    {
        EnsureEditable();
        CustomerId = customerId;
        CustomerProjectId = projectId;
        ReceiverName = receiverName?.Trim();
    }

    public SalesInvoiceLine AddLine(SaleLineItem item)
    {
        EnsureEditable();
        var line = SalesInvoiceLine.Create(item);
        _lines.Add(line);
        ResetRounding();
        return line;
    }

    public void ChangeLineQuantity(Guid lineId, Quantity quantity) { EnsureEditable(); GetLine(lineId).ChangeQuantity(quantity); ResetRounding(); }
    public void ChangeLinePrice(Guid lineId, Money price) { EnsureEditable(); GetLine(lineId).ChangePrice(price); ResetRounding(); }
    public void ApplyLineDiscount(Guid lineId, Money discount) { EnsureEditable(); GetLine(lineId).ApplyDiscount(discount); ResetRounding(); }

    public void RemoveLine(Guid lineId)
    {
        EnsureEditable();
        _lines.Remove(GetLine(lineId));
        ResetRounding();
    }

    public void ApplyOrderDiscount(Money discount)
    {
        EnsureEditable();
        Guard.NotNegative(discount, "Giảm giá đơn");
        if (discount > Subtotal) throw new DomainException("Giảm giá vượt quá tổng tiền hàng.");
        OrderDiscount = discount;
        ResetRounding();
    }

    /// <summary>Làm tròn tổng hóa đơn theo quy tắc của cửa hàng, lưu riêng phần chênh lệch.</summary>
    public void RoundTotal(PriceRounding rounding)
    {
        EnsureEditable();
        var beforeRounding = Subtotal - OrderDiscount;
        RoundingDiscount = beforeRounding - rounding.Total(beforeRounding);
    }

    /// <summary>Ghi nhận một lần in, trả về đây là lần in thứ mấy.</summary>
    public int RecordPrint()
    {
        if (Status is not (SalesInvoiceStatus.Completed or SalesInvoiceStatus.Cancelled))
            throw new DomainException("Chỉ in được hóa đơn đã chốt.");
        return ++PrintCount;
    }

    public void Hold()
    {
        if (Status != SalesInvoiceStatus.Draft) throw new DomainException("Chỉ giữ tạm được đơn đang lập.");
        Status = SalesInvoiceStatus.OnHold;
    }

    public void Resume()
    {
        if (Status != SalesInvoiceStatus.OnHold) throw new DomainException("Đơn này không ở trạng thái giữ tạm.");
        Status = SalesInvoiceStatus.Draft;
    }

    /// <summary>Chốt đơn: nhận tiền, phần thiếu ghi nợ (nếu khách được phép), phát sinh sự kiện trừ kho.</summary>
    public void Complete(string number, IEnumerable<PaymentInput> payments, CreditCheck credit, Guid? shiftId, DateTime now)
    {
        EnsureEditable();
        if (_lines.Count == 0) throw new DomainException("Đơn chưa có hàng.");

        _payments.Clear();
        foreach (var p in payments.Where(p => p.Amount.IsPositive))
            _payments.Add(SalesPayment.Create(p.Method, p.Amount));

        if (PaidAmount > Total)
            throw new DomainException("Số tiền ghi nhận lớn hơn tổng đơn. Tiền thối không ghi vào thanh toán.");

        credit.EnsureAllowed(DebtAmount);

        Number = Guard.NotBlank(number, "Số hóa đơn");
        ShiftId = shiftId;
        CompletedAt = now;
        Status = SalesInvoiceStatus.Completed;

        Raise(new SaleCompleted(
            Id, Number, CustomerId, CustomerProjectId, ShiftId, now, Total, DebtAmount,
            _payments.Select(p => new PaymentInput(p.Method, p.Amount)).ToList(),
            _lines.Select(l => new SoldItem(l.ProductId, l.BaseQuantity)).ToList()));
    }

    /// <summary>Hủy hóa đơn đã chốt: hoàn kho, hoàn công nợ, ghi lý do. Cần quyền chủ cửa hàng sau khi chốt ca.</summary>
    /// <param name="refundFrom">Bỏ trống = lấy từ két của ca (hủy tại quầy).</param>
    /// <param name="refundShiftId">Ca có két bị rút tiền; bỏ trống = ca của hóa đơn hoặc ca của người hủy.</param>
    public void Cancel(Guid cancelledBy, string reason, DateTime now, RefundSource? refundFrom = null, Guid? refundShiftId = null)
    {
        if (Status == SalesInvoiceStatus.Cancelled) throw new DomainException("Hóa đơn đã hủy trước đó.");
        var wasCompleted = Status == SalesInvoiceStatus.Completed;

        Status = SalesInvoiceStatus.Cancelled;
        CancelReason = Guard.NotBlank(reason, "Lý do hủy");
        CancelledBy = cancelledBy;
        CancelledAt = now;
        if (wasCompleted && _payments.Count > 0) RefundedFrom = refundFrom ?? RefundSource.Drawer;

        if (wasCompleted)
            Raise(new SaleCancelled(Id, Number!, CustomerId, ShiftId, now, DebtAmount,
                _payments.Select(p => new PaymentInput(p.Method, p.Amount)).ToList(),
                _lines.Select(l => new SoldItem(l.ProductId, l.BaseQuantity)).ToList(), RefundedFrom, refundShiftId));
    }

    private SalesInvoiceLine GetLine(Guid lineId) =>
        _lines.SingleOrDefault(l => l.Id == lineId) ?? throw new DomainException("Không tìm thấy dòng hàng.");

    private void EnsureEditable()
    {
        if (Status is SalesInvoiceStatus.Completed or SalesInvoiceStatus.Cancelled)
            throw new DomainException("Hóa đơn đã chốt hoặc đã hủy, không sửa được. Hãy hủy và lập đơn mới.");
    }

    private void ResetRounding() => RoundingDiscount = Money.Zero;
}

public sealed record SoldItem(Guid ProductId, Quantity BaseQuantity);

public sealed record SaleCompleted(
    Guid InvoiceId,
    string InvoiceNumber,
    Guid CustomerId,
    Guid? CustomerProjectId,
    Guid? ShiftId,
    DateTime OccurredAt,
    Money Total,
    Money DebtAmount,
    IReadOnlyList<PaymentInput> Payments,
    IReadOnlyList<SoldItem> Items) : IDomainEvent;

/// <summary>Tiền hoàn cho khách lấy từ đâu. Chỉ tiền lấy từ két mới tính vào kết toán của thu ngân.</summary>
public enum RefundSource
{
    Drawer = 1, // Két của một ca đang mở
    Other = 2,  // Nguồn khác, không qua két
}

public sealed record SaleCancelled(
    Guid InvoiceId,
    string InvoiceNumber,
    Guid CustomerId,
    Guid? ShiftId,
    DateTime OccurredAt,
    Money DebtAmount,
    IReadOnlyList<PaymentInput> Payments,
    IReadOnlyList<SoldItem> Items,
    RefundSource? RefundFrom = null,
    Guid? RefundShiftId = null) : IDomainEvent;
