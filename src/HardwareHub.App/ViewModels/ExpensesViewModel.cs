using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HardwareHub.App.Controls;
using HardwareHub.App.Helpers;
using HardwareHub.Application.Cash;
using HardwareHub.Contracts;

namespace HardwareHub.App.ViewModels;

/// <summary>Chi vặt lấy tiền từ két trong ca đang mở: ghi khoản chi, xem các khoản đã ghi, hủy khoản ghi nhầm.</summary>
public sealed partial class ExpensesViewModel(HardwareHubClient api) : ViewModelBase
{
    private readonly RetryKey _recordKey = new();
    private readonly RetryKey _cancelKey = new();

    /// <summary>Khoản mới nhất ở trên cùng, khoản đã hủy vẫn còn.</summary>
    public ObservableCollection<ShiftExpenseDto> Items { get; } = [];

    [ObservableProperty] public partial string AmountText { get; set; } = "";
    [ObservableProperty] public partial string Note { get; set; } = "";

    public bool IsEmpty => Items.Count == 0;
    public string TotalText => Format.Money(Items.Where(e => e.CancelReason is null).Sum(e => e.Amount));

    /// <summary>Xong việc chi vặt, quay về đếm tiền.</summary>
    public event Action? Closed;

    private bool IsTyping => !string.IsNullOrWhiteSpace(AmountText) || !string.IsNullOrWhiteSpace(Note);

    protected override string ScreenName => "Chi vặt";

    public override string? UnfinishedWork => IsTyping ? "Chi vặt: khoản chi đang nhập chưa ghi" : base.UnfinishedWork;

    public Task LoadAsync() => RunAsync(ReloadAsync);

    private async Task ReloadAsync()
    {
        var expenses = await api.GetMyExpensesAsync();
        Items.Clear();
        foreach (var e in expenses.Reverse()) Items.Add(e);
        ShowTotal();
    }

    private void ShowTotal()
    {
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(TotalText));
    }

    /// <summary>Bấm phím số: gõ tới đâu tách hàng nghìn tới đó.</summary>
    public void TypeAmount(string key)
    {
        AmountText = NumberPad.Type(Digits, key);
        FormatAmount();
    }

    public void FormatAmount() => AmountText = Format.TryParseMoney(AmountText, out var amount) && amount > 0 ? Format.Number(amount) : "";

    private string Digits => new(AmountText.Where(char.IsDigit).ToArray());

    [RelayCommand]
    private Task RecordAsync() => RunAsync(async () =>
    {
        Format.TryParseMoney(AmountText, out var amount);
        var saved = await _recordKey.SendAsync(key => api.RecordExpenseAsync(amount, Note, key));
        AmountText = Note = "";
        Items.Insert(0, saved);
        ShowTotal();
        InfoMessage = $"Đã ghi khoản chi {saved.Note}, {Format.Money(saved.Amount)}.";
    });

    [RelayCommand]
    private async Task CancelAsync(ShiftExpenseDto expense)
    {
        var reason = await Dialogs.AskReasonAsync("Hủy khoản chi", $"{expense.Note}, {Format.Money(expense.Amount)}. Tiền được tính trả lại két, khoản này vẫn còn trong danh sách kèm lý do hủy.",
            "Ghi nhầm", "Hủy khoản chi");
        if (reason is not null) await CancelAsync(expense, reason);
    }

    public Task CancelAsync(ShiftExpenseDto expense, string reason) => RunAsync(async () =>
    {
        await _cancelKey.SendAsync(key => api.CancelExpenseAsync(expense.Number, reason, key));
        await ReloadAsync();
        InfoMessage = $"Đã hủy khoản chi {expense.Note}, {Format.Money(expense.Amount)}.";
    });

    /// <summary>Về kết toán. Khoản đang gõ mà chưa ghi thì hỏi lại, vì quên ghi là két thiếu tiền.</summary>
    [RelayCommand]
    private async Task CloseAsync()
    {
        if (IsTyping && !await Dialogs.ConfirmAsync("Khoản chi chưa ghi", "Khoản chi đang nhập chưa được ghi vào ca. Bỏ khoản này?", "Bỏ")) return;
        AmountText = Note = "";
        ErrorMessage = InfoMessage = null;
        Closed?.Invoke();
    }
}
