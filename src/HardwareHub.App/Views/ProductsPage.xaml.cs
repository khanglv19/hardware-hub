using HardwareHub.App.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace HardwareHub.App.Views;

public sealed partial class ProductsPage : Page
{
    public ProductsViewModel ViewModel { get; } = App.Services.GetRequiredService<ProductsViewModel>();
    public BulkPriceViewModel Bulk { get; } = App.Services.GetRequiredService<BulkPriceViewModel>();

    public ProductsPage() => InitializeComponent();

    protected override async void OnNavigatedTo(NavigationEventArgs e)
    {
        await ViewModel.InitCommand.ExecuteAsync(null);
        await Bulk.InitCommand.ExecuteAsync(null);
    }
}
