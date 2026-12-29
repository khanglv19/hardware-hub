using HardwareHub.App.Services;
using HardwareHub.App.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Navigation;

namespace HardwareHub.App.Views;

public sealed partial class PriceLookupPage : Page
{
    public PriceLookupViewModel ViewModel { get; } = App.Services.GetRequiredService<PriceLookupViewModel>();
    private CameraBarcodeScanner? _camera;

    public PriceLookupPage()
    {
        InitializeComponent();
        Loaded += (_, _) => ScanBox.Focus(FocusState.Programmatic);
    }

    protected override async void OnNavigatedFrom(NavigationEventArgs e)
    {
        base.OnNavigatedFrom(e);
        await StopCameraAsync();
    }

    private void OnFocusScan(KeyboardAccelerator s, KeyboardAcceleratorInvokedEventArgs e) { ScanBox.Focus(FocusState.Programmatic); e.Handled = true; }

    private void OnScanKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key != Windows.System.VirtualKey.Enter) return;
        e.Handled = true;
        ViewModel.LookupCommand.Execute(ScanBox.Text);
    }

    private void OnLookup(object sender, RoutedEventArgs e) => ViewModel.LookupCommand.Execute(ViewModel.Code);

    private void OnKeypad(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: string key }) return;
        if (key == "enter") { ViewModel.LookupCommand.Execute(ViewModel.Code); return; }
        var t = ViewModel.Code;
        ViewModel.Code = key switch { "back" => t.Length > 0 ? t[..^1] : "", "clear" => "", _ => t + key };
        ScanBox.SelectionStart = ViewModel.Code.Length;
    }

    private async void OnCameraToggle(object sender, RoutedEventArgs e)
    {
        if (CameraToggle.IsChecked != true) { await StopCameraAsync(); return; }
        try
        {
            _camera = new CameraBarcodeScanner();
            _camera.Detected += OnCameraDetected;
            CameraPreview.Source = await _camera.StartAsync();
            CameraPanel.Visibility = Visibility.Visible;
            ViewModel.ErrorMessage = null;
        }
        catch (Exception ex)
        {
            await StopCameraAsync();
            ViewModel.ErrorMessage = ex.Message;
        }
    }

    private async void OnCameraClose(object sender, RoutedEventArgs e) => await StopCameraAsync();

    private void OnCameraDetected(string code)
    {
        CameraStatus.Text = $"Đã đọc: {code}";
        ViewModel.LookupCommand.Execute(code);
    }

    private async Task StopCameraAsync()
    {
        CameraToggle.IsChecked = false;
        CameraPanel.Visibility = Visibility.Collapsed;
        CameraPreview.Source = null;
        if (_camera is { } camera)
        {
            _camera = null;
            camera.Detected -= OnCameraDetected;
            await camera.DisposeAsync();
        }
    }
}
