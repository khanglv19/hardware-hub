using System.Runtime.InteropServices;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace HardwareHub.App.Controls;

/// <summary>
/// Bàn phím ảo cho màn hình cảm ứng: chế độ số, chữ và số, hoặc ký tự (mật khẩu hay có ! # $). Phím bấm được gửi như bàn phím thật
/// vào ô đang nhập (nút không lấy focus), nên bộ gõ tiếng Việt (Telex) trên máy vẫn bỏ dấu được.
/// </summary>
public sealed partial class VirtualKeyboard : UserControl
{
    private const byte VkBack = 0x08, VkTab = 0x09, VkReturn = 0x0D, VkShift = 0x10, VkControl = 0x11, VkSpace = 0x20;
    private const uint KeyEventUp = 0x0002;

    [DllImport("user32.dll")]
    private static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, UIntPtr dwExtraInfo);

    /// <summary>Phím và Shift để gõ ra một ký tự theo kiểu bàn phím đang dùng của Windows; -1 = không gõ được.</summary>
    [DllImport("user32.dll", EntryPoint = "VkKeyScanW", CharSet = CharSet.Unicode)]
    private static extern short VkKeyScan(char ch);

    private enum Page { Letters, Numbers, Symbols }

    private readonly StackPanel _root = new() { Spacing = 6 };
    private bool _shift;
    private Page _page;

    public event EventHandler? CloseRequested;
    /// <summary>Đổi giữa bàn phím số, chữ và ký tự.</summary>
    public event EventHandler? ModeChanged;

    public VirtualKeyboard()
    {
        Content = _root;
        Build();
    }

    /// <summary>Bàn phím số chỉ cần hẹp; hai kiểu còn lại rộng.</summary>
    public double PanelWidth => _page == Page.Numbers ? 340 : 820;

    private void Open(Page page)
    {
        _page = page;
        Build();
        ModeChanged?.Invoke(this, EventArgs.Empty);
    }

    private void Build()
    {
        _root.Children.Clear();
        if (_page == Page.Numbers)
        {
            Row(("7", 1), ("8", 1), ("9", 1), ("⌫", 1));
            Row(("4", 1), ("5", 1), ("6", 1), ("Xóa", 1));
            Row(("1", 1), ("2", 1), ("3", 1), ("Tab", 1));
            Row(("0", 1), ("00", 1), (",", 1), ("Enter", 1));
            Row(("ABC", 2), ("Ẩn", 2));
        }
        else if (_page == Page.Symbols)
        {
            Row(("1", 1), ("2", 1), ("3", 1), ("4", 1), ("5", 1), ("6", 1), ("7", 1), ("8", 1), ("9", 1), ("0", 1), ("⌫", 1.5));
            Row(("!", 1), ("@", 1), ("#", 1), ("$", 1), ("%", 1), ("^", 1), ("&", 1), ("*", 1), ("(", 1), (")", 1));
            Row(("-", 1), ("_", 1), ("=", 1), ("+", 1), ("[", 1), ("]", 1), ("{", 1), ("}", 1), ("\\", 1), ("|", 1));
            Row((";", 1), (":", 1), ("'", 1), ("\"", 1), (",", 1), (".", 1), ("<", 1), (">", 1), ("/", 1), ("?", 1), ("~", 1));
            Row(("ABC", 2), ("Cách", 5), ("Enter", 2), ("Ẩn", 2));
        }
        else
        {
            Row(("1", 1), ("2", 1), ("3", 1), ("4", 1), ("5", 1), ("6", 1), ("7", 1), ("8", 1), ("9", 1), ("0", 1), ("⌫", 1.5));
            Row(("Tab", 1.5), ("q", 1), ("w", 1), ("e", 1), ("r", 1), ("t", 1), ("y", 1), ("u", 1), ("i", 1), ("o", 1), ("p", 1));
            Row(("a", 1), ("s", 1), ("d", 1), ("f", 1), ("g", 1), ("h", 1), ("j", 1), ("k", 1), ("l", 1), ("Enter", 2));
            Row(("⇧", 1.5), ("z", 1), ("x", 1), ("c", 1), ("v", 1), ("b", 1), ("n", 1), ("m", 1), (",", 1), (".", 1), ("-", 1), ("/", 1));
            Row(("123", 1.5), ("!#$", 1.5), ("Cách", 5), ("@", 1), ("Ẩn", 2));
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
            case "ABC": Open(Page.Letters); return;
            case "123": Open(Page.Numbers); return;
            case "!#$": Open(Page.Symbols); return;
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
        var scan = VkKeyScan(ch);
        if (scan == -1) return;
        var shift = (scan & 0x100) != 0;
        if (shift) keybd_event(VkShift, 0, 0, 0);
        Tap((byte)scan);
        if (shift) keybd_event(VkShift, 0, KeyEventUp, 0);
    }

    private static void Tap(byte vk)
    {
        keybd_event(vk, 0, 0, 0);
        keybd_event(vk, 0, KeyEventUp, 0);
    }
}
