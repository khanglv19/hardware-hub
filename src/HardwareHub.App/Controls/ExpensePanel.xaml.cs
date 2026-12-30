using HardwareHub.App.ViewModels;
using HardwareHub.Application.Cash;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.System;

namespace HardwareHub.App.Controls;

/// <summary>Phần Chi vặt của màn hình Kết toán: bên trái là các khoản đã chi, bên phải nhập khoản mới.</summary>
public sealed partial class ExpensePanel : UserControl
{
    /// <summary>Màn hình Kết toán gán ngay sau khi tạo, trước khi giao diện được nạp.</summary>
    public ExpensesViewModel ViewModel { get; set; } = null!;

    public ExpensePanel()
    {
        InitializeComponent();
        Pad.KeyPressed += OnKeypad;
    }

    public void FocusAmount() => AmountBox.Focus(FocusState.Programmatic);

    // Trên màn hình này chỉ có số tiền là số, nên phím số luôn vào ô số tiền
    private void OnKeypad(string key)
    {
        if (key == NumberPad.Enter) { NoteBox.Focus(FocusState.Programmatic); return; }
        ViewModel.TypeAmount(key);
        AmountBox.SelectionStart = AmountBox.Text.Length;
    }

    private void OnAmountKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key != VirtualKey.Enter) return;
        e.Handled = true;
        NoteBox.Focus(FocusState.Programmatic);
    }

    private void OnNoteKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key != VirtualKey.Enter) return;
        e.Handled = true;
        if (ViewModel.RecordCommand.CanExecute(null)) ViewModel.RecordCommand.Execute(null);
    }

    private void OnAmountLostFocus(object sender, RoutedEventArgs e) => ViewModel.FormatAmount();

    private void OnSuggestion(object sender, RoutedEventArgs e) => ViewModel.Note = (string)((Button)sender).Content;

    private void OnCancelExpense(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: ShiftExpenseDto expense } && ViewModel.CancelCommand.CanExecute(expense)) ViewModel.CancelCommand.Execute(expense);
    }
}
