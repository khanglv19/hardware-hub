using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HardwareHub.App.Services;
using HardwareHub.Application.Documents;
using HardwareHub.Application.Sales;

namespace HardwareHub.App.ViewModels;

public sealed partial class QuotationsViewModel(IUseCases useCases, PrintService printer) : ViewModelBase
{
    public ObservableCollection<QuotationListItem> Items { get; } = [];

    [ObservableProperty] public partial DateTimeOffset From { get; set; } = new(DateTime.Today.AddDays(-30));
    [ObservableProperty] public partial DateTimeOffset To { get; set; } = new(DateTime.Today);
    [ObservableProperty] public partial string Text { get; set; } = "";
    [ObservableProperty] public partial QuotationListItem? Selected { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasDetail), nameof(IsActive))]
    public partial QuotationDetailDto? Detail { get; set; }

    public bool HasDetail => Detail is not null;
    public bool IsActive => Detail?.State is QuotationState.Open or QuotationState.Expired;

    async partial void OnSelectedChanged(QuotationListItem? value) =>
        await RunAsync(async () => Detail = value is null ? null : await useCases.QueryAsync(new GetQuotationQuery(value.Id)));

    [RelayCommand]
    private Task SearchAsync() => RunAsync(async () =>
    {
        var keep = Selected?.Id;
        Items.Clear();
        foreach (var q in await useCases.QueryAsync(new SearchQuotationsQuery(DateOnly.FromDateTime(From.Date), DateOnly.FromDateTime(To.Date),
                     string.IsNullOrWhiteSpace(Text) ? null : Text)))
            Items.Add(q);
        Selected = Items.FirstOrDefault(i => i.Id == keep);
    });

    [RelayCommand]
    private Task PdfAsync() => RunAsync(() =>
    {
        if (Detail is { } d) printer.SavePdf(new QuotationPrint(d), PaperSize.A4, d.Number);
        return Task.CompletedTask;
    });

    [RelayCommand]
    private Task PrintAsync() => RunAsync(async () =>
    {
        if (Detail is { } d) await printer.PrintAsync(new QuotationPrint(d), PaperSize.A4, d.Number);
    });

    [RelayCommand]
    private Task CancelAsync() => RunAsync(async () =>
    {
        if (Detail is not { } d || !await Dialogs.ConfirmAsync("Hủy báo giá", $"Hủy báo giá {d.Number}?", "Hủy báo giá")) return;
        await useCases.SendAsync(new CancelQuotationCommand(d.Id));
        Detail = await useCases.QueryAsync(new GetQuotationQuery(d.Id));
        await SearchAsync();
    });
}
