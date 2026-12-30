using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace HardwareHub.App.Controls;

/// <summary>Bàn phím số trên màn hình (Bán hàng, Tra cứu, Chi vặt). Màn hình tự quyết định số vừa bấm vào ô nào.</summary>
public sealed partial class NumberPad : UserControl
{
    public const string Enter = "enter";

    /// <summary>Phím vừa bấm: chữ số, "00", "back", "clear" hoặc <see cref="Enter"/>.</summary>
    public event Action<string>? KeyPressed;

    /// <summary>Chữ trên phím Enter.</summary>
    public string EnterText { get; set; } = "OK";

    public NumberPad() => InitializeComponent();

    /// <summary>Nội dung ô nhập sau khi bấm một phím.</summary>
    public static string Type(string text, string key) => key switch
    {
        "back" => text.Length > 0 ? text[..^1] : "",
        "clear" => "",
        _ => text + key,
    };

    private void OnKey(object sender, RoutedEventArgs e) => KeyPressed?.Invoke((string)((FrameworkElement)sender).Tag);
}
