using System.Runtime.InteropServices;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace HardwareHub.App.Controls;

/// <summary>
/// Bàn phím ảo cho màn hình cảm ứng: chế độ số hoặc chữ và số. Phím bấm được gửi như bàn phím thật
/// vào ô đang nhập (nút không lấy focus), nên bộ gõ tiếng Việt (Telex) trên máy vẫn bỏ dấu được.
/// </summary>
public sealed partial class VirtualKeyboard : UserControl
{
    private const byte VkBack = 0x08, VkTab = 0x09, VkReturn = 0x0D, VkShift = 0x10, VkControl = 0x11, VkSpace = 0x20;
    private const uint KeyEventUp = 0x0002;

    [DllImport("user32.dll")]
    private static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, UIntPtr dwExtraInfo);

    private readonly StackPanel _root = new() { Spacing = 6 };
    private bool _shift;
    private bool _numeric;

    public event EventHandler? CloseRequested;
    /// <summary>Đổi giữa bàn phím số và bàn phím chữ.</summary>
    public event EventHandler? ModeChanged;

    public VirtualKeyboard()
    {
        Content = _root;
        Build();
    }

    public bool IsNumeric
    {
        get => _numeric;
        set { _numeric = value; Build(); ModeChanged?.Invoke(this, EventArgs.Empty); }
    }

    private void Build()
    {
        _root.Children.Clear();
        if (_numeric)
        {
            Row(("7", 1), ("8", 1), ("9", 1), ("⌫", 1));
            Row(("4", 1), ("5", 1), ("6", 1), ("Xóa", 1));
            Row(("1", 1), ("2", 1), ("3", 1), ("Tab", 1));
            Row(("0", 1), ("00", 1), (",", 1), ("Enter", 1));
            Row(("ABC", 2), ("Ẩn", 2));
        }
        else
        {
            Row(("1", 1), ("2", 1), ("3", 1), ("4", 1), ("5", 1), ("6", 1), ("7", 1), ("8", 1), ("9", 1), ("0", 1), ("⌫", 1.5));
            Row(("Tab", 1.5), ("q", 1), ("w", 1), ("e", 1), ("r", 1), ("t", 1), ("y", 1), ("u", 1), ("i", 1), ("o", 1), ("p", 1));
            Row(("a", 1), ("s", 1), ("d", 1), ("f", 1), ("g", 1), ("h", 1), ("j", 1), ("k", 1), ("l", 1), ("Enter", 2));
            Row(("⇧", 1.5), ("z", 1), ("x", 1), ("c", 1), ("v", 1), ("b", 1), ("n", 1), ("m", 1), (",", 1), (".", 1), ("-", 1), ("/", 1));
            Row(("123", 2), ("Cách", 6), ("@", 1), ("Ẩn", 2));
        }
    }

    private void Row(params (string Key, double Width)[] keys)
    {
        var grid = new Grid { ColumnSpacing = 6 };
        foreach (var (key, width) in keys)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(width, GridUnitType.Star) });
            var label = key.Length == 1 && char.IsLetter(key[0]) && _shift ? key.ToUpperInvariant() : key;
            var b = new Button
            {
                Content = label, Tag = key, MinHeight = 52, FontSize = 20,
                HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch,
                AllowFocusOnInteraction = false, IsTabStop = false,
            };
            if (key is "Enter") b.Style = (Style)Microsoft.UI.Xaml.Application.Current.Resources["AccentButtonStyle"];
            if (key is "⇧" && _shift) b.Background = (Brush)Microsoft.UI.Xaml.Application.Current.Resources["AccentFillColorSecondaryBrush"];
            b.Click += OnKey;
            Grid.SetColumn(b, grid.ColumnDefinitions.Count - 1);
            grid.Children.Add(b);
        }
        _root.Children.Add(grid);
    }

    private void OnKey(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string key }) return;
        switch (key)
        {
            case "Ẩn": CloseRequested?.Invoke(this, EventArgs.Empty); return;
            case "ABC": IsNumeric = false; return;
            case "123": IsNumeric = true; return;
            case "⇧": _shift = !_shift; Build(); return;
            case "⌫": Tap(VkBack); return;
            case "Tab": Tap(VkTab); return;
            case "Enter": Tap(VkReturn); return;
            case "Cách": Tap(VkSpace); return;
            case "Xóa": // chọn hết rồi xóa
                keybd_event(VkControl, 0, 0, 0); Tap((byte)'A'); keybd_event(VkControl, 0, KeyEventUp, 0); Tap(VkBack); return;
            case "00": Tap((byte)'0'); Tap((byte)'0'); return;
        }
        foreach (var ch in key) TypeChar(ch);
        if (_shift) { _shift = false; Build(); }
    }

    private void TypeChar(char ch)
    {
        if (char.IsLetter(ch))
        {
            if (_shift) keybd_event(VkShift, 0, 0, 0);
            Tap((byte)char.ToUpperInvariant(ch));
            if (_shift) keybd_event(VkShift, 0, KeyEventUp, 0);
            return;
        }
        if (char.IsDigit(ch)) { Tap((byte)ch); return; }
        // Dấu câu theo bàn phím Mỹ
        (byte vk, bool shift) = ch switch
        {
            ',' => ((byte)0xBC, false), '.' => ((byte)0xBE, false), '-' => ((byte)0xBD, false),
            '/' => ((byte)0xBF, false), '@' => ((byte)'2', true), _ => ((byte)0, false),
        };
        if (vk == 0) return;
        if (shift) keybd_event(VkShift, 0, 0, 0);
        Tap(vk);
        if (shift) keybd_event(VkShift, 0, KeyEventUp, 0);
    }

    private static void Tap(byte vk)
    {
        keybd_event(vk, 0, 0, 0);
        keybd_event(vk, 0, KeyEventUp, 0);
    }
}
