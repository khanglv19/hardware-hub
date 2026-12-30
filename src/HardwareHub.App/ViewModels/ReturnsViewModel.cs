using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HardwareHub.App.Helpers;
using HardwareHub.App.Services;
using HardwareHub.Application.Catalog;
using HardwareHub.Application.Partners;
using HardwareHub.Application.Sales;
using HardwareHub.Contracts;
using HardwareHub.Domain.Sales;

namespace HardwareHub.App.ViewModels;

/// <summary>Một dòng hóa đơn gốc: nhập số trả, tách phần hỏng không nhập kho.</summary>
public sealed partial class ReturnLineViewModel(ReturnableLineDto line, Action changed) : ObservableObject
{
    public ReturnableLineDto Line { get; } = line;
    public string SoldText => $"Mua {Format.Quantity(Line.Sold)} {Line.UnitName}"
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
        if (double.IsNaN(value)) { Quantity = 0; return; } // xóa trống ô số
        if (value > (double)Line.Remaining) Quantity = (double)Line.Remaining;
        if (Damaged > Quantity) Damaged = Quantity;
        OnPropertyChanged(nameof(Amount));
        OnPropertyChanged(nameof(AmountText));
        changed();
    }

    partial void OnDamagedChanged(double value)
    {
        if (double.IsNaN(value)) { Damaged = 0; return; }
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

/// <summary>Dòng trả không có hóa đơn: chọn hàng, đơn vị, số lượng, giá.</summary>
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

    partial void OnQuantityChanged(double value)
    {
        if (double.IsNaN(value)) Quantity = 0; // xóa trống ô số
        else Notify();
    }

    partial void OnUnitPriceChanged(double value)
    {
        if (double.IsNaN(value)) UnitPrice = 0;
        else Notify();
    }

    /// <summary>Đổi đơn vị thì lấy lại giá quầy của đơn vị đó, không giữ giá của đơn vị cũ.</summary>
    partial void OnSelectedUnitChanged(ProductUnitDto value) => UnitPrice = value?.CounterPrice ?? value?.RetailPrice ?? 0;

    private void Notify()
    {
        OnPropertyChanged(nameof(Amount));
        OnPropertyChanged(nameof(AmountText));
        _changed();
    }
}

public sealed partial class ReturnsViewModel(HardwareHubClient api) : ViewModelBase
{
    private readonly RetryKey _customerReturnKey = new();
    private int _suggestRequest;

    public ObservableCollection<ReturnLineViewModel> Lines { get; } = [];
    public ObservableCollection<FreeReturnLineViewModel> FreeLines { get; } = [];

    public override string? UnfinishedWork =>
        Lines.Any(l => l.Quantity > 0) || FreeLines.Count > 0 ? "Trả hàng: phiếu trả hàng chưa lưu" : base.UnfinishedWork;
    public ObservableCollection<ProductSearchItem> ProductSuggestions { get; } = [];
    public ObservableCollection<CustomerDto> Customers { get; } = [];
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

    public bool HasInvoice => Invoice is not null;
    public bool CanCreditDebt => Invoice is { IsWalkIn: false } || (WithoutInvoice && Customer is { IsWalkIn: false });
    public string InvoiceSummary => Invoice is { } i
        ? $"{i.Number} · {Format.DateTime(i.CompletedAt)} · {i.CustomerName}" + (i.IsWalkIn ? "" : $" · đang nợ {Format.Money(i.CustomerDebt)}")
        : "";

    public string GoodsText => Format.Money(Goods);
    public string RefundText => Format.Money(Math.Max(0, Goods - (long)Fee));
    private long Goods => WithoutInvoice ? FreeLines.Sum(l => l.Amount) : Lines.Sum(l => l.Amount);

    public static string[] RefundOptions { get; } = ["Tiền mặt", "Chuyển khoản", "Trừ vào công nợ"];

    partial void OnFeeChanged(double value)
    {
        if (double.IsNaN(value)) Fee = 0;
        else Recalculate();
    }
    partial void OnWithoutInvoiceChanged(bool value)
    {
        Invoice = null;
        Lines.Clear();
        FreeLines.Clear(); // không để lại dòng đang ẩn làm app báo còn việc dở
        OnPropertyChanged(nameof(CanCreditDebt));
        Recalculate();
    }
    partial void OnCustomerChanged(CustomerDto? value) => OnPropertyChanged(nameof(CanCreditDebt));

    private void Recalculate()
    {
        OnPropertyChanged(nameof(GoodsText));
        OnPropertyChanged(nameof(RefundText));
    }

