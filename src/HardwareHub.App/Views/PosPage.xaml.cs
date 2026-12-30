using HardwareHub.App.Services;
using HardwareHub.App.ViewModels;
using HardwareHub.Application.Catalog;
using HardwareHub.Application.Partners;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Navigation;

namespace HardwareHub.App.Views;

public sealed partial class PosPage : Page
{
    // Giữ một phiên bán hàng suốt thời gian app chạy để đơn đang giữ không mất khi chuyển màn hình.
    public PosViewModel ViewModel { get; } = App.Services.GetRequiredService<PosViewModel>();

    private CameraBarcodeScanner? _camera;
    private bool _keypadOnQuantity;
    private bool _quantityEnterDown;

    public PosPage()
    {
        InitializeComponent();
        NavigationCacheMode = NavigationCacheMode.Required;
        ViewModel.FocusRequested += OnFocusRequested;
        // Lúc OnNavigatedTo màn hình chưa hiện nên chưa đặt con trỏ được: vừa đăng nhập mà quét ngay thì mất mã
        Loaded += (_, _) => OnFocusRequested("scan");
    }

    protected override async void OnNavigatedTo(NavigationEventArgs e) => await ViewModel.LoadAsync();

    protected override async void OnNavigatedFrom(NavigationEventArgs e)
    {
        base.OnNavigatedFrom(e);
        await StopCameraAsync();
    }

    // ---------- Quét mã / nhập mã 6 số ----------

