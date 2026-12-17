using HardwareHub.Domain.Common;

namespace HardwareHub.Domain.Tests.Common;

public class MoneyAndTextTests
{
    [Fact]
    public void Money_rounds_to_whole_dong()
    {
        Money.FromDecimal(1234.5m).Amount.ShouldBe(1235);
        new Money(1_234_567).RoundDownTo(1000).Amount.ShouldBe(1_234_000);
    }

    [Fact]
    public void Quantity_keeps_three_decimals()
    {
        new Quantity(12.34567m).Value.ShouldBe(12.346m);
        (new Quantity(10) * 7.21m).Value.ShouldBe(72.1m);
    }

    [Theory]
    [InlineData("Ống Bình Minh  phi 21", "ong binh minh phi 21")]
    [InlineData("Đinh 5 phân", "dinh 5 phan")]
    [InlineData("TC10-HP Thép cây", "tc10-hp thep cay")]
    public void Search_key_strips_vietnamese_accents(string input, string expected) =>
        TextNormalizer.ToSearchKey(input).ShouldBe(expected);
}
