using HardwareHub.Domain.Partners;
using HardwareHub.Domain.Sales;

namespace HardwareHub.Application.Sales;

/// <summary>Các mức giá đang hiệu lực của một đơn vị hàng cho một khách.</summary>
public sealed record EffectivePrices(long? CustomerPrice, long? TierPrice, long? RetailPrice)
{
    /// <summary>Hệ số quy đổi của đơn vị về đơn vị gốc (để tính khuyến mãi theo đ/đơn vị gốc).</summary>
    public decimal Factor { get; init; } = 1;
    /// <summary>Các chương trình khuyến mãi đang chạy cho mặt hàng này.</summary>
    public IReadOnlyList<Domain.Pricing.Promotion> Promotions { get; init; } = [];

    /// <summary>Giá bán sau khi chọn giá riêng → giá nhóm → giá lẻ rồi áp khuyến mãi; kèm giá trước khuyến mãi.</summary>
    public (Domain.Pricing.ResolvedPrice Price, long Regular, Domain.Pricing.Promotion? Promotion)? Resolve()
    {
        static Domain.Common.Money? Of(long? v) => v is { } a ? new Domain.Common.Money(a) : null;
        if (Domain.Pricing.PriceResolver.Resolve(Of(CustomerPrice), Of(TierPrice), Of(RetailPrice)) is not { } baseline) return null;
        var (final, promo) = Domain.Pricing.PriceResolver.ApplyPromotions(baseline, Promotions, Factor);
        return (final, baseline.Price.Amount, promo);
    }
}

public interface IPricingReadService
{
    Task<IReadOnlyDictionary<Guid, EffectivePrices>> GetEffectivePricesAsync(
        Customer customer, IReadOnlyCollection<Guid> productUnitIds, DateTime at, CancellationToken ct);
}

public interface ICreditReadService
{
    Task<CreditCheck> GetCreditCheckAsync(Customer customer, DateOnly today, Guid? approvedBy, CancellationToken ct);
    Task<DateTime?> GetOldestOpenDebtDateAsync(Guid customerId, CancellationToken ct);
}
