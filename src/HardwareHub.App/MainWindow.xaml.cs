using Microsoft.UI.Xaml;
using HardwareHub.App.Views;

namespace HardwareHub.App;

public sealed partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        ExtendsContentIntoTitleBar = false;
        AppWindow.Resize(new Windows.Graphics.SizeInt32(1366, 820)); // cỡ khi bỏ phóng to
        // Mở ứng dụng là phóng to toàn màn hình (vẫn còn thanh tiêu đề để thu nhỏ/đóng).
        if (AppWindow.Presenter is Microsoft.UI.Windowing.OverlappedPresenter presenter) presenter.Maximize();
    }

    public void ShowLogin()
    {
        StartupRing.IsActive = false;
        StartupRing.Visibility = Visibility.Collapsed;
        RootFrame.Navigate(typeof(LoginPage));
    }

    public void ShowFatal(string message)
    {
        StartupRing.IsActive = false;
        StartupRing.Visibility = Visibility.Collapsed;
        FatalBar.Message = message;
        FatalBar.IsOpen = true;
    }
}
