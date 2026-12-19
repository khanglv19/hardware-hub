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
        Nav.SelectedItem = Nav.MenuItems.OfType<NavigationViewItem>().First(i => (string)i.Tag == "Pos"); // Đăng nhập xong vào bán hàng ngay, ca tự mở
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
