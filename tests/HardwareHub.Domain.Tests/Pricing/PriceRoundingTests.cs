using HardwareHub.Domain.Common;
using HardwareHub.Domain.Pricing;

namespace HardwareHub.Domain.Tests.Pricing;

public class PriceRoundingTests
{
    [Theory]
    [InlineData(97_350, 97_000)] // từ 10.000đ: đến 1.000đ gần nhất
    [InlineData(97_500, 98_000)]
    [InlineData(10_000, 10_000)]
    [InlineData(9_960, 10_000)]  // dưới 10.000đ: đến 100đ gần nhất
    [InlineData(1_275, 1_300)]
    [InlineData(1_249, 1_200)]
    [InlineData(40, 40)]         // không bao giờ thành 0đ
    [InlineData(0, 0)]
    public void Unit_price_has_no_odd_amounts(long price, long expected) =>
        PriceRounding.Default.UnitPrice(new Money(price)).ShouldBe(new Money(expected));
}