    [RelayCommand]
    private Task LoadAsync() => RunAsync(async () =>
    {
        Customers.Clear();
        foreach (var c in await api.SearchCustomersAsync("", 500)) Customers.Add(c);
        await LoadHistoryAsync();
    });

    private async Task LoadHistoryAsync()
    {
        var today = DateOnly.FromDateTime(DateTime.Now);
        History.Clear();
        foreach (var r in await api.GetReturnsAsync(today.AddDays(-60), today)) History.Add(r);
    }

    [RelayCommand]
    private Task FindInvoiceAsync() => RunAsync(async () =>
    {
        var today = DateOnly.FromDateTime(DateTime.Now);
        var text = InvoiceNumber.Trim();
        if (text.Length == 0) { ErrorMessage = "Nhập số hóa đơn (ví dụ 20261220.0012, hoặc 12 cho hóa đơn hôm nay)."; return; }
        // Gõ số thứ tự ngắn = hóa đơn hôm nay
        if (text.Length <= 4 && text.All(char.IsDigit)) text = $"{today:yyyyMMdd}.{int.Parse(text):0000}";
        var found = (await api.SearchInvoicesAsync(today.AddYears(-2), today, text, take: 5))
            .FirstOrDefault(i => i.Status == SalesInvoiceStatus.Completed);
        if (found is null) { ErrorMessage = $"Không tìm thấy hóa đơn đã hoàn tất số {text}."; return; }
        await OpenInvoiceAsync(found.Id);
    });

    private Task OpenInvoiceAsync(Guid invoiceId) => RunAsync(async () =>
    {
        WithoutInvoice = false;
        Invoice = await api.GetReturnableInvoiceAsync(invoiceId);
        InvoiceNumber = Invoice.Number;
        Lines.Clear();
        foreach (var l in Invoice.Lines) Lines.Add(new ReturnLineViewModel(l, Recalculate));
        RefundIndex = Invoice is { IsWalkIn: false, CustomerDebt: > 0 } ? 2 : 0; // khách đang nợ: mặc định trừ nợ
        Recalculate();
    });

    public async Task SuggestProductsAsync(string text)
    {
        var request = ++_suggestRequest;
        ProductSuggestions.Clear();
        if (string.IsNullOrWhiteSpace(text)) return;
        try
        {
            var found = await api.SearchProductsAsync(text);
            if (request != _suggestRequest) return; // đã gõ tiếp
            foreach (var p in found) ProductSuggestions.Add(p);
        }
        // Gợi ý lỗi thì bỏ qua: bấm Enter sẽ tìm lại và báo lỗi trên màn hình
        catch (Exception ex) { Serilog.Log.Warning(ex, "Không lấy được gợi ý hàng"); }
    }

    public Task AddProductAsync(ProductSearchItem? chosen) => RunAsync(async () =>
    {
        var text = ProductSearchText;
        var product = chosen ?? (await api.SearchProductsAsync(text, 1)).FirstOrDefault();
        if (product is null) { ErrorMessage = $"Không tìm thấy hàng \"{text}\"."; return; }
        var line = new FreeReturnLineViewModel(product, Recalculate);
        FreeLines.Add(line);
        ProductSearchText = "";
        ProductSuggestions.Clear();
        Recalculate();
    });

    [RelayCommand]
    private void RemoveFreeLine(FreeReturnLineViewModel line)
    {
        FreeLines.Remove(line);
        Recalculate();
    }

    [RelayCommand]
    private Task SaveCustomerReturnAsync() => RunWithApprovalAsync(async approval =>
    {
        var method = (RefundMethod)(RefundIndex + 1);
        CustomerReturnRequest request;
        if (WithoutInvoice)
        {
            if (Customer is null) { ErrorMessage = "Chọn khách trả hàng."; return; }
            request = new CustomerReturnRequest(null, Customer.Id, null,
                FreeLines.Select(l => new FreeReturnLine(l.Product.Id, l.SelectedUnit.Id, (decimal)l.Quantity, (long)l.UnitPrice, l.Restock)).ToList(),
                (long)Fee, method, Reason, approval);
        }
        else
        {
            if (Invoice is null) { ErrorMessage = "Tìm hóa đơn gốc trước."; return; }
            request = new CustomerReturnRequest(Invoice.InvoiceId, null,
                Lines.SelectMany(l => l.ToRequests()).ToList(), null, (long)Fee, method, Empty(Reason), approval);
        }
        var result = await _customerReturnKey.SendAsync(key => api.CreateReturnAsync(request, key));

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

    private static string? Empty(string s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}
