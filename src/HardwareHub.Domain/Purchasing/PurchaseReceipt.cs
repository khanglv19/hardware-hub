using HardwareHub.Domain.Common;

namespace HardwareHub.Domain.Purchasing;

public enum PurchaseReceiptStatus
{
    Draft = 1,
    Completed = 2,
    Cancelled = 3,
}

/// <summary>
/// Phiếu nhập hàng từ nhà cung cấp. Khi hoàn tất: cộng kho theo đơn vị gốc,
/// cập nhật giá vốn bình quân (đã cộng phí vận chuyển phân bổ theo giá trị), ghi nợ phải trả NCC.
/// </summary>
public sealed class PurchaseReceipt : AggregateRoot
{
    private readonly List<PurchaseReceiptLine> _lines = [];

    public string? Number { get; private set; }
    public Guid SupplierId { get; private set; }
    public DateTime ReceivedAt { get; private set; }
    /// <summary>Số phiếu giao hàng của NCC để đối chiếu.</summary>
    public string? SupplierReference { get; private set; }
    public Money FreightCost { get; private set; }
    public Money PaidAmount { get; private set; }
    public PaymentMethod? PaymentMethod { get; private set; }
    public PurchaseReceiptStatus Status { get; private set; }
    public Guid CreatedBy { get; private set; }
    public string? Note { get; private set; }
    public string? CancelReason { get; private set; }

    public IReadOnlyList<PurchaseReceiptLine> Lines => _lines;

    public Money GoodsAmount => _lines.Aggregate(Money.Zero, (s, l) => s + l.Amount);
    public Money Total => GoodsAmount + FreightCost;
    public Money PayableAmount => Total - PaidAmount;

    private PurchaseReceipt() { }

    public static PurchaseReceipt Start(Guid supplierId, Guid createdBy, DateTime receivedAt, string? supplierReference = null) => new()
    {
        SupplierId = supplierId,
        CreatedBy = createdBy,
        ReceivedAt = receivedAt,
        SupplierReference = supplierReference?.Trim(),
        FreightCost = Money.Zero,
        PaidAmount = Money.Zero,
        Status = PurchaseReceiptStatus.Draft,
    };

    public PurchaseReceiptLine AddLine(Guid productId, Guid unitId, string productName, string unitName,
        decimal conversionFactor, Quantity quantity, Money unitCost, Quantity? actualBaseQuantity = null)
    {
        EnsureDraft();
        var line = PurchaseReceiptLine.Create(productId, unitId, productName, unitName, conversionFactor, quantity, unitCost, actualBaseQuantity);
        _lines.Add(line);
        return line;
    }

    public void RemoveLine(Guid lineId)
    {
        EnsureDraft();
        _lines.Remove(_lines.SingleOrDefault(l => l.Id == lineId) ?? throw new DomainException("Không tìm thấy dòng hàng."));
    }

    public void SetFreightCost(Money freight)
    {
        EnsureDraft();
        FreightCost = Guard.NotNegative(freight, "Phí vận chuyển");
    }

    /// <param name="drawerShiftId">Ca có két trả tiền; null = tiền không lấy từ két.</param>
    public void Complete(string number, Money paidAmount, PaymentMethod? method, Guid? drawerShiftId = null)
    {
        EnsureDraft();
        if (_lines.Count == 0) throw new DomainException("Phiếu nhập chưa có hàng.");
        Guard.NotNegative(paidAmount, "Số tiền trả");
        if (paidAmount > Total) throw new DomainException("Số tiền trả lớn hơn tổng phiếu nhập.");
        if (paidAmount.IsPositive && method is null) throw new DomainException("Chọn hình thức trả tiền.");

        Number = Guard.NotBlank(number, "Số phiếu nhập");
        PaidAmount = paidAmount;
        PaymentMethod = paidAmount.IsPositive ? method : null;
        Status = PurchaseReceiptStatus.Completed;

        Raise(new GoodsReceived(Id, Number, SupplierId, ReceivedAt, Total, PayableAmount, PaidAmount, PaymentMethod,
            drawerShiftId, AllocateLandedCosts()));
    }

