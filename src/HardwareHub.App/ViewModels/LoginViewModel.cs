using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HardwareHub.App.Services;
using HardwareHub.Application.Identity;

namespace HardwareHub.App.ViewModels;

public sealed partial class LoginViewModel(IUseCases useCases, UserSession session) : ViewModelBase
{
    [ObservableProperty] public partial bool IsFirstRun { get; set; }
    [ObservableProperty] public partial string Username { get; set; } = "";
    [ObservableProperty] public partial string DisplayName { get; set; } = "";
    [ObservableProperty] public partial string Password { get; set; } = "";

    public event EventHandler? SignedIn;

    public Task LoadAsync() => RunAsync(async () => IsFirstRun = await useCases.QueryAsync(new IsFirstRunQuery()));

    [RelayCommand]
    private Task SubmitAsync() => RunAsync(async () =>
    {
        var user = IsFirstRun
            ? await useCases.SendAsync(new CreateOwnerAccountCommand(Username, DisplayName, Password))
            : await useCases.QueryAsync(new SignInQuery(Username, Password));

        Password = "";
        session.SignIn(user);
        SignedIn?.Invoke(this, EventArgs.Empty);
    });
}
