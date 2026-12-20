using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HardwareHub.App.Helpers;
using HardwareHub.App.Services;
using HardwareHub.Application.Abstractions.Services;
using HardwareHub.Application.Catalog;
using HardwareHub.Application.Documents;
using HardwareHub.Application.Partners;
using HardwareHub.Application.Sales;
using HardwareHub.Domain.Common;
using HardwareHub.Domain.Pricing;

namespace HardwareHub.App.ViewModels;

/// <summary>Một dòng trong giỏ hàng tại quầy.</summary>
public sealed partial class CartLineViewModel : ObservableObject
{
    private readonly PosViewModel _owner;
    private readonly Dictionary<Guid, SalePrice> _prices = [];

    public CartLineViewModel(PosViewModel owner, ProductSearchItem product, ProductUnitDto unit, decimal quantity)
    {
        _owner = owner;
        Product = product;
        Units = product.Units;
        SelectedUnit = unit;
        Quantity = (double)quantity;
    }

    public ProductSearchItem Product { get; }
    public IReadOnlyList<ProductUnitDto> Units { get; }

    [ObservableProperty] public partial ProductUnitDto SelectedUnit { get; set; }
    [ObservableProperty] public partial double Quantity { get; set; }
    [ObservableProperty] public partial double UnitPrice { get; set; }
    [ObservableProperty] public partial double Discount { get; set; }
    [ObservableProperty] public partial bool IsManualPrice { get; set; }
    [ObservableProperty] public partial string PriceSourceText { get; set; } = "";

    public long Amount => Money.FromDecimal((decimal)Quantity * (long)UnitPrice).Amount - (long)Discount;
    public string AmountText => Format.Money(Amount);
    public string BaseQuantityText => SelectedUnit.IsBase ? "" : $"= {Format.Quantity((decimal)Quantity * SelectedUnit.Factor)} {Product.BaseUnit}";

    internal void SetPrices(IReadOnlyDictionary<Guid, SalePrice> prices)
    {
        foreach (var u in Units) if (prices.TryGetValue(u.Id, out var p)) _prices[u.Id] = p;
        if (!IsManualPrice) ApplyPrice();
    }

    private bool _applying;

    private void ApplyPrice()
    {
        _applying = true;
        if (_prices.TryGetValue(SelectedUnit.Id, out var p))
        {
            UnitPrice = p.Price;
            PriceSourceText = p.Source switch
            {
                PriceSource.Customer => "giá riêng",
                PriceSource.Tier => "giá nhóm",
                PriceSource.Promotion => $"giá KM (gốc {Format.Money(p.RegularPrice)})",
                _ => "giá lẻ",
            };
        }
        else
        {
            UnitPrice = 0;
            PriceSourceText = "chưa có giá";
        }
        _applying = false;
    }

    private bool _restoringUnit;

    partial void OnSelectedUnitChanged(ProductUnitDto oldValue, ProductUnitDto newValue)
    {
        // Ô chọn đơn vị trong danh sách được tái sử dụng khi cuộn/thêm dòng: lúc gắn lại danh sách nó đẩy null về,
        // giữ nguyên đơn vị cũ thay vì làm hỏng giá (trước đây gây lỗi văng app).
        if (newValue is null)
        {
            if (oldValue is null) return;
            _restoringUnit = true;
            SelectedUnit = oldValue;
            _restoringUnit = false;
            return;
        }
        if (_restoringUnit) return;
        IsManualPrice = false;
        ApplyPrice();
        Changed();
    }
    partial void OnQuantityChanged(double value) => Changed();
    partial void OnDiscountChanged(double value) => Changed();

    partial void OnUnitPriceChanged(double value)
    {
        if (!_applying) { IsManualPrice = true; PriceSourceText = "sửa tay"; }
        Changed();
    }

    private void Changed()
    {
        OnPropertyChanged(nameof(Amount));
        OnPropertyChanged(nameof(AmountText));
        OnPropertyChanged(nameof(BaseQuantityText));
        _owner.Recalculate();
    }

    internal CheckoutLine ToCheckoutLine() => new(Product.Id, SelectedUnit.Id, (decimal)Quantity,
        IsManualPrice ? (long)UnitPrice : null, (long)Discount);
}

