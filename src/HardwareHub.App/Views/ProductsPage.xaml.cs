using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using HardwareHub.App.ViewModels;

namespace HardwareHub.App.Views;

public sealed partial class ProductsPage : Page
{
    public ProductsViewModel ViewModel { get; } = App.Services.GetRequiredService<ProductsViewModel>();

    public ProductsPage() => InitializeComponent();

    protected override async void OnNavigatedTo(NavigationEventArgs e) => await ViewModel.SearchCommand.ExecuteAsync(null);
}
