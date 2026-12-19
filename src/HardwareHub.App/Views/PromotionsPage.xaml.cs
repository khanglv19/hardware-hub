using HardwareHub.App.ViewModels;
using HardwareHub.Application.Catalog;
using HardwareHub.Application.Pricing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace HardwareHub.App.Views;

public sealed partial class PromotionsPage : Page
{
    public PromotionsViewModel ViewModel { get; } = App.Services.GetRequiredService<PromotionsViewModel>();

    public PromotionsPage() => InitializeComponent();

    protected override async void OnNavigatedTo(NavigationEventArgs e) => await ViewModel.LoadCommand.ExecuteAsync(null);

    private async void OnProductTextChanged(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args)
    {
        if (args.Reason == AutoSuggestionBoxTextChangeReason.UserInput) await ViewModel.SuggestProductsAsync(sender.Text);
    }

    private void OnProductSubmitted(AutoSuggestBox sender, AutoSuggestBoxQuerySubmittedEventArgs args)
    {
        var item = args.ChosenSuggestion as ProductSearchItem ?? ViewModel.ProductSuggestions.FirstOrDefault();
        if (item is not null) ViewModel.AddProduct(item);
    }

    private void OnRemoveProduct(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: PromotionProductDto p }) ViewModel.RemoveProductCommand.Execute(p);
    }
}
