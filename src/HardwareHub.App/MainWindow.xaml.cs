using Microsoft.UI.Xaml;
using HardwareHub.App.Views;

namespace HardwareHub.App;

public sealed partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        ExtendsContentIntoTitleBar = false;
        AppWindow.Resize(new Windows.Graphics.SizeInt32(1366, 820));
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
