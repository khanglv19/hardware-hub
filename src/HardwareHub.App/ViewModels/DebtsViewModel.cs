using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HardwareHub.App.Helpers;
using HardwareHub.App.Services;
using HardwareHub.Application.Debts;
using HardwareHub.Application.Documents;
using HardwareHub.Contracts;
using HardwareHub.Domain.Common;

namespace HardwareHub.App.ViewModels;

/// <summary>Thu nợ khách tại quầy và in phiếu thu. Sao kê, xóa nợ và nợ nhà cung cấp nằm trên web quản trị.</summary>
public sealed partial class DebtsViewModel(HardwareHubClient api, PrintService printer) : ViewModelBase
{
    private readonly RetryKey _receiptKey = new();

    public ObservableCollection<DebtorDto> Debtors { get; } = [];
    public ObservableCollection<OpenDebtItemDto> OpenItems { get; } = [];

    [ObservableProperty] public partial string SearchText { get; set; } = "";
    [ObservableProperty] public partial bool OnlyWithDebt { get; set; } = true;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelection))]
    public partial DebtorDto? Selected { get; set; }

    [ObservableProperty] public partial double Amount { get; set; }
    [ObservableProperty] public partial bool ByTransfer { get; set; }
    [ObservableProperty] public partial string Note { get; set; } = "";
    [ObservableProperty] public partial bool PrintSlip { get; set; } = true;
    [ObservableProperty] public partial string TotalText { get; set; } = "";

    public bool HasSelection => Selected is not null;

    public override string? UnfinishedWork =>
        Selected is not null && (Amount > 0 || !string.IsNullOrWhiteSpace(Note)) ? "Thu nợ: đang nhập khoản thu chưa lưu" : base.UnfinishedWork;

    partial void OnSearchTextChanged(string value) => LoadCommand.Execute(null);
    partial void OnOnlyWithDebtChanged(bool value) => LoadCommand.Execute(null);
    partial void OnSelectedChanged(DebtorDto? value) => _ = RunAsync(LoadItemsAsync);

    [RelayCommand]
    private Task LoadAsync() => RunAsync(async () =>
    {
        var keep = Selected?.PartyId;
        var (text, onlyWithDebt) = (SearchText, OnlyWithDebt);
        var list = await api.GetDebtorsAsync(text, onlyWithDebt);
        if (text != SearchText || onlyWithDebt != OnlyWithDebt) return; // đã gõ tiếp, danh sách này cũ rồi
        Debtors.Clear();
        foreach (var d in list) Debtors.Add(d);
        TotalText = $"{list.Count} khách, tổng nợ {Format.Money(list.Sum(d => d.Outstanding))}, quá hạn {Format.Money(list.Sum(d => d.Overdue))}";
        Selected = Debtors.FirstOrDefault(d => d.PartyId == keep);
    });

    private async Task LoadItemsAsync()
    {
        Amount = 0;
        OpenItems.Clear();
        if (Selected is not { } d) return;
        var items = await api.GetOpenDebtItemsAsync(d.PartyId);
        if (Selected != d) return; // đã chọn khách khác trong lúc chờ
        OpenItems.Clear();
        foreach (var i in items) OpenItems.Add(i);
    }

    [RelayCommand]
    private void FillAll() => Amount = Selected?.Outstanding ?? 0;

    [RelayCommand]
    private Task PayAsync() => RunAsync(async () =>
    {
        if (Selected is not { } d) return;
        var method = ByTransfer ? PaymentMethod.BankTransfer : PaymentMethod.Cash;
        var note = string.IsNullOrWhiteSpace(Note) ? null : Note.Trim();
        var result = await _receiptKey.SendAsync(key => api.CollectDebtAsync(new CollectDebtRequest(d.PartyId, (long)Amount, method, note), key));

        var info = $"Đã lập phiếu {result.Number}: " + string.Join(", ", result.Allocations.Select(a => $"{a.DocumentNumber} {Format.Money(a.Amount)}"))
                 + (result.Unallocated > 0 ? $"; trả dư {Format.Money(result.Unallocated)} giữ làm tiền trả trước" : "");
        Note = "";
        Amount = 0;
        InfoMessage = info;
        // Tiền đã ghi ở máy chủ nên in lỗi thì chỉ báo, không để thu ngân tưởng chưa thu mà thu lần nữa
        string? printError = null;
        if (PrintSlip)
        {
            try
            {
                var slip = await api.GetDebtReceiptAsync(result.PaymentId);
                await printer.PrintAsync(new DebtPaymentPrint(slip), PaperSize.K80, slip.Number);
            }
            catch (Exception ex) when (ex is not SessionExpiredException)
            {
                Serilog.Log.Error(ex, "Không in được phiếu thu {Number}", result.Number);
                printError = "Đã thu tiền nhưng in phiếu lỗi: " + ex.Message;
            }
        }
        await LoadAsync();
        InfoMessage = info;
        ErrorMessage = printError ?? ErrorMessage;
    });
}
