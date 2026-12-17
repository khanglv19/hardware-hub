namespace HardwareHub.Domain.Common;

/// <summary>Số lượng, lưu tối đa 3 chữ số thập phân (12,525 kg).</summary>
public readonly record struct Quantity : IComparable<Quantity>
{
    public const int Scale = 3;

    public decimal Value { get; }

    public Quantity(decimal value) => Value = Math.Round(value, Scale, MidpointRounding.AwayFromZero);

    public static readonly Quantity Zero = new(0);

    public bool IsZero => Value == 0;
    public bool IsNegative => Value < 0;
    public bool IsPositive => Value > 0;

    public static Quantity operator +(Quantity a, Quantity b) => new(a.Value + b.Value);
    public static Quantity operator -(Quantity a, Quantity b) => new(a.Value - b.Value);
    public static Quantity operator -(Quantity a) => new(-a.Value);
    public static Quantity operator *(Quantity a, decimal factor) => new(a.Value * factor);
    public static bool operator >(Quantity a, Quantity b) => a.Value > b.Value;
    public static bool operator <(Quantity a, Quantity b) => a.Value < b.Value;
    public static bool operator >=(Quantity a, Quantity b) => a.Value >= b.Value;
    public static bool operator <=(Quantity a, Quantity b) => a.Value <= b.Value;

    public static implicit operator Quantity(decimal value) => new(value);

    public int CompareTo(Quantity other) => Value.CompareTo(other.Value);

    public override string ToString() => Value.ToString("0.###");
}