/// <summary>Hàng vừa quét, chờ nhập số lượng. Quét mã kế tiếp mà chưa nhập thì hàng này vào giỏ với số lượng 1.</summary>
public sealed partial class ScannedItem(ProductSearchItem product, ProductUnitDto unit, long? price) : ObservableObject
{
    public ProductSearchItem Product { get; } = product;
    public ProductUnitDto Unit { get; } = unit;
    public string PriceText => price is { } p ? $"{Format.Money(p)} / {Unit.Name}" : "chưa có giá";
    public string StockText => $"Tồn {Format.Quantity(Product.OnHand)} {Product.BaseUnit}";

    /// <summary>Số lượng đang gõ; để trống thì tính là 1.</summary>
    [ObservableProperty] public partial string QuantityText { get; set; } = "";

    public decimal QuantityOrOne => TryParseQuantity(QuantityText, out var q) ? q : 1;

    /// <summary>
    /// Máy quét mã vạch gõ mã như bàn phím vào ô đang focus (thường là ô số lượng): chuỗi từ 6 ký tự
    /// hoặc có chữ thì là mã hàng, không phải số lượng.
    /// </summary>
    public static bool LooksLikeCode(string text)
    {
        var t = text.Trim();
        return t.Length >= Domain.Catalog.Category.PrefixLength + Domain.Catalog.Category.SequenceLength
               || t.Any(char.IsLetter);
    }

    public static bool TryParseQuantity(string text, out decimal quantity) =>
        decimal.TryParse(text.Trim().Replace(',', '.'), System.Globalization.NumberStyles.Number,
                         System.Globalization.CultureInfo.InvariantCulture, out quantity) && quantity > 0;
}

/// <summary>Một tờ tiền trên bàn phím mệnh giá: bấm để cộng vào tiền khách đưa.</summary>
public sealed record CashNote(long Value)
{
    public string Label => Value.ToString("N0", System.Globalization.CultureInfo.GetCultureInfo("vi-VN"));
}

/// <summary>Đơn đang giữ tạm (khách đi lấy thêm tiền, phục vụ nhiều khách cùng lúc).</summary>
public sealed record HeldOrder(string Label, CustomerDto? Customer, IReadOnlyList<CartLineViewModel> Lines, double OrderDiscount);

public sealed partial class PosViewModel(IUseCases useCases, PrintService printer, PrintingOptions printing, StoreOptions store) : ViewModelBase
{
    private CancellationTokenSource? _productSearchCts;

    public ObservableCollection<CartLineViewModel> Lines { get; } = [];
    public ObservableCollection<ProductSearchItem> ProductSuggestions { get; } = [];
    public ObservableCollection<CustomerDto> CustomerSuggestions { get; } = [];
    public ObservableCollection<CustomerProjectDto> Projects { get; } = [];
    public ObservableCollection<HeldOrder> HeldOrders { get; } = [];

    public override string? UnfinishedWork =>
        IsPaying ? "Bán hàng: đang ở màn hình thanh toán"
        : Lines.Count > 0 ? $"Bán hàng: giỏ hàng đang có {Lines.Count} dòng chưa thanh toán"
        : Scanned is not null || !string.IsNullOrWhiteSpace(ScanText) ? "Bán hàng: đang quét hàng chưa đưa vào giỏ"
        : HeldOrders.Count > 0 ? $"Bán hàng: đang treo {HeldOrders.Count} đơn"
        : base.UnfinishedWork;

    [ObservableProperty] public partial string ProductSearchText { get; set; } = "";

