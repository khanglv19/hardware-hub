using HardwareHub.Domain.Common;
using HardwareHub.Domain.Pricing;

namespace HardwareHub.Domain.Tests.Pricing;

public class PricingTests
{
    [Fact]
    public void Customer_price_wins_over_tier_and_retail()
    {
        var result = PriceResolver.Resolve(new Money(90), new Money(95), new Money(100));
        result.ShouldBe(new ResolvedPrice(new Money(90), PriceSource.Customer));
    }

    [Fact]
    public void Falls_back_to_tier_then_retail()
    {
        PriceResolver.Resolve(null, new Money(95), new Money(100))!.Value.Source.ShouldBe(PriceSource.Tier);
        PriceResolver.Resolve(null, null, new Money(100))!.Value.Source.ShouldBe(PriceSource.Retail);
        PriceResolver.Resolve(null, null, null).ShouldBeNull();
    }

    [Fact]
    public void Current_price_ignores_future_effective_dates()
    {
        var product = Guid.NewGuid();
        var unit = Guid.NewGuid();
        var user = Guid.NewGuid();
        var history = new[]
        {
            PriceEntry.ForTier(product, unit, PriceTier.Retail, new Money(15_000), new DateTime(2026, 12, 1), user),
            PriceEntry.ForTier(product, unit, PriceTier.Retail, new Money(15_500), new DateTime(2026, 12, 10), user),
            PriceEntry.ForTier(product, unit, PriceTier.Retail, new Money(16_000), new DateTime(2026, 12, 21), user),
        };

        PriceResolver.Current(history, new DateTime(2026, 12, 17))!.Price.ShouldBe(new Money(15_500));
    }

    [Fact]
    public void Bulk_increase_per_kg_scales_with_unit_factor()
    {
        // Tăng 200đ/kg: giá theo kg 15.000 → 15.200; giá theo cây (7,21 kg) 108.000 → 109.442 → làm tròn 100 = 109.400
        var adjustment = PriceAdjustment.ByAmount(new Money(200));
        adjustment.Apply(new Money(15_000), 1).ShouldBe(new Money(15_200));
        adjustment.Apply(new Money(108_000), 7.21m).ShouldBe(new Money(109_400));
    }

    [Fact]
    public void Bulk_percent_change_rounds_to_hundreds()
    {
        PriceAdjustment.ByPercent(-5).Apply(new Money(12_345), 1).ShouldBe(new Money(11_700));
    }

    [Fact]
    public void Promotion_takes_lowest_price_and_keeps_lower_customer_price()
    {
        var day = new DateOnly(2026, 12, 20);
        var percent = Promotion.Create("Giảm 10%", day, day.AddDays(5), PromotionKind.Percent, 10, [Guid.NewGuid()]);
        var perKg = Promotion.Create("Giảm 500đ/kg", day, day, PromotionKind.AmountPerBaseUnit, 500, [Guid.NewGuid()]);

        var retail = new ResolvedPrice(new Money(100_000), PriceSource.Retail);
        var (price, promo) = PriceResolver.ApplyPromotions(retail, [percent, perKg], 25); // bao 25kg: 100.000 − 12.500
        price.ShouldBe(new ResolvedPrice(new Money(87_500), PriceSource.Promotion));
        promo.ShouldBe(perKg);

        var customer = new ResolvedPrice(new Money(80_000), PriceSource.Customer);
        PriceResolver.ApplyPromotions(customer, [percent], 25).Price.ShouldBe(new ResolvedPrice(new Money(72_000), PriceSource.Promotion));
        // Giá không bao giờ âm
        var huge = Promotion.Create("Giảm sâu", day, day, PromotionKind.AmountPerBaseUnit, 100_000, [Guid.NewGuid()]);
        PriceResolver.ApplyPromotions(customer, [huge], 1).Price.Price.ShouldBe(Money.Zero);
        perKg.IsRunningOn(day.AddDays(1)).ShouldBeFalse();
        percent.IsRunningOn(day.AddDays(5)).ShouldBeTrue();
    }

    [Fact]
    public void Promotion_requires_products_and_valid_dates()
    {
        var day = new DateOnly(2026, 12, 20);
        Should.Throw<DomainException>(() => Promotion.Create("KM", day, day.AddDays(-1), PromotionKind.Percent, 10, [Guid.NewGuid()]));
        Should.Throw<DomainException>(() => Promotion.Create("KM", day, day, PromotionKind.Percent, 100, [Guid.NewGuid()]));
        Should.Throw<DomainException>(() => Promotion.Create("KM", day, day, PromotionKind.Percent, 10, []));
    }
}
