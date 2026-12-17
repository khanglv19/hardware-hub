using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HardwareHub.App.Helpers;
using HardwareHub.App.Services;
using HardwareHub.Application.Documents;
using HardwareHub.Application.Sales;
using HardwareHub.Domain.Sales;

namespace HardwareHub.App.ViewModels;

public sealed partial class InvoicesViewModel(IUseCases useCases, PrintService printer) : ViewModelBase
{
    public ObservableCollection<InvoiceListItem> Items { get; } = [];

    [ObservableProperty] public partial DateTimeOffset From { get; set; } = new(DateTime.Today);
    [ObservableProperty] public partial DateTimeOffset To { get; set; } = new(DateTime.Today);
    [ObservableProperty] public partial string NumberText { get; set; } = "";
    [ObservableProperty] public partial string Summary { get; set; } = "";
    [ObservableProperty] public partial InvoiceListItem? Selected { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasDetail), nameof(CanCancel))]
    public partial InvoiceDetailDto? Detail { get; set; }

    public bool HasDetail => Detail is not null;
    public bool CanCancel => Detail?.Status == SalesInvoiceStatus.Completed;

    partial void OnSelectedChanged(InvoiceListItem? value) => _ = LoadDetailAsync(value);

    private async Task LoadDetailAsync(InvoiceListItem? item) =>
        Detail = item is null ? null : await useCases.QueryAsync(new GetInvoiceQuery(item.Id));

    [RelayCommand]
    private Task SearchAsync() => RunAsync(async () =>
    {
        var list = await useCases.QueryAsync(new SearchInvoicesQuery(DateOnly.FromDateTime(From.Date), DateOnly.FromDateTime(To.Date),
            null, string.IsNullOrWhiteSpace(NumberText) ? null : NumberText));
        Items.Clear();
        foreach (var i in list) Items.Add(i);
        var done = list.Where(i => i.Status == SalesInvoiceStatus.Completed).ToList();
        Summary = $"{done.Count} hóa đơn · doanh số {Format.Money(done.Sum(i => i.Total))} · thu {Format.Money(done.Sum(i => i.Paid))} · ghi nợ {Format.Money(done.Sum(i => i.Debt))}"
                + (list.Count > done.Count ? $" · {list.Count - done.Count} đã hủy" : "");
    });

    [RelayCommand]
    private Task PrintK80Async() => Detail is { } d ? RunAsync(() => printer.PrintInvoiceAsync(d.Id, PaperSize.K80)) : Task.CompletedTask;

    [RelayCommand]
    private Task PrintA5Async() => Detail is { } d ? RunAsync(() => printer.PrintInvoiceAsync(d.Id, PaperSize.A5)) : Task.CompletedTask;

    [RelayCommand]
    private Task PdfAsync() => Detail is { } d ? RunAsync(() => printer.SaveInvoicePdfAsync(d.Id, PaperSize.A5)) : Task.CompletedTask;

    [RelayCommand]
    private Task CancelAsync() => RunWithApprovalAsync(async approval =>
    {
        if (Detail is not { } d) return;
        var reason = await Dialogs.AskTextAsync("Hủy hóa đơn " + d.Number, "Lý do hủy (hàng sẽ được trả lại kho, nợ và tiền được hoàn lại):");
        if (string.IsNullOrWhiteSpace(reason)) return;
        await useCases.SendAsync(new CancelInvoiceCommand(d.Id, reason, approval));
        var id = d.Id;
        await SearchAsync();
        Selected = Items.FirstOrDefault(i => i.Id == id);
        InfoMessage = $"Đã hủy hóa đơn {d.Number}.";
    });
}
