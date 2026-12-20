using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HardwareHub.App.Helpers;
using HardwareHub.App.Services;
using HardwareHub.Application.Catalog;
using HardwareHub.Application.Documents;
using HardwareHub.Application.Partners;
using HardwareHub.Application.Purchasing;
using HardwareHub.Domain.Common;

namespace HardwareHub.App.ViewModels;

public sealed partial class PurchaseLineViewModel : ObservableObject
{
    private readonly Action _changed;
    private readonly IUseCases _useCases;

    public PurchaseLineViewModel(ProductSearchItem product, IUseCases useCases, Action changed)
    {
        Product = product;
        _useCases = useCases;
        _changed = changed;
        SelectedUnit = product.Units.FirstOrDefault(u => u.IsBase) ?? product.Units[0];
    }

    public ProductSearchItem Product { get; }
    public IReadOnlyList<ProductUnitDto> Units => Product.Units;

    [ObservableProperty] public partial ProductUnitDto SelectedUnit { get; set; }
    [ObservableProperty] public partial double Quantity { get; set; } = 1;
    [ObservableProperty] public partial double UnitCost { get; set; }
    /// <summary>Số cân thực tế theo đơn vị gốc (thép cân thực tế lệch barem); 0 = theo barem.</summary>
    [ObservableProperty] public partial double ActualBaseQuantity { get; set; }

    public long Amount => (long)Math.Round(Quantity * UnitCost, MidpointRounding.AwayFromZero);
    public string AmountText => Format.Money(Amount);
    public string BaseText => SelectedUnit.IsBase ? "" : $"= {Format.Quantity((decimal)Quantity * SelectedUnit.Factor)} {Product.BaseUnit} theo barem";

    async partial void OnSelectedUnitChanged(ProductUnitDto value)
    {
        OnPropertyChanged(nameof(BaseText));
        var last = await _useCases.QueryAsync(new GetLastPurchaseCostQuery(value.Id));
        if (last is { } cost) UnitCost = cost;
    }

    partial void OnQuantityChanged(double value) { Notify(); OnPropertyChanged(nameof(BaseText)); }
    partial void OnUnitCostChanged(double value) => Notify();

    private void Notify()
    {
        OnPropertyChanged(nameof(Amount));
        OnPropertyChanged(nameof(AmountText));
        _changed();
    }

    public ReceiveLine ToCommand() => new(Product.Id, SelectedUnit.Id, (decimal)Quantity, (long)UnitCost,
        ActualBaseQuantity > 0 ? (decimal)ActualBaseQuantity : null);
}

public sealed partial class PurchasingViewModel(IUseCases useCases, PrintService printer) : ViewModelBase
{
    public ObservableCollection<SupplierDto> Suppliers { get; } = [];
    public ObservableCollection<ProductSearchItem> ProductSuggestions { get; } = [];
    public ObservableCollection<PurchaseLineViewModel> Lines { get; } = [];

    public override string? UnfinishedWork =>
        Lines.Count > 0 ? $"Nhập hàng: phiếu nhập có {Lines.Count} dòng chưa lưu" : base.UnfinishedWork;
    public ObservableCollection<PurchaseListItem> History { get; } = [];

    [ObservableProperty] public partial SupplierDto? Supplier { get; set; }
    [ObservableProperty] public partial string ProductSearchText { get; set; } = "";
    [ObservableProperty] public partial string SupplierReference { get; set; } = "";
    [ObservableProperty] public partial double FreightCost { get; set; }
    [ObservableProperty] public partial double PaidAmount { get; set; }
    [ObservableProperty] public partial bool PayByTransfer { get; set; }
    [ObservableProperty] public partial bool PrintAfterSave { get; set; }

    public string GoodsTotalText => Format.Money(GoodsTotal);
    public string TotalText => Format.Money(GoodsTotal + (long)FreightCost);
    public string PayableText => Format.Money(Math.Max(0, GoodsTotal + (long)FreightCost - (long)PaidAmount));
    private long GoodsTotal => Lines.Sum(l => l.Amount);

