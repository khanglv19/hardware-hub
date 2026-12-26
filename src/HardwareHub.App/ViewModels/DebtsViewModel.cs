using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HardwareHub.App.Helpers;
using HardwareHub.App.Services;
using HardwareHub.Application.Debts;
using HardwareHub.Application.Documents;
using HardwareHub.Contracts;
using HardwareHub.Domain.Common;
using HardwareHub.Domain.Debts;

namespace HardwareHub.App.ViewModels;

/// <summary>Thu nợ khách đi qua máy chủ; trả nhà cung cấp, đối chiếu và xóa nợ là việc quản trị, sẽ chuyển lên web.</summary>
public sealed partial class DebtsViewModel(IUseCases useCases, HardwareHubClient api, PrintService printer) : ViewModelBase
{
    private readonly RetryKey _receiptKey = new();

    public ObservableCollection<DebtorDto> Debtors { get; } = [];
    public ObservableCollection<OpenDebtItemDto> OpenItems { get; } = [];
    public ObservableCollection<StatementLineDto> StatementLines { get; } = [];

    /// <summary>false = khách nợ cửa hàng (phải thu), true = cửa hàng nợ NCC (phải trả).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PayButtonText), nameof(IsCustomerMode))]
    public partial bool SupplierMode { get; set; }

