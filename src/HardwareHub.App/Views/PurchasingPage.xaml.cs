using HardwareHub.App.ViewModels;
using HardwareHub.Application.Catalog;
using HardwareHub.Application.Purchasing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace HardwareHub.App.Views;

public sealed partial class PurchasingPage : Page
{
    public PurchasingViewModel ViewModel { get; } = App.Services.GetRequiredService<PurchasingViewModel>();

    public PurchasingPage()
    {
        InitializeComponent();
        NavigationCacheMode = NavigationCacheMode.Required; // giữ phiếu đang lập khi chuyển màn hình
    }

    protected override async void OnNavigatedTo(NavigationEventArgs e) => await ViewModel.LoadCommand.ExecuteAsync(null);

    private async void OnProductTextChanged(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args)
    {
        if (args.Reason == AutoSuggestionBoxTextChangeReason.UserInput) await ViewModel.SuggestProductsAsync(sender.Text);
    }

    private void OnProductSubmitted(AutoSuggestBox sender, AutoSuggestBoxQuerySubmittedEventArgs args) =>
        ViewModel.AddProductCommand.Execute(args.ChosenSuggestion as ProductSearchItem);

    private void OnRemoveLine(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: PurchaseLineViewModel line }) ViewModel.RemoveLineCommand.Execute(line);
    }

    private void OnReprint(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: PurchaseListItem item }) ViewModel.ReprintCommand.Execute(item);
    }

    private void OnPdf(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: PurchaseListItem item }) ViewModel.PdfCommand.Execute(item);
    }
}
