using HardwareHub.Domain.Common;
using HardwareHub.Domain.Pricing;

namespace HardwareHub.Domain.Sales;

/// <summary>
/// Dòng hóa đơn. Lưu bản chụp tên hàng, đơn vị, hệ số và giá tại lúc bán
/// để sửa danh mục sau này không làm sai hóa đơn cũ.
/// </summary>
public sealed class SalesInvoiceLine : Entity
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
    public string? Note { get; private set; }

    public Quantity BaseQuantity => Quantity * ConversionFactor;
    public Money GrossAmount => Money.FromDecimal(Quantity.Value * UnitPrice.Amount);
    public Money Amount => GrossAmount - Discount;

    private SalesInvoiceLine() { }

    internal static SalesInvoiceLine Create(SaleLineItem item) => new()
    {
        ProductId = item.ProductId,
        ProductUnitId = item.ProductUnitId,
        ProductName = item.ProductName,
        UnitName = item.UnitName,
        ConversionFactor = item.ConversionFactor > 0 ? item.ConversionFactor : throw new DomainException("Hệ số quy đổi không hợp lệ."),
        Quantity = Guard.Positive(item.Quantity, "Số lượng"),
        UnitPrice = Guard.NotNegative(item.UnitPrice, "Đơn giá"),
        PriceSource = item.PriceSource,
        Discount = Money.Zero,
        Note = item.Note,
    };

    internal void ChangeQuantity(Quantity quantity)
    {
        Quantity = Guard.Positive(quantity, "Số lượng");
        EnsureDiscountValid();
    }

    internal void ChangePrice(Money unitPrice)
    {
        UnitPrice = Guard.NotNegative(unitPrice, "Đơn giá");
        PriceSource = PriceSource.Manual;
        EnsureDiscountValid();
    }

    internal void ApplyDiscount(Money discount)
    {
        Discount = Guard.NotNegative(discount, "Giảm giá");
        EnsureDiscountValid();
    }

    private void EnsureDiscountValid()
    {
        if (Discount > GrossAmount) throw new DomainException("Giảm giá dòng vượt quá thành tiền.");
    }
}

/// <summary>Dữ liệu đầu vào để thêm một dòng hàng (đã tra cứu tên, đơn vị, giá từ các module khác).</summary>
public sealed record SaleLineItem(
    Guid ProductId,
    Guid ProductUnitId,
    string ProductName,
    string UnitName,
    decimal ConversionFactor,
    Quantity Quantity,
    Money UnitPrice,
    PriceSource PriceSource,
    string? Note = null);
