using HardwareHub.App.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace HardwareHub.App.Views;

public sealed partial class DataExchangePage : Page
{
    public DataExchangeViewModel ViewModel { get; } = App.Services.GetRequiredService<DataExchangeViewModel>();

    public DataExchangePage() => InitializeComponent();

    protected override void OnNavigatedTo(NavigationEventArgs e) => ViewModel.Init();

    private void OnExport(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: ExportOption option }) ViewModel.ExportCommand.Execute(option);
    }
}
