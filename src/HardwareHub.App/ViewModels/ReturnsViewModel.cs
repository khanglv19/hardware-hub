using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HardwareHub.App.Helpers;
using HardwareHub.App.Services;
using HardwareHub.Application.Catalog;
using HardwareHub.Application.Partners;
using HardwareHub.Application.Sales;
using HardwareHub.Domain.Sales;

namespace HardwareHub.App.ViewModels;

/// <summary>Một dòng hóa đơn gốc: nhập số trả, tách phần hỏng không nhập kho.</summary>
public sealed partial class ReturnLineViewModel(ReturnableLineDto line, Action changed) : ObservableObject
{
    public ReturnableLineDto Line { get; } = line;
    public string SoldText => $"Mua {Format.Quantity(Line.Sold)} {Line.UnitName}"
        + (Line.Delivered is { } d ? $", đã giao {Format.Quantity(d)}" : "")
        + (Line.Returned > 0 ? $", đã trả {Format.Quantity(Line.Returned)}" : "");
    public string PriceText => Format.Money((long)Math.Round(Line.RefundUnitPrice));
    public bool CanReturn => Line.Remaining > 0;

    [ObservableProperty] public partial double Quantity { get; set; }
    /// <summary>Trong số trả, bao nhiêu là hàng hỏng/đã cắt (không nhập lại kho).</summary>
    [ObservableProperty] public partial double Damaged { get; set; }

    public long Amount => (long)Math.Round((decimal)Quantity * Line.RefundUnitPrice);
    public string AmountText => Amount > 0 ? Format.Money(Amount) : "";

    partial void OnQuantityChanged(double value)
    {
        if (value > (double)Line.Remaining) Quantity = (double)Line.Remaining;
        if (Damaged > Quantity) Damaged = Quantity;
        OnPropertyChanged(nameof(Amount));
        OnPropertyChanged(nameof(AmountText));
        changed();
    }

    partial void OnDamagedChanged(double value)
    {
        if (value > Quantity) Damaged = Quantity;
    }

    [RelayCommand]
    private void ReturnAll() => Quantity = (double)Line.Remaining;

    public IEnumerable<ReturnLineRequest> ToRequests()
    {
        var good = (decimal)(Quantity - Damaged);
        if (good > 0) yield return new ReturnLineRequest(Line.InvoiceLineId, good, Restock: true);
        if (Damaged > 0) yield return new ReturnLineRequest(Line.InvoiceLineId, (decimal)Damaged, Restock: false);
    }
}

/// <summary>Dòng trả không có hóa đơn, hoặc trả nhà cung cấp: chọn hàng, đơn vị, số lượng, giá.</summary>
public sealed partial class FreeReturnLineViewModel : ObservableObject
{
    private readonly Action _changed;

    public FreeReturnLineViewModel(ProductSearchItem product, Action changed)
    {
        Product = product;
        _changed = changed;
        SelectedUnit = product.Units.FirstOrDefault(u => u.IsBase) ?? product.Units[0];
    }

    public ProductSearchItem Product { get; }
    public IReadOnlyList<ProductUnitDto> Units => Product.Units;

    [ObservableProperty] public partial ProductUnitDto SelectedUnit { get; set; }
    [ObservableProperty] public partial double Quantity { get; set; } = 1;
    [ObservableProperty] public partial double UnitPrice { get; set; }
    [ObservableProperty] public partial bool Restock { get; set; } = true;

    public long Amount => (long)Math.Round(Quantity * UnitPrice, MidpointRounding.AwayFromZero);
    public string AmountText => Format.Money(Amount);

    partial void OnQuantityChanged(double value) => Notify();
    partial void OnUnitPriceChanged(double value) => Notify();

    private void Notify()
    {
        OnPropertyChanged(nameof(Amount));
        OnPropertyChanged(nameof(AmountText));
        _changed();
    }
}

public sealed partial class ReturnsViewModel(IUseCases useCases) : ViewModelBase
{
    public ObservableCollection<ReturnLineViewModel> Lines { get; } = [];
    public ObservableCollection<FreeReturnLineViewModel> FreeLines { get; } = [];
    public ObservableCollection<FreeReturnLineViewModel> SupplierLines { get; } = [];

    public override string? UnfinishedWork =>
        Lines.Any(l => l.Quantity > 0) || FreeLines.Count > 0 || SupplierLines.Count > 0 ? "Trả hàng: phiếu trả hàng chưa lưu" : base.UnfinishedWork;
    public ObservableCollection<ProductSearchItem> ProductSuggestions { get; } = [];
    public ObservableCollection<CustomerDto> Customers { get; } = [];
    public ObservableCollection<SupplierDto> Suppliers { get; } = [];
    public ObservableCollection<ReturnListItem> History { get; } = [];

