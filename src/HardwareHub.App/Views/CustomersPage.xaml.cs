using HardwareHub.App.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace HardwareHub.App.Views;

public sealed partial class CustomersPage : Page
{
    public CustomersViewModel ViewModel { get; } = App.Services.GetRequiredService<CustomersViewModel>();

    public CustomersPage() => InitializeComponent();

    protected override async void OnNavigatedTo(NavigationEventArgs e) => await ViewModel.SearchCommand.ExecuteAsync(null);
}
