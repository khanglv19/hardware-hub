using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml.Controls;
using HardwareHub.App.Services;

namespace HardwareHub.App.Views;

public sealed partial class ShellPage : Page
{
    private static readonly Dictionary<string, Type> Pages = new()
    {
        ["Products"] = typeof(ProductsPage),
        ["Shift"] = typeof(ShiftPage),
    };

    private readonly INavigationService _navigation = App.Services.GetRequiredService<INavigationService>();

    public ShellPage()
    {
        InitializeComponent();
        _navigation.Attach(ContentFrame);
        UserText.Text = App.Services.GetRequiredService<UserSession>().DisplayName;
        Nav.SelectedItem = Nav.MenuItems[5]; // Mở ca trước khi bán
    }

    private void OnSelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        if (args.SelectedItem is not NavigationViewItem { Tag: string tag } item) return;
        if (Pages.TryGetValue(tag, out var page)) _navigation.Navigate(page);
        else _navigation.Navigate(typeof(PlaceholderPage), item.Content);
    }
}
