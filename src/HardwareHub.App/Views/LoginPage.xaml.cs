using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Navigation;
using HardwareHub.App.ViewModels;

namespace HardwareHub.App.Views;

public sealed partial class LoginPage : Page
{
    public LoginViewModel ViewModel { get; } = App.Services.GetRequiredService<LoginViewModel>();

    public LoginPage()
    {
        InitializeComponent();
        ViewModel.SignedIn += (_, _) => Frame.Navigate(typeof(ShellPage));
    }

    private readonly CancellationTokenSource _leaving = new();

    protected override async void OnNavigatedTo(NavigationEventArgs e) => await ViewModel.ConnectAsync(_leaving.Token);
    protected override void OnNavigatedFrom(NavigationEventArgs e) => _leaving.Cancel();

    private void OnPasswordChanged(object sender, Microsoft.UI.Xaml.RoutedEventArgs e) => ViewModel.Password = PasswordInput.Password;

    private void OnPasswordKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == Windows.System.VirtualKey.Enter) ViewModel.SubmitCommand.Execute(null);
    }
}
