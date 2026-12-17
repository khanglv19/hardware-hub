using HardwareHub.App.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace HardwareHub.App.Views;

public sealed partial class InvoicesPage : Page
{
    public InvoicesViewModel ViewModel { get; } = App.Services.GetRequiredService<InvoicesViewModel>();

    public InvoicesPage() => InitializeComponent();

    protected override async void OnNavigatedTo(NavigationEventArgs e) => await ViewModel.SearchCommand.ExecuteAsync(null);

    private void OnReturn(object sender, Microsoft.UI.Xaml.RoutedEventArgs e)
    {
        if (ViewModel.Detail is { } d) ShellPage.Current?.Select("Returns", d.Id);
    }
}