    private void OnFocusRequested(string target)
    {
        // Đợi ô số lượng hiện ra (Visibility vừa đổi) rồi mới đặt focus.
        DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
        {
            if (target == "quantity")
            {
                _keypadOnQuantity = true;
                _quantityEnterDown = false;
                ScannedQuantity.Focus(FocusState.Programmatic);
            }
            else
            {
                _keypadOnQuantity = false;
                ScanBox.Focus(FocusState.Programmatic);
            }
        });
    }

    private void OnScanKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key != Windows.System.VirtualKey.Enter) return;
        e.Handled = true;
        ViewModel.SubmitScanCommand.Execute(ScanBox.Text);
    }

    private void OnScanOk(object sender, RoutedEventArgs e) => SubmitKeypadTarget();

    private void OnScanBoxFocus(object sender, RoutedEventArgs e) => _keypadOnQuantity = false;
    private void OnQuantityFocus(object sender, RoutedEventArgs e) => _keypadOnQuantity = true;

    // Enter ở ô số lượng: đưa hàng lên danh sách rồi quay lại ô quét. Chỉ tính phím Enter nhấn khi đang ở ô này
    // (Enter của máy quét ở ô mã không được làm hàng vừa quét lên danh sách luôn).
    private void OnQuantityKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == Windows.System.VirtualKey.Enter) _quantityEnterDown = true;
    }

    private void OnQuantityKeyUp(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key != Windows.System.VirtualKey.Enter || !_quantityEnterDown) return;
        _quantityEnterDown = false;
        e.Handled = true;
        ViewModel.SubmitQuantityCommand.Execute(null);
    }

    private void SubmitKeypadTarget()
    {
        if (_keypadOnQuantity && ViewModel.HasScanned && string.IsNullOrWhiteSpace(ViewModel.ScanText))
            ViewModel.SubmitQuantityCommand.Execute(null);
        else
            ViewModel.SubmitScanCommand.Execute(ViewModel.ScanText);
    }

    private void OnKeypad(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: string key }) return;
        if (key == "enter") { SubmitKeypadTarget(); return; } // nút OK = phím Enter
        if (_keypadOnQuantity && ViewModel.Scanned is { } item)
        {
            var text = item.QuantityText;
            item.QuantityText = key switch { "back" => text.Length > 0 ? text[..^1] : "", "clear" => "", _ => text + key };
            ScannedQuantity.SelectionStart = item.QuantityText.Length;
            return;
        }
        var scan = ViewModel.ScanText;
        ViewModel.ScanText = key switch { "back" => scan.Length > 0 ? scan[..^1] : "", "clear" => "", _ => scan + key };
        ScanBox.SelectionStart = ViewModel.ScanText.Length;
    }

    // Ẩn bàn phím nhưng vẫn giữ chỗ, để ô nhập không co giãn khi bật tắt
    private void OnKeypadToggle(object sender, RoutedEventArgs e)
    {
        var on = KeypadToggle.IsChecked == true;
        Keypad.Opacity = on ? 1 : 0;
        Keypad.IsHitTestVisible = on;
    }

    private async void OnCameraClose(object sender, RoutedEventArgs e) => await StopCameraAsync();

    // ---------- Camera laptop thay máy quét ----------

    private async void OnCameraToggle(object sender, RoutedEventArgs e)
    {
        if (CameraToggle.IsChecked != true) { await StopCameraAsync(); return; }
        try
        {
            _camera = new CameraBarcodeScanner();
            _camera.Detected += OnCameraDetected;
            CameraPreview.Source = await _camera.StartAsync();
            // Camera hiện cạnh bàn phím số, bàn phím vẫn dùng được khi đang quét.
            CameraPanel.Visibility = Visibility.Visible;
            ViewModel.ErrorMessage = null;
        }
        catch (Exception ex)
        {
            await StopCameraAsync();
            ViewModel.ErrorMessage = ex.Message;
        }
    }

    private void OnCameraDetected(string code)
    {
        CameraStatus.Text = $"Đã đọc: {code}";
        ViewModel.SubmitScanCommand.Execute(code);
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

    private void OnProductQuerySubmitted(AutoSuggestBox sender, AutoSuggestBoxQuerySubmittedEventArgs args) =>
        ViewModel.SubmitProductSearchCommand.Execute(args.ChosenSuggestion as ProductSearchItem);

    private void OnCustomerTextChanged(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args)
    {
        if (args.Reason == AutoSuggestionBoxTextChangeReason.UserInput) ViewModel.SearchCustomersCommand.Execute(null);
    }

    private void OnCustomerQuerySubmitted(AutoSuggestBox sender, AutoSuggestBoxQuerySubmittedEventArgs args)
    {
        var chosen = args.ChosenSuggestion as CustomerDto ?? ViewModel.CustomerSuggestions.FirstOrDefault();
        if (chosen is not null) ViewModel.SelectCustomerCommand.Execute(chosen);
        ScanBox.Focus(FocusState.Programmatic);
    }

    private void OnWalkIn(object sender, RoutedEventArgs e) => ViewModel.SelectCustomerCommand.Execute(null);

    private void OnRemoveLine(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: CartLineViewModel line }) ViewModel.RemoveLineCommand.Execute(line);
    }

    private void OnCashNote(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: CashNote note }) ViewModel.AddCashNoteCommand.Execute(note);
    }

    private void OnResumeHeld(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is HeldOrder order) ViewModel.ResumeOrderCommand.Execute(order);
        HeldFlyout.Hide();
    }

    private void OnDiscardHeld(object sender, RoutedEventArgs e)
    {
        HeldFlyout.Hide(); // đóng danh sách để hộp thoại xác nhận hiện lên trên
        if (sender is FrameworkElement { Tag: HeldOrder order }) ViewModel.DiscardOrderCommand.Execute(order);
    }

    private void OnFocusSearch(KeyboardAccelerator s, KeyboardAcceleratorInvokedEventArgs e) { ScanBox.Focus(FocusState.Keyboard); e.Handled = true; }
    private void OnFocusCustomer(KeyboardAccelerator s, KeyboardAcceleratorInvokedEventArgs e) { CustomerSearch.Focus(FocusState.Keyboard); e.Handled = true; }
    // F9: ở giỏ hàng thì sang màn hình thanh toán, ở màn hình thanh toán thì hoàn tất.
    private void OnCheckout(KeyboardAccelerator s, KeyboardAcceleratorInvokedEventArgs e)
    {
        if (ViewModel.IsPaying) ViewModel.CheckoutCommand.Execute(null);
        else ViewModel.OpenPaymentCommand.Execute(null);
        e.Handled = true;
    }

    private void OnEscape(KeyboardAccelerator s, KeyboardAcceleratorInvokedEventArgs e)
    {
        if (!ViewModel.IsPaying) return;
        ViewModel.BackToCartCommand.Execute(null);
        e.Handled = true;
    }
    private void OnHold(KeyboardAccelerator s, KeyboardAcceleratorInvokedEventArgs e) { ViewModel.HoldOrderCommand.Execute(null); e.Handled = true; }
    private void OnClearAllKey(KeyboardAccelerator s, KeyboardAcceleratorInvokedEventArgs e) { e.Handled = true; OnClearAll(s, null!); }

    /// <summary>Xóa hết mọi giá trị trên màn hình bán; giỏ còn hàng thì hỏi lại trước.</summary>
    private async void OnClearAll(object sender, RoutedEventArgs e)
    {
        if (ViewModel.CartLineCount > 0 && !await App.Services.GetRequiredService<IDialogService>()
                .ConfirmAsync("Xóa hết", $"Xóa {ViewModel.CartLineCount} dòng hàng, khách và các ô đang nhập?", "Xóa hết"))
            return;
        ViewModel.ClearAllCommand.Execute(null);
        ScanBox.Focus(FocusState.Programmatic);
    }
}
