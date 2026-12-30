using HardwareHub.App.Services;
using HardwareHub.App.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Navigation;
using Windows.System;

namespace HardwareHub.App.Views;

public sealed partial class LookupPage : Page
{
    public LookupViewModel ViewModel { get; } = App.Services.GetRequiredService<LookupViewModel>();
    private CameraBarcodeScanner? _camera;

    public LookupPage()
    {
        InitializeComponent();
        Loaded += (_, _) =>
        {
            // Màn hình thấp thì dành chỗ cho danh sách, cần mới bật phím số
            KeypadToggle.IsChecked = ActualHeight >= 760;
            UpdateKeypad();
            SearchInput.Focus(FocusState.Programmatic);
        };
        ViewModel.PropertyChanged += async (_, e) =>
        {
            if (e.PropertyName != nameof(ViewModel.ShowingAll)) return;
            UpdateKeypad();
            if (ViewModel.ShowingAll) await StopCameraAsync(); // khung camera nằm trong phần thông tin đang bị che
            else DispatcherQueue.TryEnqueue(() => { if (ViewModel.Selected is { } item) Results.ScrollIntoView(item); });
        };
    }

    private DataTemplate RowTemplate(bool all) => (DataTemplate)Resources[all ? "WideRow" : "ShortRow"];
    private string AllButtonText(bool all) => all ? "Thu bảng lại" : "Toàn bộ hàng";
    /// <summary>Bảng toàn bộ hàng tự tải tới hết nên không cần nút Xem thêm.</summary>
    private Visibility MoreVisible(bool hasMore, bool all) => hasMore && !all ? Visibility.Visible : Visibility.Collapsed;

    private void OnToggleAll(object sender, RoutedEventArgs e)
    {
        ViewModel.ShowingAll = !ViewModel.ShowingAll;
        SearchInput.Focus(FocusState.Programmatic);
    }

    private void OnItemClick(object sender, ItemClickEventArgs e)
    {
        if (ViewModel.ShowingAll && e.ClickedItem is LookupItem item) ViewModel.Open(item);
    }

    protected override async void OnNavigatedTo(NavigationEventArgs e) => await ViewModel.LoadAsync();

    protected override async void OnNavigatedFrom(NavigationEventArgs e)
    {
        base.OnNavigatedFrom(e);
        await StopCameraAsync();
    }

    private void OnFocusSearch(KeyboardAccelerator s, KeyboardAcceleratorInvokedEventArgs e)
    {
        SearchInput.Focus(FocusState.Programmatic);
        SearchInput.SelectAll();
        e.Handled = true;
    }

    private void OnSearchKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Enter) Submit();
        else if (e.Key == VirtualKey.Down && ViewModel.Items.Count > 0) Results.Focus(FocusState.Keyboard);
        else return;
        e.Handled = true;
    }

    /// <summary>Tìm xong bôi đen chữ vừa gõ để quét hoặc gõ món kế tiếp thì thay luôn.</summary>
    private void Submit()
    {
        ViewModel.SubmitCommand.Execute(SearchInput.Text);
        SearchInput.SelectAll();
    }

    private void OnKeypadToggle(object sender, RoutedEventArgs e) => UpdateKeypad();

    private void UpdateKeypad() =>
        Keypad.Visibility = KeypadToggle.IsChecked == true && !ViewModel.ShowingAll ? Visibility.Visible : Visibility.Collapsed;

    private void OnKeypad(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: string key }) return;
        if (key == "enter") { Submit(); return; }
        // Chữ đang bôi đen (vừa tìm xong) thì số mới thay chữ cũ
        var text = SearchInput.SelectionLength > 0 && SearchInput.SelectionLength == SearchInput.Text.Length ? "" : ViewModel.SearchText;
        ViewModel.SearchText = key switch { "back" => text.Length > 0 ? text[..^1] : "", "clear" => "", _ => text + key };
        SearchInput.SelectionStart = ViewModel.SearchText.Length;
        SearchInput.SelectionLength = 0;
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
        ViewModel.SubmitCommand.Execute(code);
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
