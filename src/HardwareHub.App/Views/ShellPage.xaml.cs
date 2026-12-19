using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml.Controls;
using HardwareHub.App.Services;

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
        ["Quotations"] = typeof(QuotationsPage),
        ["Deliveries"] = typeof(DeliveriesPage),
        ["StockCount"] = typeof(StockCountPage),
        ["Reports"] = typeof(ReportsPage),
        ["Data"] = typeof(DataExchangePage),
        ["Settings"] = typeof(SettingsPage),
    };

    private readonly INavigationService _navigation = App.Services.GetRequiredService<INavigationService>();

    private object? _pendingParameter;

    /// <summary>Shell đang hiển thị, để màn hình khác chuyển sang màn hình khác kèm tham số (ví dụ hóa đơn → trả hàng).</summary>
    public static ShellPage? Current { get; private set; }

    public ShellPage()
    {
        InitializeComponent();
        Current = this;
        _navigation.Attach(ContentFrame);
        UserText.Text = App.Services.GetRequiredService<UserSession>().DisplayName;
        // Thanh menu thu gọn (chỉ biểu tượng) để màn hình rộng hơn; tên người dùng chỉ hiện khi mở menu.
        UserText.Visibility = Microsoft.UI.Xaml.Visibility.Collapsed;
        Nav.PaneOpening += (_, _) => UserText.Visibility = Microsoft.UI.Xaml.Visibility.Visible;
        Nav.PaneClosing += (_, _) => UserText.Visibility = Microsoft.UI.Xaml.Visibility.Collapsed;
        ContentFrame.Navigated += OnContentNavigated;
        Nav.SelectedItem = Nav.MenuItems.OfType<NavigationViewItem>().First(i => (string)i.Tag == "Pos"); // Đăng nhập xong vào bán hàng ngay, ca tự mở
        Keyboard.CloseRequested += (_, _) => KeyboardPanel.Visibility = Microsoft.UI.Xaml.Visibility.Collapsed;
    }

    // Bán hàng, kết toán, tra cứu giá đã có bàn phím số riêng: ẩn nút bàn phím ảo.
    private static readonly HashSet<Type> PagesWithOwnKeypad = [typeof(PosPage), typeof(CloseOutPage), typeof(PriceLookupPage)];

    private void OnContentNavigated(object sender, Microsoft.UI.Xaml.Navigation.NavigationEventArgs e)
    {
        var own = PagesWithOwnKeypad.Contains(e.SourcePageType);
        KeyboardButtons.Visibility = own ? Microsoft.UI.Xaml.Visibility.Collapsed : Microsoft.UI.Xaml.Visibility.Visible;
        if (own) KeyboardPanel.Visibility = Microsoft.UI.Xaml.Visibility.Collapsed;
    }

    private void OnShowNumericKeyboard(object sender, Microsoft.UI.Xaml.RoutedEventArgs e) => ToggleKeyboard(numeric: true);
    private void OnShowTextKeyboard(object sender, Microsoft.UI.Xaml.RoutedEventArgs e) => ToggleKeyboard(numeric: false);

    private void ToggleKeyboard(bool numeric)
    {
        var open = KeyboardPanel.Visibility == Microsoft.UI.Xaml.Visibility.Visible;
        if (open && Keyboard.IsNumeric == numeric) { KeyboardPanel.Visibility = Microsoft.UI.Xaml.Visibility.Collapsed; return; }
        Keyboard.IsNumeric = numeric;
        KeyboardPanel.Width = numeric ? 340 : 820;
        KeyboardPanel.Visibility = Microsoft.UI.Xaml.Visibility.Visible;
    }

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
