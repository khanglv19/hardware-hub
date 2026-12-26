using HardwareHub.Domain.Common;
using HardwareHub.Domain.Pricing;

namespace HardwareHub.Domain.Tests.Pricing;

public class PriceRoundingTests
{
    [Theory]
    [InlineData(127_350, 127_000)] // từ 100.000đ: đến 1.000đ gần nhất
    [InlineData(127_500, 128_000)]
    [InlineData(100_000, 100_000)]
    [InlineData(99_960, 100_000)]  // dưới 100.000đ: đến 100đ gần nhất
    [InlineData(15_430, 15_400)]   // giá theo kg của các nhóm khách không bị dồn về một mức
    [InlineData(1_275, 1_300)]
    [InlineData(1_249, 1_200)]
    [InlineData(40, 40)]         // không bao giờ thành 0đ
    [InlineData(0, 0)]
    public void Unit_price_has_no_odd_amounts(long price, long expected) =>
        PriceRounding.Default.UnitPrice(new Money(price)).ShouldBe(new Money(expected));
}
