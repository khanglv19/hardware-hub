using HardwareHub.App.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace HardwareHub.App.Views;

public sealed partial class SuppliersPage : Page
{
    public SuppliersViewModel ViewModel { get; } = App.Services.GetRequiredService<SuppliersViewModel>();

    public SuppliersPage() => InitializeComponent();

    protected override async void OnNavigatedTo(NavigationEventArgs e) => await ViewModel.SearchCommand.ExecuteAsync(null);
}
