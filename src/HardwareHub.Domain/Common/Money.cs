using System.Globalization;

namespace HardwareHub.Domain.Common;

/// <summary>Số tiền VND, luôn là số nguyên đồng (không có số lẻ).</summary>
public readonly record struct Money(long Amount) : IComparable<Money>
{
    public static readonly Money Zero = new(0);

    public static Money FromDecimal(decimal value) =>
        new((long)Math.Round(value, 0, MidpointRounding.AwayFromZero));

    public bool IsZero => Amount == 0;
    public bool IsNegative => Amount < 0;
    public bool IsPositive => Amount > 0;

    public static Money operator +(Money a, Money b) => new(a.Amount + b.Amount);
    public static Money operator -(Money a, Money b) => new(a.Amount - b.Amount);
    public static Money operator -(Money a) => new(-a.Amount);
    public static Money operator *(Money a, decimal factor) => FromDecimal(a.Amount * factor);
    public static bool operator >(Money a, Money b) => a.Amount > b.Amount;
    public static bool operator <(Money a, Money b) => a.Amount < b.Amount;
    public static bool operator >=(Money a, Money b) => a.Amount >= b.Amount;
    public static bool operator <=(Money a, Money b) => a.Amount <= b.Amount;

    public static Money Min(Money a, Money b) => a <= b ? a : b;
    public static Money Max(Money a, Money b) => a >= b ? a : b;

    /// <summary>Phần trăm của số tiền, làm tròn đến đồng.</summary>
    public Money Percent(decimal percent) => FromDecimal(Amount * percent / 100m);

    /// <summary>Làm tròn đến bội số gần nhất, đúng một nửa thì lên (129.500 → 130.000; 129.499 → 129.000).</summary>
    public Money RoundTo(long unit)
    {
        if (unit <= 0) throw new ArgumentOutOfRangeException(nameof(unit));
        return new(FromDecimal((decimal)Amount / unit).Amount * unit);
    }

    public int CompareTo(Money other) => Amount.CompareTo(other.Amount);

    public override string ToString() =>
        Amount.ToString("N0", CultureInfo.GetCultureInfo("vi-VN")) + "đ";
}
