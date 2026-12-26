using HardwareHub.Domain.Common;

namespace HardwareHub.Domain.Pricing;

/// <summary>
/// Quy tắc làm tròn khi bán: giá bán và tổng hóa đơn không để số lẻ. Hệ thống tự áp dụng, thu ngân không bật tắt được.
/// </summary>
/// <param name="Threshold">Đơn giá từ mức này trở lên làm tròn theo <paramref name="UnitAbove"/>, thấp hơn thì theo <paramref name="UnitBelow"/>.</param>
/// <param name="TotalUnit">Bội số làm tròn tổng hóa đơn; hóa đơn nhỏ hơn mức này giữ nguyên để không thành 0đ.</param>
public sealed record PriceRounding(long Threshold = 100_000, long UnitAbove = 1_000, long UnitBelow = 100, long TotalUnit = 1_000)
{
    public static readonly PriceRounding Default = new();

    /// <summary>Đơn giá sau khuyến mãi, làm tròn đến mức gần nhất; giá quá nhỏ thì giữ nguyên thay vì thành 0đ.</summary>
    public Money UnitPrice(Money price)
    {
        var rounded = price.RoundTo(price.Amount >= Threshold ? UnitAbove : UnitBelow);
        return rounded.IsZero ? price : rounded;
    }

    /// <summary>Tổng hóa đơn: lẻ từ nửa mức trở lên thì lên, dưới nửa mức thì xuống.</summary>
    public Money Total(Money total) => total.Amount < TotalUnit ? total : total.RoundTo(TotalUnit);
}
