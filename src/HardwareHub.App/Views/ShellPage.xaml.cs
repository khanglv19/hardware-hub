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
        ["Products"] = typeof(ProductsPage),
        ["Promotions"] = typeof(PromotionsPage),
        ["Lookup"] = typeof(PriceLookupPage),
        ["CloseOut"] = typeof(CloseOutPage),
        ["Customers"] = typeof(CustomersPage),
        ["Suppliers"] = typeof(SuppliersPage),
        ["Purchasing"] = typeof(PurchasingPage),
        ["Debts"] = typeof(DebtsPage),
        ["Invoices"] = typeof(InvoicesPage),
        ["Returns"] = typeof(ReturnsPage),
        ["StockCount"] = typeof(StockCountPage),
        ["Reports"] = typeof(ReportsPage),
        ["Data"] = typeof(DataExchangePage),
        ["Settings"] = typeof(SettingsPage),
    };

    private readonly INavigationService _navigation = App.Services.GetRequiredService<INavigationService>();

    private object? _pendingParameter;

    /// <summary>Shell đang hiển thị, để màn hình khác chuyển sang màn hình khác kèm tham số (ví dụ hóa đơn → trả hàng).</summary>
    public static ShellPage? Current { get; private set; }

    /// <summary>Tính năng cần có để thấy mục menu; mục không có ở đây (Tra cứu giá, Cài đặt) ai cũng dùng được.</summary>
    private static readonly Dictionary<string, Permission> MenuPermissions = new()
    {
        ["Pos"] = Permission.SellAtCounter,
        ["Invoices"] = Permission.ViewInvoices,
        ["Returns"] = Permission.ProcessReturns,
        ["Products"] = Permission.ManageProducts,
        ["Promotions"] = Permission.ChangePrices,
        ["Purchasing"] = Permission.ReceiveGoods,
        ["StockCount"] = Permission.AdjustStock,
        ["Customers"] = Permission.ManageCustomers,
        ["Suppliers"] = Permission.ManageSuppliers,
        ["Debts"] = Permission.CollectDebt,
        ["CloseOut"] = Permission.ManageShift,
        ["Reports"] = Permission.ViewReports,
        ["Data"] = Permission.ImportData,
    };

    private readonly UserSession _session = App.Services.GetRequiredService<UserSession>();

    public ShellPage()
    {
        InitializeComponent();
        Current = this;
        _navigation.Attach(ContentFrame);
        UserText.Text = "Đăng xuất (" + _session.DisplayName + ")";
        // Thanh menu thu gọn (chỉ biểu tượng) để màn hình rộng hơn; chữ bên cạnh biểu tượng chỉ hiện khi mở menu.
        SetFooterText(Nav.IsPaneOpen);
        Nav.PaneOpening += (_, _) => SetFooterText(true);
        Nav.PaneClosing += (_, _) => SetFooterText(false);
        ContentFrame.Navigated += OnContentNavigated;

        // Chỉ hiện các màn hình người này được admin cho dùng
        foreach (var item in Nav.MenuItems.OfType<NavigationViewItem>())
            if (MenuPermissions.TryGetValue((string)item.Tag, out var p) && !_session.Can(p)) item.Visibility = Microsoft.UI.Xaml.Visibility.Collapsed;
        // Đăng nhập xong vào bán hàng ngay (ca tự mở); không được bán thì vào màn hình đầu tiên được dùng
        Nav.SelectedItem = Nav.MenuItems.OfType<NavigationViewItem>().First(i => i.Visibility == Microsoft.UI.Xaml.Visibility.Visible);
        Keyboard.CloseRequested += (_, _) => KeyboardPanel.Visibility = Microsoft.UI.Xaml.Visibility.Collapsed;
        Keyboard.ModeChanged += (_, _) => SizeKeyboard();
    }

    private void SetFooterText(bool open)
    {
        var v = open ? Microsoft.UI.Xaml.Visibility.Visible : Microsoft.UI.Xaml.Visibility.Collapsed;
        UserText.Visibility = v;
        KeyboardText.Visibility = v;
    }

    private async void OnSignOut(object sender, Microsoft.UI.Xaml.RoutedEventArgs e)
    {
        var dialogs = App.Services.GetRequiredService<IDialogService>();
        // Rời ô đang gõ để giá trị vừa nhập được ghi vào màn hình trước khi kiểm tra việc dở
        if (sender is Microsoft.UI.Xaml.Controls.Control button) button.Focus(Microsoft.UI.Xaml.FocusState.Programmatic);
        await Task.Yield();
        // Còn việc dở ở màn hình nào (giỏ hàng, thanh toán, đơn treo, phiếu nhập/trả chưa lưu...) thì không cho đăng xuất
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

    /// <summary>Các việc dở: màn hình đang mở và các màn hình giữ trạng thái giữa các lần chuyển (bán hàng, nhập hàng, trả hàng).</summary>
    private IEnumerable<string> UnfinishedWork()
    {
        var current = ContentFrame.Content?.GetType().GetProperty("ViewModel")?.GetValue(ContentFrame.Content) as ViewModels.ViewModelBase;
        if (ContentFrame.Content is ProductsPage { Bulk: { } bulk } && bulk.UnfinishedWork is { } bulkWork) yield return bulkWork;
        var kept = new ViewModels.ViewModelBase?[]
        {
            current,
            App.Services.GetRequiredService<ViewModels.PosViewModel>(),
            App.Services.GetRequiredService<ViewModels.PurchasingViewModel>(),
            App.Services.GetRequiredService<ViewModels.ReturnsViewModel>(),
            App.Services.GetRequiredService<ViewModels.StockCountViewModel>(),
            App.Services.GetRequiredService<ViewModels.DataExchangeViewModel>(),
        };
        foreach (var vm in kept)
            if (vm?.UnfinishedWork is { } work) yield return work;
    }

    // Bán hàng, kết toán, tra cứu giá đã có bàn phím số riêng: ẩn nút bàn phím ảo.
    private static readonly HashSet<Type> PagesWithOwnKeypad = [typeof(PosPage), typeof(CloseOutPage), typeof(PriceLookupPage)];

    private void OnContentNavigated(object sender, Microsoft.UI.Xaml.Navigation.NavigationEventArgs e)
    {
        // Mốc để biết người dùng đã sửa gì trên form của màn hình vừa mở
        (e.Content?.GetType().GetProperty("ViewModel")?.GetValue(e.Content) as ViewModels.ViewModelBase)?.EnsureBaseline();
        var own = PagesWithOwnKeypad.Contains(e.SourcePageType);
        KeyboardButton.Visibility = own ? Microsoft.UI.Xaml.Visibility.Collapsed : Microsoft.UI.Xaml.Visibility.Visible;
        if (own) KeyboardPanel.Visibility = Microsoft.UI.Xaml.Visibility.Collapsed;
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

    private void SizeKeyboard() => KeyboardPanel.Width = Keyboard.IsNumeric ? 340 : 820;

    private void OnKeyboardDrag(object sender, Microsoft.UI.Xaml.Input.ManipulationDeltaRoutedEventArgs e)
    {
        KeyboardMove.X += e.Delta.Translation.X;
        KeyboardMove.Y += e.Delta.Translation.Y;
    }

    private void OnSelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        if (args.SelectedItem is not NavigationViewItem { Tag: string tag } item) return;
        var parameter = _pendingParameter;
        _pendingParameter = null;
        if (Pages.TryGetValue(tag, out var page)) _navigation.Navigate(page, parameter);
        else _navigation.Navigate(typeof(PlaceholderPage), item.Content);
    }

    public IReadOnlyList<string> MenuTags => Nav.MenuItems.OfType<NavigationViewItem>().Select(i => (string)i.Tag).ToList();

    public void Select(string tag, object? parameter = null)
    {
        _pendingParameter = parameter;
        var item = Nav.MenuItems.OfType<NavigationViewItem>().First(i => (string)i.Tag == tag);
        if (ReferenceEquals(Nav.SelectedItem, item) && Pages.TryGetValue(tag, out var page))
        {
            _pendingParameter = null;
            _navigation.Navigate(page, parameter);
        }
        else Nav.SelectedItem = item;
    }
}
