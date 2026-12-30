using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml.Controls;
using HardwareHub.App.Services;
using HardwareHub.Contracts;
using HardwareHub.Domain.Identity;

namespace HardwareHub.App.Views;

public sealed partial class ShellPage : Page
{
    private static readonly Dictionary<string, Type> Pages = new()
    {
        ["Pos"] = typeof(PosPage),
        ["Lookup"] = typeof(LookupPage),
        ["CloseOut"] = typeof(CloseOutPage),
        ["Debts"] = typeof(DebtsPage),
        ["Returns"] = typeof(ReturnsPage),
        ["Settings"] = typeof(SettingsPage),
    };

    private readonly INavigationService _navigation = App.Services.GetRequiredService<INavigationService>();

    private string? _currentTag;

    /// <summary>Shell đang hiển thị, để màn hình khác chuyển sang màn hình khác kèm tham số.</summary>
    public static ShellPage? Current { get; private set; }

    /// <summary>Tính năng cần có để thấy mục menu; mục không có ở đây (Tra cứu, Cài đặt) ai cũng dùng được.</summary>
    private static readonly Dictionary<string, Permission> MenuPermissions = new()
    {
        ["Pos"] = Permission.SellAtCounter,
        ["Returns"] = Permission.ProcessReturns,
        ["Debts"] = Permission.CollectDebt,
        ["CloseOut"] = Permission.ManageShift,
    };

    private readonly UserSession _session = App.Services.GetRequiredService<UserSession>();

    public ShellPage()
    {
        InitializeComponent();
        Current = this;
        _navigation.Attach(ContentFrame);
        ToolTipService.SetToolTip(SignOutButton, $"Đăng xuất tài khoản {_session.DisplayName}");
        ContentFrame.Navigated += OnContentNavigated;

        // Chỉ hiện các màn hình người này được admin cho dùng
        foreach (var item in MenuItems)
            if (MenuPermissions.TryGetValue((string)item.Tag, out var p) && !_session.Can(p)) item.Visibility = Microsoft.UI.Xaml.Visibility.Collapsed;
        // Đăng nhập xong vào bán hàng ngay (ca tự mở); không được bán thì vào màn hình đầu tiên được dùng
        Select((string)MenuItems.First(i => i.Visibility == Microsoft.UI.Xaml.Visibility.Visible).Tag);
        Keyboard.CloseRequested += (_, _) => KeyboardPanel.Visibility = Microsoft.UI.Xaml.Visibility.Collapsed;
        Keyboard.ModeChanged += (_, _) => SizeKeyboard();
    }

    private bool _signingOut;

    private async void OnSignOut(object sender, Microsoft.UI.Xaml.RoutedEventArgs e)
    {
        if (_signingOut) return; // bấm đúp: mỗi lúc chỉ mở được một hộp thoại
        _signingOut = true;
        try { await SignOutAsync(sender); }
        finally { _signingOut = false; }
    }

    private async Task SignOutAsync(object sender)
    {
        var dialogs = App.Services.GetRequiredService<IDialogService>();
        // Rời ô đang gõ để giá trị vừa nhập được ghi vào màn hình trước khi kiểm tra việc dở
        if (sender is Microsoft.UI.Xaml.Controls.Control button) button.Focus(Microsoft.UI.Xaml.FocusState.Programmatic);
        await Task.Yield();
        // Còn việc dở ở màn hình nào (giỏ hàng, thanh toán, đơn treo, phiếu trả chưa lưu...) thì không cho đăng xuất
        var unfinished = UnfinishedWork().Distinct().ToList();
        if (unfinished.Count > 0)
        {
            await dialogs.ShowAsync("Chưa đăng xuất được",
                "Hãy hoàn tất hoặc hủy các việc đang làm dở trước khi đăng xuất:\n• " + string.Join("\n• ", unfinished));
            return;
        }
        if (!await dialogs.ConfirmAsync("Đăng xuất", $"Đăng xuất tài khoản {_session.DisplayName}?", "Đăng xuất")) return;
        try { await App.Services.GetRequiredService<HardwareHubClient>().SignOutAsync(); }
        catch (Exception ex) { Serilog.Log.Warning(ex, "Chưa báo đăng xuất được cho máy chủ, phiên sẽ tự hết hạn"); }
        ReturnToLogin();
    }

    /// <summary>Về màn hình đăng nhập. Giỏ hàng và đơn treo vẫn ở máy chủ, đăng nhập lại là thấy.</summary>
    public void ReturnToLogin()
    {
        KeyboardPanel.Visibility = Microsoft.UI.Xaml.Visibility.Collapsed;
        ContentFrame.Navigate(typeof(PlaceholderPage), ""); // rời màn hình hiện tại (tắt camera nếu đang bật)
        _session.SignOut();
        App.Services.GetRequiredService<ViewModels.PosViewModel>().Reset();
        Current = null;
        ((MainWindow)((App)Microsoft.UI.Xaml.Application.Current).MainWindow!).ShowLogin();
    }