    [ObservableProperty] public partial string SearchText { get; set; } = "";
    [ObservableProperty] public partial bool OnlyWithDebt { get; set; } = true;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelection))]
    public partial DebtorDto? Selected { get; set; }

    [ObservableProperty] public partial double Amount { get; set; }
    [ObservableProperty] public partial bool ByTransfer { get; set; }
    [ObservableProperty] public partial string Note { get; set; } = "";
    [ObservableProperty] public partial bool PrintSlip { get; set; } = true;
    [ObservableProperty] public partial DateTimeOffset StatementFrom { get; set; } = new(new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1));
    [ObservableProperty] public partial DateTimeOffset StatementTo { get; set; } = new(DateTime.Today);
    [ObservableProperty] public partial string StatementSummary { get; set; } = "";
    [ObservableProperty] public partial string TotalText { get; set; } = "";

    public bool HasSelection => Selected is not null;

    public override string? UnfinishedWork =>
        Selected is not null && (Amount > 0 || !string.IsNullOrWhiteSpace(Note))
            ? $"Công nợ: đang nhập khoản {(SupplierMode ? "trả nhà cung cấp" : "thu nợ")} chưa lưu" : base.UnfinishedWork;
    public bool IsCustomerMode => !SupplierMode;
    public string PayButtonText => SupplierMode ? "Trả tiền nhà cung cấp" : "Thu nợ";
    private PartyType Type => SupplierMode ? PartyType.Supplier : PartyType.Customer;

    partial void OnSupplierModeChanged(bool value) { Selected = null; LoadCommand.Execute(null); }
    partial void OnSearchTextChanged(string value) => LoadCommand.Execute(null);
    partial void OnOnlyWithDebtChanged(bool value) => LoadCommand.Execute(null);
    partial void OnSelectedChanged(DebtorDto? value) => _ = LoadDetailAsync();

    [RelayCommand]
    private Task LoadAsync() => RunAsync(async () =>
    {
        var keep = Selected?.PartyId;
        var list = SupplierMode
            ? await useCases.QueryAsync(new GetDebtorsQuery(Type, SearchText, OnlyWithDebt))
            : await api.GetDebtorsAsync(SearchText, OnlyWithDebt);
        Debtors.Clear();
        foreach (var d in list) Debtors.Add(d);
        TotalText = $"{list.Count} đối tượng · tổng {(SupplierMode ? "phải trả" : "phải thu")} {Format.Money(list.Sum(d => d.Outstanding))}"
                  + (SupplierMode ? "" : $" · quá hạn {Format.Money(list.Sum(d => d.Overdue))}");
        Selected = Debtors.FirstOrDefault(d => d.PartyId == keep);
    });

    private async Task LoadDetailAsync()
    {
        OpenItems.Clear();
        StatementLines.Clear();
        StatementSummary = "";
        if (Selected is not { } d) return;
        var items = SupplierMode
            ? await useCases.QueryAsync(new GetOpenDebtItemsQuery(Type, d.PartyId))
            : await api.GetOpenDebtItemsAsync(d.PartyId);
        foreach (var i in items) OpenItems.Add(i);
        Amount = 0;
        await LoadStatementAsync();
    }

    private async Task<DebtStatementDto?> LoadStatementAsync()
    {
        if (Selected is not { } d) return null;
        var s = await useCases.QueryAsync(new GetDebtStatementQuery(Type, d.PartyId,
            DateOnly.FromDateTime(StatementFrom.Date), DateOnly.FromDateTime(StatementTo.Date)));
        StatementLines.Clear();
        foreach (var l in s.Lines) StatementLines.Add(l);
        StatementSummary = $"Đầu kỳ {Format.Money(s.OpeningBalance)} · phát sinh {Format.Money(s.Lines.Sum(l => l.Increase))} · đã trả {Format.Money(s.Lines.Sum(l => l.Decrease))} · cuối kỳ {Format.Money(s.ClosingBalance)}";
        return s;
    }

    [RelayCommand]
    private void FillAll() => Amount = Selected?.Outstanding ?? 0;

    [RelayCommand]
    private Task PayAsync() => RunAsync(async () =>
    {
        if (Selected is not { } d) return;
        var method = ByTransfer ? PaymentMethod.BankTransfer : PaymentMethod.Cash;
        var note = string.IsNullOrWhiteSpace(Note) ? null : Note.Trim();
        var result = SupplierMode
            ? await useCases.SendAsync(new PaySupplierCommand(d.PartyId, (long)Amount, method, null, note))
            : await _receiptKey.SendAsync(key => api.CollectDebtAsync(new CollectDebtRequest(d.PartyId, (long)Amount, method, note), key));

        InfoMessage = $"Đã lập phiếu {result.Number}: " + string.Join(", ", result.Allocations.Select(a => $"{a.DocumentNumber} {Format.Money(a.Amount)}"))
                    + (result.Unallocated > 0 ? $"; trả dư {Format.Money(result.Unallocated)} giữ làm tiền trả trước" : "");
        Note = "";
        if (PrintSlip)
        {
            var slip = SupplierMode ? await useCases.QueryAsync(new GetDebtPaymentQuery(result.PaymentId)) : await api.GetDebtReceiptAsync(result.PaymentId);
            if (slip is not null) await printer.PrintAsync(new DebtPaymentPrint(slip), PaperSize.K80, slip.Number);
        }
        var info = InfoMessage;
        await LoadAsync();
        InfoMessage = info;
    });

    [RelayCommand]
    private Task WriteOffAsync() => RunAsync(async () =>
    {
        if (Selected is not { } d || SupplierMode) return;
        var reason = await Dialogs.AskTextAsync("Xóa nợ lẻ", $"Xóa {Format.Money((long)Amount)} cho {d.Name}. Lý do:");
        if (string.IsNullOrWhiteSpace(reason)) return;
        var number = await useCases.SendAsync(new WriteOffCustomerDebtCommand(d.PartyId, (long)Amount, reason));
        await LoadAsync();
        InfoMessage = $"Đã xóa nợ, phiếu {number}.";
    });

    [RelayCommand]
    private Task RefreshStatementAsync() => RunAsync(async () => await LoadStatementAsync());

    [RelayCommand]
    private Task PrintStatementAsync() => RunAsync(async () =>
    {
        if (await LoadStatementAsync() is { } s) await printer.PrintAsync(new DebtStatementPrint(s), PaperSize.A4, $"doi-chieu-{s.PartyCode}");
    });

    [RelayCommand]
    private Task StatementPdfAsync() => RunAsync(async () =>
    {
        if (await LoadStatementAsync() is { } s)
            printer.SavePdf(new DebtStatementPrint(s), PaperSize.A4, $"doi-chieu-{s.PartyCode}-{s.To:yyyyMMdd}");
    });
}
