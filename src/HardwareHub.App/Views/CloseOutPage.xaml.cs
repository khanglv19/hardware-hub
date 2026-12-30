using HardwareHub.App.Controls;
using HardwareHub.App.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Navigation;

namespace HardwareHub.App.Views;

public sealed partial class CloseOutPage : Page
{
    public CloseOutViewModel ViewModel { get; } = App.Services.GetRequiredService<CloseOutViewModel>();

    private TextBox? _target;

    public CloseOutPage()
    {
        InitializeComponent();
        Expenses.ViewModel = ViewModel.Expenses;
        ViewModel.Exited += () => ShellPage.Current?.Select("Pos");
        ViewModel.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName != nameof(ViewModel.IsExpenseMode)) return;
            // Đếm tiền đã có phím số riêng; ghi chi vặt thì cần gõ chữ
            ShellPage.Current?.ShowKeyboardButton(ViewModel.IsExpenseMode);
            if (ViewModel.IsExpenseMode) DispatcherQueue.TryEnqueue(Expenses.FocusAmount);
        };
    }

    protected override async void OnNavigatedTo(NavigationEventArgs e)
    {
        ViewModel.IsFloatMode = false;
        await ViewModel.LoadAsync();
    }

    private static CashCountRow? RowOf(object sender) => (sender as FrameworkElement)?.Tag as CashCountRow;

    private void OnMinus(object sender, RoutedEventArgs e) => RowOf(sender)?.Add(-1);
    private void OnPlus(object sender, RoutedEventArgs e) => RowOf(sender)?.Add(1);

    // Đang nhập thì không hiện số 0 mờ; rời ô thì hiện lại.
    private void OnCountFocus(object sender, RoutedEventArgs e)
    {
        _target = sender as TextBox;
        if (_target is null) return;
        _target.PlaceholderText = "";
        _target.SelectAll();
    }

    private void OnCountLostFocus(object sender, RoutedEventArgs e)
    {
        if (sender is TextBox box) box.PlaceholderText = "0";
    }

    private void OnCountKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key != Windows.System.VirtualKey.Enter) return;
        e.Handled = true;
        FocusManager.TryMoveFocus(FocusNavigationDirection.Next, new FindNextElementOptions { SearchRoot = XamlRoot.Content });
    }

    private void OnKeypad(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: string key }) return;
        if (FocusManager.GetFocusedElement(XamlRoot) is TextBox { Tag: CashCountRow } focused) _target = focused;
        if (_target is null || _target.Tag is not CashCountRow row) return;
        if (key == "next")
        {
            _target.Focus(FocusState.Programmatic);
            FocusManager.TryMoveFocus(FocusNavigationDirection.Next, new FindNextElementOptions { SearchRoot = XamlRoot.Content });
            return;
        }
        // Ô vừa chọn (đang bôi đen) thì gõ số mới thay số cũ.
        var text = _target.SelectionLength == _target.Text.Length && _target.Text.Length > 0 && key is not ("back" or "clear") ? "" : row.CountText;
        row.CountText = NumberPad.Type(text, key).TrimStart('0');
        _target.SelectionStart = row.CountText.Length;
        _target.SelectionLength = 0;
    }
}