    // ---------- Quét mã vạch / nhập mã 6 số ----------
    [ObservableProperty] public partial string ScanText { get; set; } = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasScanned))]
    public partial ScannedItem? Scanned { get; set; }

    public bool HasScanned => Scanned is not null;

    /// <summary>Màn hình chuyển ô nhập: "quantity" sau khi quét được hàng, "scan" sau khi đưa hàng vào giỏ.</summary>
    public event Action<string>? FocusRequested;
    [ObservableProperty] public partial string CustomerSearchText { get; set; } = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CustomerTitle), nameof(IsRegisteredCustomer))]
    public partial CustomerDto? Customer { get; set; }

    [ObservableProperty] public partial CustomerCreditDto? Credit { get; set; }
    [ObservableProperty] public partial CustomerProjectDto? SelectedProject { get; set; }
    [ObservableProperty] public partial string ReceiverName { get; set; } = "";
    [ObservableProperty] public partial double OrderDiscount { get; set; }
    [ObservableProperty] public partial bool RoundDown { get; set; }
    // ---------- Thanh toán ----------
    /// <summary>Thứ tự khớp nút chọn trên màn hình: tiền mặt, chuyển khoản, MoMo, ZaloPay.</summary>
    public static readonly PaymentMethod[] Methods = [PaymentMethod.Cash, PaymentMethod.BankTransfer, PaymentMethod.MoMo, PaymentMethod.ZaloPay];
    public string[] MethodNames { get; } = Methods.Select(m => m.DisplayName()).ToArray();

    /// <summary>Các tờ tiền Việt Nam đang lưu hành hay gặp tại quầy.</summary>
    public CashNote[] CashNotes { get; } =
        [new(1_000), new(2_000), new(5_000), new(10_000), new(20_000), new(50_000), new(100_000), new(200_000), new(500_000)];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Method), nameof(IsCash), nameof(IsElectronic), nameof(ElectronicHeader))]
    public partial int MethodIndex { get; set; }

    public PaymentMethod Method => Methods[Math.Clamp(MethodIndex, 0, Methods.Length - 1)];
    public bool IsCash => Method == PaymentMethod.Cash;
    public bool IsElectronic => !IsCash;
    public string ElectronicHeader => $"Số tiền {Method.DisplayName()}";

    /// <summary>Đang ở màn hình thanh toán (sau khi bấm THANH TOÁN trên giỏ hàng).</summary>
    [ObservableProperty] public partial bool IsPaying { get; set; }
    /// <summary>Tổng khách đã trả được tính vào đơn (tiền mặt tối đa phần còn lại, chuyển khoản/ví).</summary>
    [ObservableProperty] public partial long PaidTotal { get; set; }
    public string ShortfallLabel => IsRegisteredCustomer ? "Còn thiếu (ghi nợ)" : "Còn thiếu";

    [ObservableProperty] public partial double CashReceived { get; set; }
    [ObservableProperty] public partial double ElectronicAmount { get; set; }
    /// <summary>Thu ngân đã sửa tay số tiền chuyển khoản/ví: không tự theo tổng đơn nữa.</summary>
    private bool _electronicEdited;
    private bool _syncingElectronic;
    /// <summary>Hoàn tất thanh toán thì xuất hóa đơn ra PDF khổ A5 (chưa có máy in).</summary>
    [ObservableProperty] public partial bool PrintAfterCheckout { get; set; } = true;
    [ObservableProperty] public partial PaperSize Paper { get; set; } = printing.DefaultInvoicePaper;
    [ObservableProperty] public partial CheckoutResult? LastResult { get; set; }

    [ObservableProperty] public partial long Subtotal { get; set; }
    [ObservableProperty] public partial long RoundingAmount { get; set; }
    [ObservableProperty] public partial long Total { get; set; }
    [ObservableProperty] public partial long Change { get; set; }
    [ObservableProperty] public partial long DebtAmount { get; set; }

    public bool PrintA5
    {
        get => Paper == PaperSize.A5;
        set { Paper = value ? PaperSize.A5 : PaperSize.K80; OnPropertyChanged(); }
    }

    public string CustomerTitle => Customer is null || Customer.IsWalkIn ? "Khách lẻ" : $"{Customer.Name} ({Customer.Code})";
    public bool IsRegisteredCustomer => Customer is { IsWalkIn: false };
    public bool HasLastResult => LastResult is not null;

    partial void OnLastResultChanged(CheckoutResult? value) => OnPropertyChanged(nameof(HasLastResult));
    partial void OnOrderDiscountChanged(double value) => Recalculate();
    partial void OnRoundDownChanged(bool value) => Recalculate();
    partial void OnCashReceivedChanged(double value) => Recalculate();

    partial void OnElectronicAmountChanged(double value)
    {
        if (!_syncingElectronic) _electronicEdited = true;
        Recalculate();
    }

    partial void OnMethodIndexChanged(int value)
    {
        _electronicEdited = false;
        Recalculate();
    }

    internal void Recalculate()
    {
        Subtotal = Lines.Sum(l => l.Amount);
        var afterDiscount = Subtotal - (long)OrderDiscount;
        RoundingAmount = RoundDown ? afterDiscount % store.RoundingUnit : 0;
        Total = Math.Max(0, afterDiscount - RoundingAmount);

        // Chuyển khoản/ví: tự bằng phần còn lại sau tiền mặt khách đưa (trả kết hợp), cho tới khi thu ngân sửa tay.
        var cash = Math.Max(0, (long)CashReceived);
        if (IsElectronic && !_electronicEdited && (long)ElectronicAmount != Math.Max(0, Total - cash))
        {
            _syncingElectronic = true;
            ElectronicAmount = Math.Max(0, Total - cash);
            _syncingElectronic = false;
        }

        var (cashApplied, electronic) = SplitPayment();
        Change = cash - cashApplied;
        PaidTotal = cashApplied + electronic;
        DebtAmount = Math.Max(0, Total - PaidTotal);
        OnPropertyChanged(nameof(CashSummary));
        OnPropertyChanged(nameof(ShortfallLabel));
    }

    /// <summary>Chuyển khoản/ví tính trước (tối đa bằng tổng đơn), tiền mặt chỉ ghi nhận phần còn lại; dư thì thối.</summary>
    private (long Cash, long Electronic) SplitPayment()
    {
        var electronic = IsElectronic ? Math.Clamp((long)ElectronicAmount, 0, Total) : 0;
        var cash = Math.Clamp((long)CashReceived, 0, Total - electronic);
        return (cash, electronic);
    }

    /// <summary>Dòng tóm tắt dưới bàn phím mệnh giá: "Khách đưa 30.000đ · thối 5.000đ".</summary>
    public string CashSummary => CashReceived <= 0 ? "Bấm mệnh giá khách đưa (bấm nhiều lần để cộng dồn)"
        : $"Khách đưa {Format.Money((long)CashReceived)}" + (Change > 0 ? $" · thối {Format.Money(Change)}"
            : DebtAmount > 0 ? $" · còn thiếu {Format.Money(DebtAmount)}" : " · vừa đủ");

    // ---------- Tìm và thêm hàng ----------

    partial void OnProductSearchTextChanged(string value)
    {
        _productSearchCts?.Cancel();
        if (string.IsNullOrWhiteSpace(value)) { ProductSuggestions.Clear(); return; }
        _productSearchCts = new CancellationTokenSource();
        var token = _productSearchCts.Token;
        _ = Task.Delay(200, token).ContinueWith(async _ =>
        {
            var items = await useCases.QueryAsync(new SearchProductsQuery(value, Take: 15), token);
            if (token.IsCancellationRequested) return;
            ProductSuggestions.Clear();
            foreach (var i in items) ProductSuggestions.Add(i);
        }, token, TaskContinuationOptions.OnlyOnRanToCompletion, TaskScheduler.FromCurrentSynchronizationContext()).Unwrap();
    }

    /// <summary>Enter trong ô tìm: quét mã vạch hoặc chọn kết quả đầu tiên. Cho phép gõ "5*tc10" để thêm 5 cái.</summary>
    [RelayCommand]
    private Task SubmitProductSearchAsync(ProductSearchItem? chosen) => RunAsync(async () =>
    {
        var text = ProductSearchText.Trim();
        decimal qty = 1;
        var star = text.IndexOf('*');
        if (star > 0 && decimal.TryParse(text[..star], out var q)) { qty = q; text = text[(star + 1)..]; }

        var product = chosen ?? (await useCases.QueryAsync(new SearchProductsQuery(text, Take: 2))).FirstOrDefault();
        if (product is null) { ErrorMessage = $"Không tìm thấy hàng \"{text}\"."; return; }
        await AddProductAsync(product, qty);
        ProductSearchText = "";
        ProductSuggestions.Clear();
    });

    /// <summary>
    /// Quét mã vạch (camera hoặc máy quét) hoặc gõ mã 6 số rồi Enter/OK: hàng đang chờ (nếu có) vào giỏ, hàng mới hiện lên chờ nhập số lượng.
    /// Ô trống mà Enter thì đưa hàng đang chờ vào giỏ.
    /// </summary>
    [RelayCommand]
    private Task SubmitScanAsync(string? code) => RunAsync(async () =>
    {
        var text = (code ?? ScanText).Trim();
        if (text.Length == 0)
        {
            await CommitScannedAsync();
            return;
        }
        var match = await useCases.QueryAsync(new FindProductByScanQuery(text));
        if (match is null)
        {
            ErrorMessage = $"Không có hàng nào mã {text}.";
            FocusRequested?.Invoke("scan");
            return;
        }
        await CommitScannedAsync(focusScan: false);
        var product = match.Product;
        var unit = product.Units.FirstOrDefault(u => u.Id == match.UnitId) ?? DefaultUnit(product);
        var prices = await useCases.QueryAsync(new GetSalePricesQuery(CustomerIdOrNull, new[] { unit.Id }));
        Scanned = new ScannedItem(product, unit, prices.TryGetValue(unit.Id, out var p) ? p.Price : unit.RetailPrice);
        ScanText = "";
        ErrorMessage = null;
        FocusRequested?.Invoke("quantity");
    });

    /// <summary>Đưa hàng đang chờ vào giỏ (số lượng chưa nhập = 1).</summary>
    [RelayCommand]
    private Task CommitScannedAsync() => CommitScannedAsync(focusScan: true);

    private async Task CommitScannedAsync(bool focusScan)
    {
        if (Scanned is { } item)
        {
            Scanned = null;
            await AddProductAsync(item.Product, item.QuantityOrOne, item.Unit);
        }
        if (focusScan) FocusRequested?.Invoke("scan");
    }

    [RelayCommand]
    private void ChangeScannedQuantity(string delta)
    {
        if (Scanned is not { } item) return;
        var next = Math.Max(1, item.QuantityOrOne + decimal.Parse(delta, System.Globalization.CultureInfo.InvariantCulture));
        item.QuantityText = next.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Enter ở ô số lượng. Trống hoặc là số lượng: hàng vào giỏ. Là mã hàng (máy quét gõ vào ô này): hàng đang chờ
    /// vào giỏ với số lượng 1 rồi hiện hàng mới quét.
    /// </summary>
    [RelayCommand]
    private Task SubmitQuantityAsync()
    {
        if (Scanned is not { } item) return SubmitScanAsync(null);
        var text = item.QuantityText.Trim();
        if (ScannedItem.LooksLikeCode(text))
        {
            item.QuantityText = "";
            return SubmitScanAsync(text);
        }
        if (text.Length > 0 && !ScannedItem.TryParseQuantity(text, out _))
        {
            ErrorMessage = $"Số lượng \u201c{text}\u201d không hợp lệ.";
            return Task.CompletedTask;
        }
        return CommitScannedAsync();
    }

    [RelayCommand]
    private void DiscardScanned()
    {
        Scanned = null;
        FocusRequested?.Invoke("scan");
    }

    /// <summary>Vào bán hàng là có ca: chưa mở ca thì tự mở với tiền dự phòng (không còn màn hình mở ca).</summary>
    public async Task EnsureShiftAsync()
    {
        try { await useCases.SendAsync(new HardwareHub.Application.Cash.EnsureShiftOpenCommand()); }
        catch (Exception ex) { ErrorMessage = "Chưa mở được ca bán hàng: " + ex.Message; }
    }

    // Mặc định bán theo đơn vị nhỏ nhất có giá, thường là đơn vị gốc hoặc "cây".
    private static ProductUnitDto DefaultUnit(ProductSearchItem product) =>
        product.Units.FirstOrDefault(u => u.RetailPrice is not null) ?? product.Units[0];

    public async Task AddProductAsync(ProductSearchItem product, decimal quantity = 1, ProductUnitDto? unitOverride = null)
    {
        var unit = unitOverride ?? DefaultUnit(product);
        var existing = Lines.FirstOrDefault(l => l.Product.Id == product.Id && l.SelectedUnit.Id == unit.Id);
        if (existing is not null) { existing.Quantity += (double)quantity; return; }

        var line = new CartLineViewModel(this, product, unit, quantity);
        Lines.Add(line);
        line.SetPrices(await useCases.QueryAsync(new GetSalePricesQuery(CustomerIdOrNull, product.Units.Select(u => u.Id).ToList())));
        Recalculate();
    }

    [RelayCommand]
    private void RemoveLine(CartLineViewModel line)
    {
        Lines.Remove(line);
        Recalculate();
    }

    // ---------- Khách hàng ----------

    private Guid? CustomerIdOrNull => Customer is { IsWalkIn: false } c ? c.Id : null;

    [RelayCommand]
    private Task SearchCustomersAsync() => RunAsync(async () =>
    {
        var list = await useCases.QueryAsync(new SearchCustomersQuery(CustomerSearchText, Take: 15));
        CustomerSuggestions.Clear();
        foreach (var c in list) CustomerSuggestions.Add(c);
    });

    [RelayCommand]
    private Task SelectCustomerAsync(CustomerDto? customer) => RunAsync(async () =>
    {
        Customer = customer;
        CustomerSearchText = "";
        CustomerSuggestions.Clear();
        Projects.Clear();
        SelectedProject = null;
        Credit = null;

        if (customer is { IsWalkIn: false })
        {
            Credit = await useCases.QueryAsync(new GetCustomerCreditQuery(customer.Id));
            foreach (var p in await useCases.QueryAsync(new GetCustomerProjectsQuery(customer.Id))) Projects.Add(p);
        }

        // Đổi khách → tính lại giá theo nhóm/giá riêng của khách mới.
        var unitIds = Lines.SelectMany(l => l.Units.Select(u => u.Id)).Distinct().ToList();
        if (unitIds.Count > 0)
        {
            var prices = await useCases.QueryAsync(new GetSalePricesQuery(CustomerIdOrNull, unitIds));
            foreach (var l in Lines) l.SetPrices(prices);
        }
        Recalculate();
    });

    // ---------- Thanh toán ----------

    /// <summary>Bấm một tờ tiền: cộng mệnh giá vào số tiền khách đưa.</summary>
    [RelayCommand]
    private void AddCashNote(CashNote note) => CashReceived += note.Value;

    [RelayCommand]
    private void ClearCash() => CashReceived = 0;

    /// <summary>Tiền mặt vừa đủ phần còn phải thu (sau chuyển khoản nếu có).</summary>
    [RelayCommand]
    private void PayExact() => CashReceived = IsElectronic ? Math.Max(0, Total - (long)ElectronicAmount) : Total;

    /// <summary>Chuyển khoản/ví = cần thu trừ tiền mặt khách đưa.</summary>
    [RelayCommand]
    private void ElectronicRemainder()
    {
        _electronicEdited = false;
        Recalculate();
    }

    /// <summary>Bấm THANH TOÁN trên giỏ hàng: sang màn hình thanh toán.</summary>
    [RelayCommand]
    private async Task OpenPaymentAsync()
    {
        await CommitScannedAsync(focusScan: false);
        if (Lines.Count == 0) { ErrorMessage = "Đơn chưa có hàng."; return; }
        ErrorMessage = null;
        Recalculate();
        IsPaying = true;
    }

    [RelayCommand]
    private void BackToCart() => IsPaying = false;

    [RelayCommand]
    private Task CheckoutAsync() => RunWithApprovalAsync(async approval =>
    {
        await CommitScannedAsync(focusScan: false);
        if (Lines.Count == 0) { ErrorMessage = "Đơn chưa có hàng."; return; }

        // Tiền thối không ghi vào thanh toán; trả kết hợp thì ghi 2 khoản (tiền mặt + chuyển khoản/ví), phần thiếu ghi nợ.
        var (cashPaid, electronicPaid) = SplitPayment();
        var payments = new List<CheckoutPayment>();
        if (cashPaid > 0) payments.Add(new CheckoutPayment(PaymentMethod.Cash, cashPaid));
        if (electronicPaid > 0) payments.Add(new CheckoutPayment(Method, electronicPaid));

        var result = await useCases.SendAsync(new CheckoutSaleCommand(
            CustomerIdOrNull, Lines.Select(l => l.ToCheckoutLine()).ToList(), payments,
            (long)OrderDiscount, RoundDown, SelectedProject?.Id,
            string.IsNullOrWhiteSpace(ReceiverName) ? null : ReceiverName, approval));

        LastResult = result;
        var change = Change;
        var method = Method;
        ResetOrder();
        IsPaying = false;
        InfoMessage = $"Đã lưu {result.Number}: {Format.Money(result.Total)}" +
                      (cashPaid > 0 ? $", tiền mặt {Format.Money(cashPaid)}" : "") +
                      (electronicPaid > 0 ? $", {method.DisplayName()} {Format.Money(electronicPaid)}" : "") +
                      (change > 0 ? $", thối {Format.Money(change)}" : "") +
                      (result.Debt > 0 ? $", ghi nợ {Format.Money(result.Debt)}" : "") + ".";

        if (PrintAfterCheckout)
        {
            // Chưa có máy in: xuất hóa đơn PDF khổ A5 (Documents\HardwareHub) và mở ra xem.
            try { InfoMessage += " PDF: " + await printer.SaveInvoicePdfAsync(result.InvoiceId, PaperSize.A5); }
            catch (Exception ex) { ErrorMessage = "Đã lưu hóa đơn nhưng xuất PDF lỗi: " + ex.Message; }
        }
    });

    [RelayCommand]
    private Task ReprintLastAsync() => RunAsync(async () =>
    {
        if (LastResult is { } r) await printer.PrintInvoiceAsync(r.InvoiceId, Paper);
    });

    [RelayCommand]
    private Task SaveLastPdfAsync() => RunAsync(async () =>
    {
        if (LastResult is { } r) InfoMessage = "Đã lưu PDF: " + await printer.SaveInvoicePdfAsync(r.InvoiceId, PaperSize.A5);
    });

    // ---------- Đơn mới / giữ đơn ----------

    [RelayCommand]
    private void NewOrder() => ResetOrder();

    /// <summary>Xóa hết mọi giá trị trên màn hình bán: hàng trong giỏ, khách, giảm giá, ô quét và thông báo.</summary>
    /// <summary>Đăng xuất: bỏ đơn đang bán dở và các đơn đang giữ để người sau không thấy.</summary>
    public void ResetForSignOut()
    {
        ClearAll();
        HeldOrders.Clear();
        LastResult = null;
    }

    [RelayCommand]
    private void ClearAll()
    {
        ResetOrder();
        ErrorMessage = null;
        InfoMessage = null;
    }

    [RelayCommand]
    private void HoldOrder()
    {
        if (Lines.Count == 0) return;
        var label = $"{DateTime.Now:HH:mm} · {CustomerTitle} · {Format.Money(Total)}";
        HeldOrders.Add(new HeldOrder(label, Customer, Lines.ToList(), OrderDiscount));
        ResetOrder();
        InfoMessage = "Đã giữ đơn tạm.";
    }

    [RelayCommand]
    private async Task ResumeOrderAsync(HeldOrder order)
    {
        if (Lines.Count > 0) HoldOrder();
        HeldOrders.Remove(order);
        await SelectCustomerAsync(order.Customer);
        foreach (var l in order.Lines) Lines.Add(l);
        OrderDiscount = order.OrderDiscount;
        Recalculate();
    }

    private void ResetOrder()
    {
        Scanned = null;
        ScanText = "";
        Lines.Clear();
        Customer = null;
        Credit = null;
        Projects.Clear();
        SelectedProject = null;
        ReceiverName = "";
        OrderDiscount = 0;
        RoundDown = false;
        MethodIndex = 0;
        CashReceived = 0;
        _syncingElectronic = true;
        ElectronicAmount = 0;
        _syncingElectronic = false;
        _electronicEdited = false;
        Recalculate();
    }
}
