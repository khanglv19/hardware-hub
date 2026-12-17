using HardwareHub.App.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace HardwareHub.App.Views;

public sealed partial class StockCountPage : Page
{
    public StockCountViewModel ViewModel { get; } = App.Services.GetRequiredService<StockCountViewModel>();

    public StockCountPage()
    {
        InitializeComponent();
        NavigationCacheMode = NavigationCacheMode.Required; // giữ số đang nhập khi chuyển màn hình
    }

    protected override async void OnNavigatedTo(NavigationEventArgs e) => await ViewModel.LoadCommand.ExecuteAsync(null);
}
