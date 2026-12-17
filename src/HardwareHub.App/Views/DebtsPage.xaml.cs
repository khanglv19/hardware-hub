using HardwareHub.App.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace HardwareHub.App.Views;

public sealed partial class DebtsPage : Page
{
    public DebtsViewModel ViewModel { get; } = App.Services.GetRequiredService<DebtsViewModel>();

    public DebtsPage() => InitializeComponent();

    protected override async void OnNavigatedTo(NavigationEventArgs e) => await ViewModel.LoadCommand.ExecuteAsync(null);
}