    // Khách trả theo hóa đơn
    [ObservableProperty] public partial string InvoiceNumber { get; set; } = "";
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasInvoice), nameof(InvoiceSummary), nameof(CanCreditDebt))]
    public partial ReturnableInvoiceDto? Invoice { get; set; }
    [ObservableProperty] public partial double Fee { get; set; }
    [ObservableProperty] public partial int RefundIndex { get; set; }
    [ObservableProperty] public partial string Reason { get; set; } = "";
    [ObservableProperty] public partial bool WithoutInvoice { get; set; }
    [ObservableProperty] public partial CustomerDto? Customer { get; set; }
    [ObservableProperty] public partial string ProductSearchText { get; set; } = "";

    // Trả NCC
    [ObservableProperty] public partial SupplierDto? Supplier { get; set; }
    [ObservableProperty] public partial int SupplierRefundIndex { get; set; }
    [ObservableProperty] public partial string SupplierReason { get; set; } = "";
    [ObservableProperty] public partial string SupplierProductText { get; set; } = "";

    public bool HasInvoice => Invoice is not null;
    public bool CanCreditDebt => Invoice is { IsWalkIn: false } || (WithoutInvoice && Customer is { IsWalkIn: false });
    public string InvoiceSummary => Invoice is { } i
        ? $"{i.Number} · {Format.DateTime(i.CompletedAt)} · {i.CustomerName}" + (i.IsWalkIn ? "" : $" · đang nợ {Format.Money(i.CustomerDebt)}")
        : "";

    public string GoodsText => Format.Money(Goods);
    public string RefundText => Format.Money(Math.Max(0, Goods - (long)Fee));
    public string SupplierTotalText => Format.Money(SupplierLines.Sum(l => l.Amount));
    private long Goods => WithoutInvoice ? FreeLines.Sum(l => l.Amount) : Lines.Sum(l => l.Amount);

    public static string[] RefundOptions { get; } = ["Tiền mặt", "Chuyển khoản", "Trừ vào công nợ"];
    public static string[] SupplierRefundOptions { get; } = ["Trừ vào nợ phải trả NCC", "NCC trả tiền mặt", "NCC chuyển khoản"];

    partial void OnFeeChanged(double value) => Recalculate();
    partial void OnWithoutInvoiceChanged(bool value)
    {
        Invoice = null;
        Lines.Clear();
        OnPropertyChanged(nameof(CanCreditDebt));
        Recalculate();
    }
    partial void OnCustomerChanged(CustomerDto? value) => OnPropertyChanged(nameof(CanCreditDebt));

    private void Recalculate()
    {
        OnPropertyChanged(nameof(GoodsText));
        OnPropertyChanged(nameof(RefundText));
        OnPropertyChanged(nameof(SupplierTotalText));
    }

    [RelayCommand]
    private Task LoadAsync() => RunAsync(async () =>
    {
        Customers.Clear();
        foreach (var c in await useCases.QueryAsync(new SearchCustomersQuery("", false, 500))) Customers.Add(c);
        Suppliers.Clear();
        foreach (var s in await useCases.QueryAsync(new SearchSuppliersQuery("", false, 500))) Suppliers.Add(s);
        await LoadHistoryAsync();
    });

    private async Task LoadHistoryAsync()
    {
        var today = DateOnly.FromDateTime(DateTime.Now);
        History.Clear();
        foreach (var r in await useCases.QueryAsync(new SearchReturnsQuery(today.AddDays(-60), today))) History.Add(r);
    }

    [RelayCommand]
    private Task FindInvoiceAsync() => RunAsync(async () =>
    {
        var today = DateOnly.FromDateTime(DateTime.Now);
        var text = InvoiceNumber.Trim();
        if (text.Length == 0) { ErrorMessage = "Nhập số hóa đơn (ví dụ 20261220.0012, hoặc 12 cho hóa đơn hôm nay)."; return; }
        // Gõ số thứ tự ngắn = hóa đơn hôm nay
        if (text.Length <= 4 && text.All(char.IsDigit)) text = $"{today:yyyyMMdd}.{int.Parse(text):0000}";
        var found = (await useCases.QueryAsync(new SearchInvoicesQuery(today.AddYears(-2), today, null, text, 5)))
            .FirstOrDefault(i => i.Status == SalesInvoiceStatus.Completed);
        if (found is null) { ErrorMessage = $"Không tìm thấy hóa đơn đã hoàn tất số {text}."; return; }
        await OpenInvoiceAsync(found.Id);
    });

    public Task OpenInvoiceAsync(Guid invoiceId) => RunAsync(async () =>
    {
        WithoutInvoice = false;
        Invoice = await useCases.QueryAsync(new GetReturnableInvoiceQuery(invoiceId));
        InvoiceNumber = Invoice.Number;
        Lines.Clear();
        foreach (var l in Invoice.Lines) Lines.Add(new ReturnLineViewModel(l, Recalculate));
        RefundIndex = Invoice is { IsWalkIn: false, CustomerDebt: > 0 } ? 2 : 0; // khách đang nợ: mặc định trừ nợ
        Recalculate();
    });

    public async Task SuggestProductsAsync(string text)
    {
        ProductSuggestions.Clear();
        if (string.IsNullOrWhiteSpace(text)) return;
        foreach (var p in await useCases.QueryAsync(new SearchProductsQuery(text, Take: 15))) ProductSuggestions.Add(p);
    }

    public Task AddProductAsync(ProductSearchItem? chosen, bool forSupplier) => RunAsync(async () =>
    {
        var text = forSupplier ? SupplierProductText : ProductSearchText;
        var product = chosen ?? (await useCases.QueryAsync(new SearchProductsQuery(text, Take: 1))).FirstOrDefault();
        if (product is null) { ErrorMessage = $"Không tìm thấy hàng \"{text}\"."; return; }
        var line = new FreeReturnLineViewModel(product, Recalculate);
        if (forSupplier)
        {
            if (await useCases.QueryAsync(new Application.Purchasing.GetLastPurchaseCostQuery(line.SelectedUnit.Id)) is { } cost) line.UnitPrice = cost;
            SupplierLines.Add(line);
            SupplierProductText = "";
        }
        else
        {
            line.UnitPrice = line.SelectedUnit.RetailPrice ?? 0;
            FreeLines.Add(line);
            ProductSearchText = "";
        }
        ProductSuggestions.Clear();
        Recalculate();
    });

    [RelayCommand]
    private void RemoveFreeLine(FreeReturnLineViewModel line)
    {
        FreeLines.Remove(line);
        SupplierLines.Remove(line);
        Recalculate();
    }

    [RelayCommand]
    private Task SaveCustomerReturnAsync() => RunWithApprovalAsync(async approval =>
    {
        var method = (RefundMethod)(RefundIndex + 1);
        SalesReturnResult result;
        if (WithoutInvoice)
        {
            if (Customer is null) { ErrorMessage = "Chọn khách trả hàng."; return; }
            result = await useCases.SendAsync(new CreateSalesReturnCommand(null, Customer.Id, [],
                FreeLines.Select(l => new FreeReturnLine(l.Product.Id, l.SelectedUnit.Id, (decimal)l.Quantity, (long)l.UnitPrice, l.Restock)).ToList(),
                (long)Fee, method, Reason, approval));
        }
        else
        {
            if (Invoice is null) { ErrorMessage = "Tìm hóa đơn gốc trước."; return; }
            result = await useCases.SendAsync(new CreateSalesReturnCommand(Invoice.InvoiceId, null,
                Lines.SelectMany(l => l.ToRequests()).ToList(), null, (long)Fee, method, Empty(Reason), approval));
        }

        InfoMessage = $"Đã lập phiếu {result.Number}: " + (result.Method == RefundMethod.DebtCredit
            ? $"trừ {Format.Money(result.Refund)} vào công nợ."
            : $"hoàn khách {Format.Money(result.Refund)} ({RefundOptions[(int)result.Method - 1].ToLowerInvariant()}).");
        Invoice = null;
        InvoiceNumber = Reason = "";
        Fee = 0;
        Lines.Clear();
        FreeLines.Clear();
        Recalculate();
        await LoadHistoryAsync();
    });

    [RelayCommand]
    private Task SaveSupplierReturnAsync() => RunAsync(async () =>
    {
        if (Supplier is null) { ErrorMessage = "Chọn nhà cung cấp."; return; }
        var method = SupplierRefundIndex switch { 1 => RefundMethod.Cash, 2 => RefundMethod.BankTransfer, _ => RefundMethod.DebtCredit };
        var result = await useCases.SendAsync(new CreatePurchaseReturnCommand(Supplier.Id, null,
            SupplierLines.Select(l => new SupplierReturnLine(l.Product.Id, l.SelectedUnit.Id, (decimal)l.Quantity, (long)l.UnitPrice)).ToList(),
            method, SupplierReason));
        InfoMessage = $"Đã lập phiếu trả NCC {result.Number}, giá trị {Format.Money(result.Refund)}.";
        SupplierLines.Clear();
        SupplierReason = "";
        Recalculate();
        await LoadHistoryAsync();
    });

    private static string? Empty(string s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}
