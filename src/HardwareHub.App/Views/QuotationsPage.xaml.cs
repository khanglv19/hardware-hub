using HardwareHub.App.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace HardwareHub.App.Views;

public sealed partial class QuotationsPage : Page
{
    public QuotationsViewModel ViewModel { get; } = App.Services.GetRequiredService<QuotationsViewModel>();

    public QuotationsPage() => InitializeComponent();

    protected override async void OnNavigatedTo(NavigationEventArgs e) => await ViewModel.SearchCommand.ExecuteAsync(null);

    // Mở báo giá ở màn hình Bán hàng: chuyển thành đơn (giữ giá nếu còn hạn) hoặc sửa
    private void OnConvert(object sender, RoutedEventArgs e)
    {
        if (ViewModel.Detail is { } d) ShellPage.Current?.Select("Pos", (d.Id, false));
    }

    private void OnEdit(object sender, RoutedEventArgs e)
    {
        if (ViewModel.Detail is { } d) ShellPage.Current?.Select("Pos", (d.Id, true));
    }
}
