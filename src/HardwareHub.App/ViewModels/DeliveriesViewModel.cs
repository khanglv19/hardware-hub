using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HardwareHub.App.Services;
using HardwareHub.Application.Documents;
using HardwareHub.Application.Sales;
using HardwareHub.Domain.Sales;

namespace HardwareHub.App.ViewModels;

/// <summary>Một dòng nhập số lượng: số giao của đợt mới, hoặc số khách thực nhận.</summary>
public sealed partial class DeliveryQtyLine(Guid id, string productName, string unitName, decimal max, decimal quantity) : ObservableObject
{
    public Guid Id { get; } = id;
    public string ProductName { get; } = productName;
    public string UnitName { get; } = unitName;
    public double Max { get; } = (double)max;
    public decimal Remaining { get; } = max;
    [ObservableProperty] public partial double Quantity { get; set; } = (double)quantity;
}

public sealed record DeliveryStatusOption(string Name, DeliveryStatus? Status);

public sealed partial class DeliveriesViewModel(IUseCases useCases, PrintService printer) : ViewModelBase
{
    // ---------- Phiếu giao ----------
    public ObservableCollection<DeliveryListItem> Notes { get; } = [];
    public ObservableCollection<DeliveryQtyLine> ConfirmLines { get; } = [];
    public DeliveryStatusOption[] StatusOptions { get; } =
    [
        new("Tất cả", null), new("Đang soạn", DeliveryStatus.Planned), new("Đang giao", DeliveryStatus.Dispatched),
        new("Đã giao", DeliveryStatus.Delivered), new("Đã hủy", DeliveryStatus.Cancelled),
    ];

