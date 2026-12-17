using System.Globalization;

namespace HardwareHub.App.Helpers;

/// <summary>Hàm định dạng dùng trực tiếp trong x:Bind.</summary>
public static class Format
{
    private static readonly CultureInfo Vi = CultureInfo.GetCultureInfo("vi-VN");

    public static string Money(long amount) => amount.ToString("N0", Vi) + "đ";
    public static string MoneyOrDash(long? amount) => amount is { } a ? Money(a) : "—";
    public static string Quantity(decimal value) => value.ToString("#,0.###", Vi);
    public static string Tier(HardwareHub.Domain.Pricing.PriceTier tier) => HardwareHub.App.ViewModels.TierOption.NameOf(tier);
    public static string Days(int? days) => days is { } d ? $"{d} ngày" : "—";
    public static string Date(System.DateTime? value) => value?.ToString("dd/MM/yyyy", Vi) ?? "";
    public static string DateTime(System.DateTime value) => value.ToString("dd/MM/yyyy HH:mm", Vi);

    public static bool TryParseMoney(string? text, out long amount)
    {
        var digits = new string((text ?? "").Where(char.IsDigit).ToArray());
        return long.TryParse(digits, out amount);
    }
}
