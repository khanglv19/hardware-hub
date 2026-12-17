using HardwareHub.Domain.Common;
using HardwareHub.Domain.Pricing;

namespace HardwareHub.Domain.Sales;

public enum QuotationStatus
{
    Open = 1,
    Converted = 2,
    Cancelled = 3,
}

/// <summary>
/// Báo giá gửi nhà thầu. Không trừ kho, không giữ hàng. Còn hiệu lực thì khi chuyển thành đơn giữ giá đã báo;
/// hết hạn ("Hết hạn" là trạng thái suy ra từ ngày) thì chuyển đơn theo giá hiện hành.
/// </summary>
public sealed class Quotation : AggregateRoot
{
    private readonly List<QuotationLine> _lines = [];

    public string Number { get; private set; } = null!;
    public Guid CustomerId { get; private set; }
    public Guid? CustomerProjectId { get; private set; }
    /// <summary>Tên người nhận báo giá khi là khách lẻ/chưa có hồ sơ.</summary>
    public string? ContactName { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public Guid CreatedBy { get; private set; }
    public DateOnly ValidUntil { get; private set; }
    public QuotationStatus Status { get; private set; }
    public Money OrderDiscount { get; private set; }
    public Money ShippingFee { get; private set; }
    public string? Note { get; private set; }
    public Guid? ConvertedInvoiceId { get; private set; }
    public string? ConvertedInvoiceNumber { get; private set; }
    public DateTime? ConvertedAt { get; private set; }

    public IReadOnlyList<QuotationLine> Lines => _lines;
    public Money Subtotal => _lines.Aggregate(Money.Zero, (s, l) => s + l.Amount);
    public Money Total => Subtotal - OrderDiscount + ShippingFee;

    public bool IsExpired(DateOnly today) => Status == QuotationStatus.Open && today > ValidUntil;

    private Quotation() { }

    public static Quotation Create(string number, Guid customerId, Guid? projectId, string? contactName, IReadOnlyList<QuotedItem> items,
        Money orderDiscount, Money shippingFee, DateOnly validUntil, Guid createdBy, DateTime at, string? note)
    {
        var q = new Quotation
        {
            Number = Guard.NotBlank(number, "Số báo giá"),
            CustomerId = customerId,
            CreatedBy = createdBy,
            CreatedAt = at,
            Status = QuotationStatus.Open,
        };
        q.Set(projectId, contactName, items, orderDiscount, shippingFee, validUntil, note, DateOnly.FromDateTime(at));
        return q;
    }

    /// <summary>Sửa báo giá đang mở (khách xin thêm/bớt hàng, gia hạn).</summary>
    public void Revise(Guid? projectId, string? contactName, IReadOnlyList<QuotedItem> items, Money orderDiscount, Money shippingFee,
        DateOnly validUntil, string? note, DateOnly today)
    {
        if (Status != QuotationStatus.Open) throw new DomainException("Báo giá đã chuyển đơn hoặc đã hủy, không sửa được.");
        Set(projectId, contactName, items, orderDiscount, shippingFee, validUntil, note, today);
    }

    private void Set(Guid? projectId, string? contactName, IReadOnlyList<QuotedItem> items, Money orderDiscount, Money shippingFee,
        DateOnly validUntil, string? note, DateOnly today)
    {
        if (items.Count == 0) throw new DomainException("Báo giá chưa có hàng.");
        if (validUntil < today) throw new DomainException("Hạn hiệu lực phải từ hôm nay trở đi.");
        _lines.Clear();
        foreach (var i in items) _lines.Add(QuotationLine.Create(i));
        CustomerProjectId = projectId;
        ContactName = string.IsNullOrWhiteSpace(contactName) ? null : contactName.Trim();
        OrderDiscount = Guard.NotNegative(orderDiscount, "Giảm giá");
        if (OrderDiscount > Subtotal) throw new DomainException("Giảm giá vượt quá tổng tiền hàng.");
        ShippingFee = Guard.NotNegative(shippingFee, "Phí vận chuyển");
        ValidUntil = validUntil;
        Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
    }

    public void MarkConverted(Guid invoiceId, string invoiceNumber, DateTime at)
    {
        if (Status != QuotationStatus.Open) throw new DomainException($"Báo giá {Number} đã chuyển đơn hoặc đã hủy.");
        Status = QuotationStatus.Converted;
        ConvertedInvoiceId = invoiceId;
        ConvertedInvoiceNumber = invoiceNumber;
        ConvertedAt = at;
    }

    public void Cancel()
    {
        if (Status != QuotationStatus.Open) throw new DomainException("Báo giá đã chuyển đơn hoặc đã hủy.");
        Status = QuotationStatus.Cancelled;
    }
}

public sealed class QuotationLine : Entity
{
    public Guid ProductId { get; private set; }
    public Guid ProductUnitId { get; private set; }
    public string ProductName { get; private set; } = null!;
    public string UnitName { get; private set; } = null!;
    public decimal ConversionFactor { get; private set; }
    public Quantity Quantity { get; private set; }
    public Money UnitPrice { get; private set; }
    public PriceSource PriceSource { get; private set; }
    public Money Discount { get; private set; }

    public Money GrossAmount => Money.FromDecimal(Quantity.Value * UnitPrice.Amount);
    public Money Amount => GrossAmount - Discount;

    private QuotationLine() { }

    internal static QuotationLine Create(QuotedItem i)
    {
        var line = new QuotationLine
        {
            ProductId = i.Item.ProductId,
            ProductUnitId = i.Item.ProductUnitId,
            ProductName = i.Item.ProductName,
            UnitName = i.Item.UnitName,
            ConversionFactor = i.Item.ConversionFactor > 0 ? i.Item.ConversionFactor : throw new DomainException("Hệ số quy đổi không hợp lệ."),
            Quantity = Guard.Positive(i.Item.Quantity, "Số lượng"),
            UnitPrice = Guard.NotNegative(i.Item.UnitPrice, "Đơn giá"),
            PriceSource = i.Item.PriceSource,
            Discount = Guard.NotNegative(i.Discount, "Giảm giá dòng"),
        };
        if (line.Discount > line.GrossAmount) throw new DomainException($"{line.ProductName}: giảm giá vượt quá thành tiền.");
        return line;
    }
}

public sealed record QuotedItem(SaleLineItem Item, Money Discount);