    [ObservableProperty] public partial DeliveryStatusOption? StatusFilter { get; set; }
    [ObservableProperty] public partial DateTimeOffset From { get; set; } = new(DateTime.Today.AddDays(-7));
    [ObservableProperty] public partial DateTimeOffset To { get; set; } = new(DateTime.Today);
    [ObservableProperty] public partial string Text { get; set; } = "";
    [ObservableProperty] public partial DeliveryListItem? SelectedNote { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNote), nameof(IsPlanned), nameof(IsDispatched), nameof(IsOpen))]
    public partial DeliveryDetailDto? Note { get; set; }

    [ObservableProperty] public partial string EditDriver { get; set; } = "";
    [ObservableProperty] public partial string EditVehicle { get; set; } = "";
    [ObservableProperty] public partial string EditAddress { get; set; } = "";
    [ObservableProperty] public partial double Collected { get; set; }

    public bool HasNote => Note is not null;
    public bool IsPlanned => Note?.Status == DeliveryStatus.Planned;
    public bool IsDispatched => Note?.Status == DeliveryStatus.Dispatched;
    public bool IsOpen => IsPlanned || IsDispatched;

    async partial void OnSelectedNoteChanged(DeliveryListItem? value) => await RunAsync(() => LoadNoteAsync(value?.Id));
    async partial void OnStatusFilterChanged(DeliveryStatusOption? value) => await SearchAsync();

    protected override string ScreenName => "Giao hàng";
    protected override string? FormState => State(EditDriver, EditVehicle, EditAddress, Collected, ConfirmLines.Select(l => l.Quantity),
        PlanAddress, PlanReceiver, PlanPhone, PlanDriver, PlanVehicle, PlanDate?.Date, PlanCod, PlanLines.Select(l => l.Quantity));

    private async Task LoadNoteAsync(Guid? id)
    {
        await LoadNoteCoreAsync(id);
        MarkClean();
    }

    private async Task LoadNoteCoreAsync(Guid? id)
    {
        Note = id is { } x ? await useCases.QueryAsync(new GetDeliveryQuery(x)) : null;
        ConfirmLines.Clear();
        if (Note is not { } n) return;
        EditDriver = n.DriverName ?? "";
        EditVehicle = n.Vehicle ?? "";
        EditAddress = n.Address;
        Collected = n.Status == DeliveryStatus.Delivered ? n.CollectedAmount : n.CodAmount;
        foreach (var l in n.Lines) ConfirmLines.Add(new DeliveryQtyLine(l.Id, l.ProductName, l.UnitName, l.Quantity, l.DeliveredQuantity ?? l.Quantity));
    }

    [RelayCommand]
    private Task SearchAsync() => RunAsync(async () =>
    {
        var keep = SelectedNote?.Id;
        Notes.Clear();
        foreach (var n in await useCases.QueryAsync(new SearchDeliveriesQuery(DateOnly.FromDateTime(From.Date), DateOnly.FromDateTime(To.Date),
                     string.IsNullOrWhiteSpace(Text) ? null : Text, StatusFilter?.Status)))
            Notes.Add(n);
        SelectedNote = Notes.FirstOrDefault(n => n.Id == keep);
        Awaiting.Clear();
        foreach (var a in await useCases.QueryAsync(new ListAwaitingDeliveryQuery())) Awaiting.Add(a);
    });

    private DeliveryDetails CurrentDetails(DeliveryDetailDto n) =>
        new(EditAddress, n.ReceiverName, n.ReceiverPhone, n.ScheduledAt, Blank(EditVehicle), Blank(EditDriver), n.Note);

    [RelayCommand]
    private Task SaveDetailsAsync() => RunAsync(async () =>
    {
        if (Note is not { } n) return;
        await useCases.SendAsync(new UpdateDeliveryCommand(n.Id, CurrentDetails(n)));
        InfoMessage = $"Đã lưu {n.Number}.";
        await SearchAsync();
    });

    [RelayCommand]
    private Task DispatchAsync() => RunAsync(async () =>
    {
        if (Note is not { } n) return;
        await useCases.SendAsync(new UpdateDeliveryCommand(n.Id, CurrentDetails(n)));
        await useCases.SendAsync(new DispatchDeliveryCommand(n.Id));
        InfoMessage = $"{n.Number} đang giao, đã trừ kho.";
        await LoadNoteAsync(n.Id);
        await PrintCoreAsync();
        await SearchAsync();
    });

    [RelayCommand]
    private Task ConfirmAsync() => RunAsync(async () =>
    {
        if (Note is not { } n) return;
        await useCases.SendAsync(new ConfirmDeliveryCommand(n.Id,
            ConfirmLines.Select(l => new DeliveryLineInput(l.Id, double.IsNaN(l.Quantity) ? 0 : (decimal)l.Quantity)).ToList(), (long)Collected));
        var shortfall = ConfirmLines.Any(l => l.Quantity < l.Max);
        InfoMessage = $"{n.Number} đã giao" + (Collected > 0 ? $", thu hộ {Helpers.Format.Money((long)Collected)} vào ca" : "") +
                      (shortfall ? ". Phần chưa giao đã nhập lại kho và còn chờ giao." : ".");
        await LoadNoteAsync(n.Id);
        await SearchAsync();
    });

    [RelayCommand]
    private Task CancelNoteAsync() => RunAsync(async () =>
    {
        if (Note is not { } n || !await Dialogs.ConfirmAsync("Hủy phiếu giao", $"Hủy {n.Number}? Hàng trở lại danh sách chờ giao.", "Hủy phiếu")) return;
        await useCases.SendAsync(new CancelDeliveryCommand(n.Id));
        await LoadNoteAsync(n.Id);
        await SearchAsync();
    });

    [RelayCommand]
    private Task PrintAsync() => RunAsync(PrintCoreAsync);

    private async Task PrintCoreAsync()
    {
        if (Note is { } n) await printer.PrintAsync(new DeliveryPrint(n), PaperSize.A5, n.Number);
    }

    [RelayCommand]
    private Task PdfAsync() => RunAsync(() =>
    {
        if (Note is { } n) printer.SavePdf(new DeliveryPrint(n), PaperSize.A5, n.Number);
        return Task.CompletedTask;
    });

    // ---------- Chờ giao: lập phiếu cho từng đợt ----------
    public ObservableCollection<AwaitingDeliveryItem> Awaiting { get; } = [];
    public ObservableCollection<DeliveryQtyLine> PlanLines { get; } = [];

    [ObservableProperty] public partial AwaitingDeliveryItem? SelectedAwaiting { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPlan))]
    public partial DeliverableInvoiceDto? Plan { get; set; }

    [ObservableProperty] public partial string PlanAddress { get; set; } = "";
    [ObservableProperty] public partial string PlanReceiver { get; set; } = "";
    [ObservableProperty] public partial string PlanPhone { get; set; } = "";
    [ObservableProperty] public partial string PlanDriver { get; set; } = "";
    [ObservableProperty] public partial string PlanVehicle { get; set; } = "";
    [ObservableProperty] public partial DateTimeOffset? PlanDate { get; set; }
    [ObservableProperty] public partial double PlanCod { get; set; }

    public bool HasPlan => Plan is not null;

    async partial void OnSelectedAwaitingChanged(AwaitingDeliveryItem? value) => await RunAsync(() => LoadPlanAsync(value?.InvoiceId));

    /// <summary>Mở từ màn hình khác (hóa đơn vừa bán).</summary>
    public Task OpenInvoiceAsync(Guid invoiceId) => RunAsync(() => LoadPlanAsync(invoiceId));

    private async Task LoadPlanAsync(Guid? invoiceId)
    {
        await LoadPlanCoreAsync(invoiceId);
        MarkClean();
    }

    private async Task LoadPlanCoreAsync(Guid? invoiceId)
    {
        Plan = invoiceId is { } id ? await useCases.QueryAsync(new GetDeliverableInvoiceQuery(id)) : null;
        PlanLines.Clear();
        if (Plan is not { } p) return;
        PlanAddress = p.DefaultAddress ?? "";
        PlanReceiver = p.ReceiverName ?? "";
        PlanPhone = p.Phone ?? "";
        PlanCod = p.IsWalkIn ? Math.Max(0, p.Debt - p.CodPlanned) : 0;
        foreach (var l in p.Lines.Where(l => l.Remaining > 0))
            PlanLines.Add(new DeliveryQtyLine(l.InvoiceLineId, l.ProductName, l.UnitName, l.Remaining, l.Remaining));
    }

    [RelayCommand]
    private Task PlanDeliveryAsync() => RunAsync(async () =>
    {
        if (Plan is not { } p) return;
        var planned = await useCases.SendAsync(new PlanDeliveryCommand(p.InvoiceId,
            PlanLines.Select(l => new DeliveryLineInput(l.Id, double.IsNaN(l.Quantity) ? 0 : (decimal)l.Quantity)).ToList(),
            new DeliveryDetails(PlanAddress, Blank(PlanReceiver), Blank(PlanPhone), PlanDate?.Date, Blank(PlanVehicle), Blank(PlanDriver)),
            (long)PlanCod));
        InfoMessage = $"Đã lập {planned.Number} cho {p.InvoiceNumber}.";
        await LoadPlanAsync(p.InvoiceId);
        await SearchAsync();
    });

    private static string? Blank(string s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}
