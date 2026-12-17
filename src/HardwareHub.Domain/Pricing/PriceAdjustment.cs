using HardwareHub.Domain.Common;

namespace HardwareHub.Domain.Pricing;

/// <summary>
/// Đổi giá hàng loạt (thao tác dì làm nhiều nhất mỗi tuần với thép):
/// tăng/giảm một số tiền trên mỗi đơn vị gốc, hoặc theo phần trăm, rồi làm tròn.
/// </summary>
public sealed record PriceAdjustment
{
    public Money? AmountPerBaseUnit { get; }
    public decimal? Percent { get; }
    public long RoundTo { get; }

    private PriceAdjustment(Money? amount, decimal? percent, long roundTo)
    {
        if (roundTo <= 0) throw new DomainException("Bội số làm tròn phải lớn hơn 0.");
        AmountPerBaseUnit = amount;
        Percent = percent;
        RoundTo = roundTo;
    }

    public static PriceAdjustment ByAmount(Money amountPerBaseUnit, long roundTo = 100) => new(amountPerBaseUnit, null, roundTo);
    public static PriceAdjustment ByPercent(decimal percent, long roundTo = 100) => new(null, percent, roundTo);

    /// <param name="current">Giá hiện tại của đơn vị.</param>
    /// <param name="unitFactor">Hệ số đơn vị so với đơn vị gốc (giá cây thép tăng = 200đ/kg × 7,21 kg).</param>
    public Money Apply(Money current, decimal unitFactor)
    {
        var raw = AmountPerBaseUnit is { } a
            ? current.Amount + a.Amount * unitFactor
            : current.Amount * (1 + Percent!.Value / 100m);

        var rounded = Math.Round(raw / RoundTo, 0, MidpointRounding.AwayFromZero) * RoundTo;
        if (rounded < 0) throw new DomainException("Giá sau khi điều chỉnh bị âm.");
        return Money.FromDecimal(rounded);
    }
}
