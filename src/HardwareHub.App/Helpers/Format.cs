using System.Globalization;

namespace HardwareHub.App.Helpers;

/// <summary>Hàm định dạng dùng trực tiếp trong x:Bind.</summary>
public static class Format
{
    private static readonly CultureInfo Vi = CultureInfo.GetCultureInfo("vi-VN");

    public static string Money(long amount) => amount.ToString("N0", Vi) + "đ";
    /// <summary>Số tiền trong ô đang gõ: có tách hàng nghìn, không có chữ đ.</summary>
    public static string Number(long amount) => amount.ToString("N0", Vi);
    public static string Quantity(decimal value) => value.ToString("#,0.###", Vi);
    public static bool Not(bool value) => !value;
    public static Microsoft.UI.Xaml.Visibility Visible(bool value) => value ? Microsoft.UI.Xaml.Visibility.Visible : Microsoft.UI.Xaml.Visibility.Collapsed;
    public static Microsoft.UI.Xaml.Visibility Collapsed(bool value) => Visible(!value);
    public static Microsoft.UI.Xaml.Visibility VisibleIfText(string? text) => Visible(!string.IsNullOrEmpty(text));
    public static Microsoft.UI.Xaml.Visibility CollapsedIfText(string? text) => Visible(string.IsNullOrEmpty(text));
    /// <summary>Gạch ngang số tiền của khoản đã hủy.</summary>
    public static Windows.UI.Text.TextDecorations StrikeIfText(string? text) =>
        string.IsNullOrEmpty(text) ? Windows.UI.Text.TextDecorations.None : Windows.UI.Text.TextDecorations.Strikethrough;
    /// <summary>Số cột mà phần bên trái chiếm: sổ ra thì chiếm cả hai.</summary>
    public static int Columns(bool wide) => wide ? 2 : 1;
    /// <summary>Chỉ hiện khi có tiền: 0đ quá hạn không phải là cảnh báo.</summary>
    public static Microsoft.UI.Xaml.Visibility VisibleIfAny(long amount) => Visible(amount > 0);
    public static Microsoft.UI.Xaml.Visibility VisibleIfNone(long amount) => Visible(amount <= 0);
    public static string RefundMethod(HardwareHub.Domain.Sales.RefundMethod method) => method switch
    {
        HardwareHub.Domain.Sales.RefundMethod.Cash => "Hoàn tiền mặt",
        HardwareHub.Domain.Sales.RefundMethod.BankTransfer => "Hoàn chuyển khoản",
        _ => "Trừ công nợ",
    };
    public static string Days(int? days) => days is { } d ? $"{d} ngày" : "—";
    public static string Date(System.DateTime? value) => value?.ToString("dd/MM/yyyy", Vi) ?? "";
    public static string Time(System.DateTime value) => value.ToString("HH:mm", Vi);
    public static string DateTime(System.DateTime value) => value.ToString("dd/MM/yyyy HH:mm", Vi);

    public static bool TryParseMoney(string? text, out long amount)
    {
        var digits = new string((text ?? "").Where(char.IsDigit).ToArray());
        return long.TryParse(digits, out amount);
    }
}
