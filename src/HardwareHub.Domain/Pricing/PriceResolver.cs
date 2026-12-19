using HardwareHub.Domain.Common;

namespace HardwareHub.Domain.Pricing;

public enum PriceSource
{
    Customer = 1,
    Tier = 2,
    Retail = 3,
    Manual = 4,
    Promotion = 5,
}

public readonly record struct ResolvedPrice(Money Price, PriceSource Source);

/// <summary>
/// Chọn giá bán cho một dòng đơn theo thứ tự: giá riêng của khách → giá nhóm khách → giá lẻ.
/// Nhận các mức giá đang hiệu lực (đã lọc theo ngày), không tự truy vấn dữ liệu.
/// </summary>
public static class PriceResolver
{
    public static ResolvedPrice? Resolve(Money? customerPrice, Money? tierPrice, Money? retailPrice)
    {
        if (customerPrice is { } c) return new(c, PriceSource.Customer);
        if (tierPrice is { } t) return new(t, PriceSource.Tier);
        if (retailPrice is { } r) return new(r, PriceSource.Retail);
        return null;
    }

    /// <summary>
    /// Áp chương trình khuyến mãi đang chạy lên giá đã chọn: lấy giá thấp nhất trong các chương trình;
    /// giá riêng của khách đã thấp hơn thì giữ nguyên.
    /// </summary>
    public static (ResolvedPrice Price, Promotion? Promotion) ApplyPromotions(ResolvedPrice price, IEnumerable<Promotion> running, decimal factor)
    {
        var best = running.Select(p => (Promotion: p, Price: p.Apply(price.Price.Amount, factor)))
            .Where(x => x.Price < price.Price.Amount)
            .OrderBy(x => x.Price).FirstOrDefault();
        return best.Promotion is null ? (price, null) : (new ResolvedPrice(new Money(best.Price), PriceSource.Promotion), best.Promotion);
    }

    /// <summary>Lấy mức giá đang hiệu lực tại thời điểm <paramref name="at"/> trong danh sách lịch sử.</summary>
    public static PriceEntry? Current(IEnumerable<PriceEntry> history, DateTime at) =>
        history.Where(e => e.EffectiveFrom <= at)
               .OrderByDescending(e => e.EffectiveFrom)
               .FirstOrDefault();
}