    /// <summary>Phân bổ phí vận chuyển theo giá trị dòng, ra giá vốn trên mỗi đơn vị gốc.</summary>
    public IReadOnlyList<ReceivedItem> AllocateLandedCosts()
    {
        var goods = GoodsAmount;
        var allocated = Money.Zero;
        var result = new List<ReceivedItem>(_lines.Count);

        for (var i = 0; i < _lines.Count; i++)
        {
            var line = _lines[i];
            var freightShare = i == _lines.Count - 1
                ? FreightCost - allocated // dòng cuối nhận phần dư để tổng khớp tuyệt đối
                : goods.IsZero ? Money.Zero : Money.FromDecimal(FreightCost.Amount * (decimal)line.Amount.Amount / goods.Amount);
            allocated += freightShare;

            var landed = line.Amount + freightShare;
            var unitCost = line.BaseQuantity.IsZero ? 0 : landed.Amount / line.BaseQuantity.Value;
            result.Add(new ReceivedItem(line.ProductId, line.BaseQuantity, unitCost));
        }
        return result;
    }

    public void Cancel(string reason)
    {
        if (Status != PurchaseReceiptStatus.Draft)
            throw new DomainException("Phiếu nhập đã hoàn tất: dùng phiếu trả hàng NCC thay vì hủy.");
        Status = PurchaseReceiptStatus.Cancelled;
        CancelReason = Guard.NotBlank(reason, "Lý do hủy");
    }

    private void EnsureDraft()
    {
        if (Status != PurchaseReceiptStatus.Draft) throw new DomainException("Phiếu nhập đã chốt, không sửa được.");
    }
}

public sealed class PurchaseReceiptLine : Entity
{
    public Guid ProductId { get; private set; }
    public Guid ProductUnitId { get; private set; }
    public string ProductName { get; private set; } = null!;
    public string UnitName { get; private set; } = null!;
    public decimal ConversionFactor { get; private set; }
    public Quantity Quantity { get; private set; }
    public Money UnitCost { get; private set; }
    /// <summary>Số kg cân thực tế (thép); null = tính theo barem.</summary>
    public Quantity? ActualBaseQuantity { get; private set; }

    public Quantity TheoreticalBaseQuantity => Quantity * ConversionFactor;
    public Quantity BaseQuantity => ActualBaseQuantity ?? TheoreticalBaseQuantity;
    /// <summary>Chênh lệch cân thực so với barem, để theo dõi hao hụt.</summary>
    public Quantity WeightVariance => BaseQuantity - TheoreticalBaseQuantity;
    public Money Amount => Money.FromDecimal(Quantity.Value * UnitCost.Amount);

    private PurchaseReceiptLine() { }

    internal static PurchaseReceiptLine Create(Guid productId, Guid unitId, string productName, string unitName,
        decimal factor, Quantity quantity, Money unitCost, Quantity? actualBaseQuantity)
    {
        if (factor <= 0) throw new DomainException("Hệ số quy đổi không hợp lệ.");
        if (actualBaseQuantity is { IsPositive: false }) throw new DomainException("Số cân thực tế phải lớn hơn 0.");
        return new PurchaseReceiptLine
        {
            ProductId = productId,
            ProductUnitId = unitId,
            ProductName = productName,
            UnitName = unitName,
            ConversionFactor = factor,
            Quantity = Guard.Positive(quantity, "Số lượng"),
            UnitCost = Guard.NotNegative(unitCost, "Đơn giá nhập"),
            ActualBaseQuantity = actualBaseQuantity,
        };
    }
}

/// <param name="UnitCost">Giá vốn trên một đơn vị gốc, có thể lẻ (14.523,7đ/kg).</param>
public sealed record ReceivedItem(Guid ProductId, Quantity BaseQuantity, decimal UnitCost);

public sealed record GoodsReceived(
    Guid ReceiptId,
    string ReceiptNumber,
    Guid SupplierId,
    DateTime OccurredAt,
    Money Total,
    Money PayableAmount,
    Money PaidAmount,
    PaymentMethod? PaymentMethod,
    Guid? DrawerShiftId,
    IReadOnlyList<ReceivedItem> Items) : IDomainEvent;
