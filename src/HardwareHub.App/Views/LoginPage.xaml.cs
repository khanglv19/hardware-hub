using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Navigation;
using HardwareHub.App.ViewModels;

namespace HardwareHub.App.Views;

public sealed partial class LoginPage : Page
{
    public LoginViewModel ViewModel { get; } = App.Services.GetRequiredService<LoginViewModel>();

    /// <summary>Máy cảm ứng không có bàn phím rời: đã bật thì đăng xuất ra vẫn còn, khỏi bật lại.</summary>
    private static bool _keyboardOn;

    public LoginPage()
    {
        InitializeComponent();
        ViewModel.SignedIn += (_, _) => Frame.Navigate(typeof(ShellPage));
        Keyboard.CloseRequested += (_, _) => ShowKeyboard(false);
        Keyboard.ModeChanged += (_, _) => KeyboardPanel.Width = Keyboard.PanelWidth;
        ShowKeyboard(_keyboardOn);
        Loaded += (_, _) => UsernameInput.Focus(FocusState.Programmatic);
    }

    public void ShowKeyboard(bool on)
    {
        _keyboardOn = on;
        KeyboardPanel.Width = Keyboard.PanelWidth;
        KeyboardPanel.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        // Form tạo tài khoản lần đầu dài hơn: bỏ bớt tên app để các ô và nút không bị bàn phím đẩy khuất
        Heading.Visibility = on && ViewModel.IsFirstRun ? Visibility.Collapsed : Visibility.Visible;
        KeyboardButtonText.Text = on ? "Tắt bàn phím" : "Bật bàn phím";
        AutomationProperties.SetName(KeyboardButton, KeyboardButtonText.Text);
    }

    private void OnToggleKeyboard(object sender, RoutedEventArgs e)
    {
        ShowKeyboard(!_keyboardOn);
        // Phím ảo gõ vào ô đang chọn, nên chưa chọn ô nào thì chọn sẵn ô còn trống
        if (_keyboardOn && FocusManager.GetFocusedElement(XamlRoot) is not (TextBox or PasswordBox))
            ((Control)(UsernameInput.Text.Length == 0 ? UsernameInput : PasswordInput)).Focus(FocusState.Programmatic);
    }

    private static MainWindow Window => (MainWindow)((App)Microsoft.UI.Xaml.Application.Current).MainWindow!;

    private void OnToggleFullScreen(object sender, RoutedEventArgs e) => Window.SetFullScreen(!Window.IsFullScreen);

    /// <summary>Chưa đăng nhập thì không có giỏ hàng nào đang mở, nên thoát luôn được.</summary>
    private void OnExit(object sender, RoutedEventArgs e) => Window.Close();

    /// <summary>Enter ở ô tên thì qua ô kế tiếp.</summary>
    private void OnFieldKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key != Windows.System.VirtualKey.Enter) return;
        e.Handled = true;
        ((Control)(sender.Equals(UsernameInput) && ViewModel.IsFirstRun ? DisplayNameInput : PasswordInput)).Focus(FocusState.Programmatic);
    }

    private readonly CancellationTokenSource _leaving = new();

    protected override async void OnNavigatedTo(NavigationEventArgs e)
    {
        await ViewModel.ConnectAsync(_leaving.Token);
        ShowKeyboard(_keyboardOn); // giờ mới biết có phải lần đầu không
    }

    protected override void OnNavigatedFrom(NavigationEventArgs e) => _leaving.Cancel();

    private void OnPasswordChanged(object sender, RoutedEventArgs e) => ViewModel.Password = PasswordInput.Password;

    private void OnPasswordKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == Windows.System.VirtualKey.Enter) ViewModel.SubmitCommand.Execute(null);
    }
}