    partial void OnFreightCostChanged(double value) => Recalculate();
    partial void OnPaidAmountChanged(double value) => Recalculate();

    private void Recalculate()
    {
        OnPropertyChanged(nameof(GoodsTotalText));
        OnPropertyChanged(nameof(TotalText));
        OnPropertyChanged(nameof(PayableText));
    }

    [RelayCommand]
    private Task LoadAsync() => RunAsync(async () =>
    {
        var keep = Supplier?.Id;
        Suppliers.Clear();
        foreach (var s in await useCases.QueryAsync(new SearchSuppliersQuery("", false, 500))) Suppliers.Add(s);
        Supplier = Suppliers.FirstOrDefault(s => s.Id == keep);
        await LoadHistoryAsync();
    });

    private async Task LoadHistoryAsync()
    {
        var today = DateOnly.FromDateTime(DateTime.Now);
        History.Clear();
        foreach (var r in await useCases.QueryAsync(new SearchPurchasesQuery(today.AddDays(-60), today, null, 200))) History.Add(r);
    }

    public async Task SuggestProductsAsync(string text)
    {
        ProductSuggestions.Clear();
        if (string.IsNullOrWhiteSpace(text)) return;
        foreach (var p in await useCases.QueryAsync(new SearchProductsQuery(text, Take: 15))) ProductSuggestions.Add(p);
    }

    [RelayCommand]
    private Task AddProductAsync(ProductSearchItem? chosen) => RunAsync(async () =>
    {
        var product = chosen ?? (await useCases.QueryAsync(new SearchProductsQuery(ProductSearchText, Take: 1))).FirstOrDefault();
        if (product is null) { ErrorMessage = $"Không tìm thấy hàng \"{ProductSearchText}\"."; return; }
        Lines.Add(new PurchaseLineViewModel(product, useCases, Recalculate));
        ProductSearchText = "";
        ProductSuggestions.Clear();
        Recalculate();
    });

    [RelayCommand]
    private void RemoveLine(PurchaseLineViewModel line)
    {
        Lines.Remove(line);
        Recalculate();
    }

    [RelayCommand]
    private void PayAll() => PaidAmount = GoodsTotal + (long)FreightCost;

    [RelayCommand]
    private Task SaveAsync() => RunAsync(async () =>
    {
        if (Supplier is null) { ErrorMessage = "Chọn nhà cung cấp."; return; }
        var result = await useCases.SendAsync(new ReceiveGoodsCommand(Supplier.Id, Lines.Select(l => l.ToCommand()).ToList(),
            (long)FreightCost, (long)PaidAmount, PaidAmount > 0 ? (PayByTransfer ? PaymentMethod.BankTransfer : PaymentMethod.Cash) : null,
            string.IsNullOrWhiteSpace(SupplierReference) ? null : SupplierReference.Trim()));

        Lines.Clear();
        FreightCost = PaidAmount = 0;
        SupplierReference = "";
        Recalculate();
        await LoadAsync();
        InfoMessage = $"Đã nhập kho phiếu {result.Number}: tổng {Format.Money(result.Total)}, còn nợ NCC {Format.Money(result.Payable)}.";
        if (PrintAfterSave) await PrintAsync(result.ReceiptId);
    });

    private async Task PrintAsync(Guid id)
    {
        var detail = await useCases.QueryAsync(new GetPurchaseQuery(id));
        if (detail is not null) await printer.PrintAsync(new PurchasePrint(detail), PaperSize.A5, detail.Number ?? "phieu-nhap");
    }

    [RelayCommand]
    private Task ReprintAsync(PurchaseListItem item) => RunAsync(() => PrintAsync(item.Id));

    [RelayCommand]
    private Task PdfAsync(PurchaseListItem item) => RunAsync(async () =>
    {
        var detail = await useCases.QueryAsync(new GetPurchaseQuery(item.Id));
        if (detail is not null) printer.SavePdf(new PurchasePrint(detail), PaperSize.A4, detail.Number ?? "phieu-nhap");
    });
}
