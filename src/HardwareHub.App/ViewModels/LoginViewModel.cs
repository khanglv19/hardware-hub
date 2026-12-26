using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HardwareHub.App.Services;
using HardwareHub.Contracts;

namespace HardwareHub.App.ViewModels;

public sealed partial class LoginViewModel(HardwareHubClient api, UserSession session, SettingsService settings) : ViewModelBase
{
    [ObservableProperty] public partial bool IsFirstRun { get; set; }
    /// <summary>Máy chủ đã trả lời: mới cho đăng nhập.</summary>
    [ObservableProperty] public partial bool IsConnected { get; set; }
    [ObservableProperty] public partial string Username { get; set; } = "";
    [ObservableProperty] public partial string DisplayName { get; set; } = "";
    [ObservableProperty] public partial string Password { get; set; } = "";

    public event EventHandler? SignedIn;

    /// <summary>Lúc mới bật máy, dịch vụ máy chủ có thể lên sau app: đợi cho tới khi nối được.</summary>
    public async Task ConnectAsync(CancellationToken ct)
    {
        for (var attempt = 1; !ct.IsCancellationRequested; attempt++)
        {
            try
            {
                IsFirstRun = await api.IsSetupRequiredAsync(ct);
                IsConnected = true;
                ErrorMessage = null;
                return;
            }
            catch (OperationCanceledException) { return; }
            catch (Exception ex)
            {
                if (attempt == 1) Serilog.Log.Warning(ex, "Chưa kết nối được máy chủ HardwareHub");
                ErrorMessage = attempt < 10
                    ? "Đang kết nối máy chủ HardwareHub…"
                    : "Chưa kết nối được máy chủ HardwareHub. Kiểm tra dịch vụ HardwareHubApi đang chạy trên máy này. App vẫn tự thử lại.";
            }
            try { await Task.Delay(TimeSpan.FromSeconds(2), ct); } catch (OperationCanceledException) { return; }
        }
    }

    [RelayCommand]
    private Task SubmitAsync() => RunAsync(async () =>
    {
        if (!IsConnected) return;
        var user = IsFirstRun
            ? await api.CreateOwnerAsync(new CreateOwnerRequest(Username, DisplayName, Password))
            : await api.SignInAsync(Username, Password);

        Password = "";
        settings.Apply(await api.GetStoreAsync());
        session.SignIn(user);
        SignedIn?.Invoke(this, EventArgs.Empty);
    });
}
