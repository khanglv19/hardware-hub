using HardwareHub.App.ViewModels;
using HardwareHub.Application.Catalog;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Navigation;
using Windows.System;

namespace HardwareHub.App.Views;

public sealed partial class ReturnsPage : Page
{
    public ReturnsViewModel ViewModel { get; } = App.Services.GetRequiredService<ReturnsViewModel>();

    public ReturnsPage()
    {
        InitializeComponent();
        NavigationCacheMode = NavigationCacheMode.Required;
    }

    protected override async void OnNavigatedTo(NavigationEventArgs e) => await ViewModel.LoadCommand.ExecuteAsync(null);

    private void OnInvoiceKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Enter) ViewModel.FindInvoiceCommand.Execute(null);
    }

    private async void OnProductTextChanged(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args)
    {
        if (args.Reason == AutoSuggestionBoxTextChangeReason.UserInput) await ViewModel.SuggestProductsAsync(sender.Text);
    }

    private async void OnProductSubmitted(AutoSuggestBox sender, AutoSuggestBoxQuerySubmittedEventArgs args) =>
        await ViewModel.AddProductAsync(args.ChosenSuggestion as ProductSearchItem);

    private void OnRemoveFreeLine(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: FreeReturnLineViewModel line }) ViewModel.RemoveFreeLineCommand.Execute(line);
    }
}