    /// <summary>Các việc dở: màn hình đang mở và các màn hình giữ trạng thái giữa các lần chuyển (bán hàng, trả hàng).</summary>
    private IEnumerable<string> UnfinishedWork()
    {
        var current = ContentFrame.Content?.GetType().GetProperty("ViewModel")?.GetValue(ContentFrame.Content) as ViewModels.ViewModelBase;
        var kept = new ViewModels.ViewModelBase?[]
        {
            current,
            App.Services.GetRequiredService<ViewModels.PosViewModel>(),
            App.Services.GetRequiredService<ViewModels.ReturnsViewModel>(),
        };
        foreach (var vm in kept)
            if (vm?.UnfinishedWork is { } work) yield return work;
    }

    // Bán hàng, kết toán chỉ cần gõ số và đã có bàn phím số riêng: ẩn nút bàn phím ảo. Tra cứu cần gõ chữ nên vẫn hiện.
    private static readonly HashSet<Type> PagesWithOwnKeypad = [typeof(PosPage), typeof(CloseOutPage)];

    private void OnContentNavigated(object sender, Microsoft.UI.Xaml.Navigation.NavigationEventArgs e)
    {
        // Mốc để biết người dùng đã sửa gì trên form của màn hình vừa mở
        (e.Content?.GetType().GetProperty("ViewModel")?.GetValue(e.Content) as ViewModels.ViewModelBase)?.EnsureBaseline();
        ShowKeyboardButton(!PagesWithOwnKeypad.Contains(e.SourcePageType));
    }

    /// <summary>Hiện hay ẩn nút bàn phím ảo trên menu; ẩn nút thì đóng luôn bàn phím đang mở.</summary>
    public void ShowKeyboardButton(bool show)
    {
        KeyboardButton.Visibility = show ? Microsoft.UI.Xaml.Visibility.Visible : Microsoft.UI.Xaml.Visibility.Collapsed;
        if (!show) KeyboardPanel.Visibility = Microsoft.UI.Xaml.Visibility.Collapsed;
    }

    private void OnCalculatorKey(Microsoft.UI.Xaml.Input.KeyboardAccelerator sender, Microsoft.UI.Xaml.Input.KeyboardAcceleratorInvokedEventArgs e)
    {
        e.Handled = true;
        OpenCalculator();
    }

    private void OnOpenCalculator(object sender, Microsoft.UI.Xaml.RoutedEventArgs e) => OpenCalculator();

    /// <summary>Mở Máy tính của Windows để tính nhanh (đang mở thì Windows đưa cửa sổ lên trước).</summary>
    private static void OpenCalculator()
    {
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("calc.exe") { UseShellExecute = true }); }
        catch (Exception ex) { Serilog.Log.Warning(ex, "Không mở được Máy tính"); }
    }

    private void OnShowKeyboard(object sender, Microsoft.UI.Xaml.RoutedEventArgs e)
    {
        if (KeyboardPanel.Visibility == Microsoft.UI.Xaml.Visibility.Visible) { KeyboardPanel.Visibility = Microsoft.UI.Xaml.Visibility.Collapsed; return; }
        SizeKeyboard();
        KeyboardPanel.Visibility = Microsoft.UI.Xaml.Visibility.Visible;
    }

    private void SizeKeyboard() => KeyboardPanel.Width = Keyboard.PanelWidth;

    private void OnKeyboardDrag(object sender, Microsoft.UI.Xaml.Input.ManipulationDeltaRoutedEventArgs e)
    {
        KeyboardMove.X += e.Delta.Translation.X;
        KeyboardMove.Y += e.Delta.Translation.Y;
    }

    private IEnumerable<ListViewItem> MenuItems => Rail.Items.OfType<ListViewItem>();

    public IReadOnlyList<string> MenuTags => MenuItems.Select(i => (string)i.Tag).ToList();

    /// <summary>Màn hình đang mở.</summary>
    public object? CurrentPage => ContentFrame.Content;

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        // Đổi bằng Select thì màn hình đã mở rồi
        if (Rail.SelectedItem is ListViewItem { Tag: string tag } && tag != _currentTag) Show(tag, null);
    }

    public void Select(string tag, object? parameter = null)
    {
        Show(tag, parameter);
        Rail.SelectedItem = MenuItems.First(i => (string)i.Tag == tag);
    }

    private void Show(string tag, object? parameter)
    {
        _currentTag = tag;
        _navigation.Navigate(Pages[tag], parameter);
    }
}
