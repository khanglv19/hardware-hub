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
        ["Shift"] = typeof(ShiftPage),
        ["Customers"] = typeof(CustomersPage),
        ["Suppliers"] = typeof(SuppliersPage),
        ["Purchasing"] = typeof(PurchasingPage),
        ["Debts"] = typeof(DebtsPage),
        ["Invoices"] = typeof(InvoicesPage),
        ["Reports"] = typeof(ReportsPage),
        ["Data"] = typeof(DataExchangePage),
        ["Settings"] = typeof(SettingsPage),
    };

    private readonly INavigationService _navigation = App.Services.GetRequiredService<INavigationService>();

    public ShellPage()
    {
        InitializeComponent();
        _navigation.Attach(ContentFrame);
        UserText.Text = App.Services.GetRequiredService<UserSession>().DisplayName;
        Nav.SelectedItem = Nav.MenuItems.OfType<NavigationViewItem>().First(i => (string)i.Tag == "Shift"); // Mở ca trước khi bán
    }

    private void OnSelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        if (args.SelectedItem is not NavigationViewItem { Tag: string tag } item) return;
        if (Pages.TryGetValue(tag, out var page)) _navigation.Navigate(page);
        else _navigation.Navigate(typeof(PlaceholderPage), item.Content);
    }

    public IReadOnlyList<string> MenuTags => Nav.MenuItems.OfType<NavigationViewItem>().Select(i => (string)i.Tag).ToList();

    public void Select(string tag) => Nav.SelectedItem = Nav.MenuItems.OfType<NavigationViewItem>().First(i => (string)i.Tag == tag);
}
