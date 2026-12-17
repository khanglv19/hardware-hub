using HardwareHub.Domain.Common;

namespace HardwareHub.Domain.Pricing;

/// <summary>
/// Một mức giá có hiệu lực từ một thời điểm. Không sửa, không xóa: đổi giá = thêm bản ghi mới,
/// nên bảng này đồng thời là lịch sử giá ("nhà máy tăng 200đ/kg").
/// CustomerId có giá trị = giá riêng của khách; ngược lại là giá của nhóm Tier.
/// </summary>
public sealed class PriceEntry : AggregateRoot
{
    public Guid ProductId { get; private set; }
    public Guid ProductUnitId { get; private set; }
    public PriceTier Tier { get; private set; }
    public Guid? CustomerId { get; private set; }
    public Money Price { get; private set; }
    public DateTime EffectiveFrom { get; private set; }
    public string? Reason { get; private set; }
    public Guid ChangedBy { get; private set; }

    private PriceEntry() { }

    public static PriceEntry ForTier(Guid productId, Guid unitId, PriceTier tier, Money price,
        DateTime effectiveFrom, Guid changedBy, string? reason = null) =>
        Create(productId, unitId, tier, null, price, effectiveFrom, changedBy, reason);

    public static PriceEntry ForCustomer(Guid productId, Guid unitId, Guid customerId, Money price,
        DateTime effectiveFrom, Guid changedBy, string? reason = null) =>
        Create(productId, unitId, PriceTier.Retail, customerId, price, effectiveFrom, changedBy, reason);

    private static PriceEntry Create(Guid productId, Guid unitId, PriceTier tier, Guid? customerId, Money price,
        DateTime effectiveFrom, Guid changedBy, string? reason) => new()
    {
        ProductId = productId,
        ProductUnitId = unitId,
        Tier = tier,
        CustomerId = customerId,
        Price = Guard.NotNegative(price, "Giá bán"),
        EffectiveFrom = effectiveFrom,
        ChangedBy = changedBy,
        Reason = reason?.Trim(),
    };
}
