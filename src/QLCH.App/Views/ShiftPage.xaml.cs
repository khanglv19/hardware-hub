using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using QLCH.App.ViewModels;

namespace QLCH.App.Views;

public sealed partial class ShiftPage : Page
{
    public ShiftViewModel ViewModel { get; } = App.Services.GetRequiredService<ShiftViewModel>();

    public ShiftPage() => InitializeComponent();

    protected override async void OnNavigatedTo(NavigationEventArgs e) => await ViewModel.LoadAsync();
}
