using Microsoft.UI.Xaml;
using HardwareHub.App.Services;
using HardwareHub.App.ViewModels;
using HardwareHub.App.Views;
using HardwareHub.Contracts;
using Microsoft.Extensions.DependencyInjection;

namespace HardwareHub.App;

public sealed partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        ExtendsContentIntoTitleBar = false;
        // Thanh tiêu đề sáng tối theo Windows như phần còn lại của app
        if (Microsoft.UI.Windowing.AppWindowTitleBar.IsCustomizationSupported())
            AppWindow.TitleBar.PreferredTheme = Microsoft.UI.Windowing.TitleBarTheme.UseDefaultAppMode;
        AppWindow.Resize(new Windows.Graphics.SizeInt32(1366, 820)); // cỡ khi bỏ phóng to
        SetFullScreen(true);
        AppWindow.Closing += OnClosing;
    }

    public bool IsFullScreen => AppWindow.Presenter.Kind == Microsoft.UI.Windowing.AppWindowPresenterKind.FullScreen;

    /// <summary>Toàn màn hình thì che cả thanh taskbar và không có thanh tiêu đề. Thu lại thì là cửa sổ phóng to như bình thường.</summary>
    public void SetFullScreen(bool on)
    {
        AppWindow.SetPresenter(on ? Microsoft.UI.Windowing.AppWindowPresenterKind.FullScreen : Microsoft.UI.Windowing.AppWindowPresenterKind.Overlapped);
        if (AppWindow.Presenter is Microsoft.UI.Windowing.OverlappedPresenter window) window.Maximize();
    }

    private void OnFullScreenKey(Microsoft.UI.Xaml.Input.KeyboardAccelerator sender, Microsoft.UI.Xaml.Input.KeyboardAcceleratorInvokedEventArgs e)
    {
        e.Handled = true;
        SetFullScreen(!IsFullScreen);
    }

    private bool _closing;
    private bool _asking;

    /// <summary>
    /// Còn hàng trong giỏ hoặc đơn treo thì không cho tắt app (nút X, Alt+F4). Tắt máy hay mất điện thì đơn vẫn ở máy chủ,
    /// đăng nhập lại là phải xử lý tiếp.
    /// </summary>
    private async void OnClosing(Microsoft.UI.Windowing.AppWindow sender, Microsoft.UI.Windowing.AppWindowClosingEventArgs args)
    {
        if (_closing || !App.Services.GetRequiredService<UserSession>().IsAuthenticated) return;
        args.Cancel = true;
        if (_asking) return;
        _asking = true;
        try
        {
            var open = await App.Services.GetRequiredService<PosViewModel>().GetOpenOrdersAsync();
            if (open.Count > 0)
            {
                ShellPage.Current?.Select("Pos");
                await App.Services.GetRequiredService<IDialogService>().ShowAsync("Chưa tắt được ứng dụng",
                    "Còn đơn chưa xử lý. Hãy thanh toán hoặc xóa các đơn này trước:\n• " + string.Join("\n• ", open));
                return;
            }
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(2));
            try { await App.Services.GetRequiredService<HardwareHubClient>().SignOutAsync(timeout.Token); }
            catch (Exception ex) { Serilog.Log.Warning(ex, "Chưa báo đăng xuất được cho máy chủ, phiên sẽ tự hết hạn"); }
            _closing = true;
            Close();
        }
        catch (Exception ex)
        {
            // Ví dụ một hộp thoại khác đang mở: giữ app chạy, người dùng đóng hộp thoại rồi thử lại
            Serilog.Log.Warning(ex, "Chưa kiểm tra được đơn đang mở khi tắt app");
        }
        finally { _asking = false; }
    }

    public void ShowLogin()
    {
        StartupRing.IsActive = false;
        StartupRing.Visibility = Visibility.Collapsed;
        RootFrame.Navigate(typeof(LoginPage));
    }
}
