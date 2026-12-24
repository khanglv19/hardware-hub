using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HardwareHub.App.Helpers;
using HardwareHub.App.Services;
using HardwareHub.Application.Catalog;
using HardwareHub.Application.Documents;
using HardwareHub.Application.Partners;
using HardwareHub.Application.Sales;
using HardwareHub.Contracts;
using HardwareHub.Domain.Common;
using HardwareHub.Domain.Pricing;

namespace HardwareHub.App.ViewModels;

/// <summary>
/// Một dòng trong giỏ hàng. Giá và thành tiền do máy chủ tính; ở đây chỉ đổi được số lượng và đơn vị,
/// mỗi lần đổi là gửi lên máy chủ ngay để ghi nhật ký.
/// </summary>
public sealed partial class CartLineViewModel : ObservableObject
{
    private readonly PosViewModel _owner;
    private CartLineDto _line;
    private bool _applying;

    public CartLineViewModel(PosViewModel owner, CartLineDto line)
    {
        _owner = owner;
        _line = line;
        Units = line.Units;
        Apply(line);
    }

    public Guid Id => _line.Id;
    public Guid ProductId => _line.ProductId;
    public string Name => _line.ProductName;
    public string Code => _line.ProductCode;
    public IReadOnlyList<CartUnitDto> Units { get; }

    [ObservableProperty] public partial CartUnitDto SelectedUnit { get; set; }
    [ObservableProperty] public partial double Quantity { get; set; }

    public string UnitPriceText => _line.Problem is null ? Format.Money(_line.UnitPrice) : "—";
    public string AmountText => Format.Money(_line.Amount);
    public string BaseQuantityText => SelectedUnit.IsBase ? "" : $"= {Format.Quantity(_line.Quantity * SelectedUnit.Factor)} {_line.BaseUnit}";
    public string PriceSourceText => _line.Problem ?? _line.Source switch
    {
        PriceSource.Customer => "giá riêng",
        PriceSource.Tier => "giá nhóm",
        PriceSource.Promotion => $"giá KM (gốc {Format.Money(_line.RegularPrice)})",
        _ => "giá lẻ",
    };

    /// <summary>Hiện đúng những gì máy chủ đang lưu (cũng dùng để trả lại giá trị cũ khi thao tác bị từ chối).</summary>
    [System.Diagnostics.CodeAnalysis.MemberNotNull(nameof(SelectedUnit))]
    internal void Apply(CartLineDto line)
    {
        _applying = true;
        _line = line;
        SelectedUnit = Units.First(u => u.Id == line.ProductUnitId);
        Quantity = (double)line.Quantity;
        _applying = false;
        OnPropertyChanged(nameof(UnitPriceText));
        OnPropertyChanged(nameof(AmountText));
        OnPropertyChanged(nameof(BaseQuantityText));
        OnPropertyChanged(nameof(PriceSourceText));
    }

    partial void OnSelectedUnitChanged(CartUnitDto oldValue, CartUnitDto newValue)
    {
        if (_applying) return;
        // Ô chọn đơn vị trong danh sách được tái sử dụng khi cuộn/thêm dòng: lúc gắn lại danh sách nó đẩy null về,
        // giữ nguyên đơn vị cũ thay vì làm hỏng giá (trước đây gây lỗi văng app).
        if (newValue is null) { Apply(_line); return; }
        if (newValue.Id != _line.ProductUnitId) _ = _owner.ChangeLineAsync(this, null, newValue.Id);
    }

    partial void OnQuantityChanged(double value)
    {
        if (_applying) return;
        // Ô số bị xóa trắng hoặc về 0: muốn bỏ hàng thì bấm nút xóa dòng
        if (double.IsNaN(value) || value <= 0) { Apply(_line); return; }
        if ((decimal)value != _line.Quantity) _ = _owner.ChangeLineAsync(this, (decimal)value, null);
    }
}

/// <summary>
/// Hàng vừa quét: đã nằm trong giỏ với số lượng 1 (máy chủ đã ghi nhật ký), chờ sửa số lượng nếu khách mua nhiều hơn.
/// </summary>
/// <param name="lineId">Dòng trong giỏ chứa hàng này.</param>
/// <param name="before">Số lượng của dòng trước khi quét, để số vừa gõ cộng thêm vào.</param>
public sealed partial class ScannedItem(ProductSearchItem product, ProductUnitDto unit, CartLineDto line, decimal before) : ObservableObject
{
    public ProductSearchItem Product { get; } = product;
    public Guid LineId { get; } = line.Id;
    public decimal Before { get; } = before;
    public string PriceText => line.Problem ?? $"{Format.Money(line.UnitPrice)} / {unit.Name}";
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

/// <summary>Đơn đang treo (khách đi lấy thêm tiền, phục vụ nhiều khách cùng lúc). Lưu ở máy chủ nên mất điện vẫn còn.</summary>
public sealed record HeldOrder(CartDto Order)
{
    public Guid Id => Order.OrderId ?? Guid.Empty;
    public string Label => $"{Order.HeldAt:HH:mm} · {Order.CustomerName} · {Order.Lines.Count} dòng · {Format.Money(Order.Total)}";
}

public sealed partial class PosViewModel(HardwareHubClient api, PrintService printer, PrintingOptions printing) : ViewModelBase
{
    private readonly RetryKey _checkoutKey = new();
    /// <summary>Các thao tác trên giỏ gửi lần lượt, đúng thứ tự thu ngân bấm.</summary>
    private readonly SemaphoreSlim _cartGate = new(1, 1);
    private CancellationTokenSource? _productSearchCts;
    private CartDto _cart = CartDto.Empty;
    private bool _applyingCart;

    public ObservableCollection<CartLineViewModel> Lines { get; } = [];
    public ObservableCollection<ProductSearchItem> ProductSuggestions { get; } = [];
    public ObservableCollection<CustomerDto> CustomerSuggestions { get; } = [];
    public ObservableCollection<CustomerProjectDto> Projects { get; } = [];
    public ObservableCollection<HeldOrder> HeldOrders { get; } = [];

    public override string? UnfinishedWork =>
        IsPaying ? "Bán hàng: đang ở màn hình thanh toán"
        : Lines.Count > 0 ? $"Bán hàng: giỏ hàng đang có {Lines.Count} dòng chưa thanh toán"
        : !string.IsNullOrWhiteSpace(ScanText) ? "Bán hàng: đang nhập mã hàng chưa đưa vào giỏ"
        : HeldOrders.Count > 0 ? $"Bán hàng: đang treo {HeldOrders.Count} đơn"
        : base.UnfinishedWork;

    /// <summary>Các đơn còn dở (giỏ hàng, đơn treo) để hỏi khi tắt app. Không gọi được máy chủ thì dùng những gì đang hiện.</summary>
    public async Task<IReadOnlyList<string>> GetOpenOrdersAsync()
    {
        try { await SyncAsync(); }
        catch (Exception ex) { Serilog.Log.Warning(ex, "Chưa hỏi được máy chủ về đơn đang mở, dùng dữ liệu trên màn hình"); }
        var open = HeldOrders.Select(h => "Đơn treo " + h.Label).ToList();
        if (_cart.Lines.Count > 0) open.Insert(0, $"Giỏ hàng · {_cart.CustomerName} · {_cart.Lines.Count} dòng · {Format.Money(_cart.Total)}");
        return open;
    }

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
    /// <summary>Phần làm tròn tổng đơn: "+500đ" hoặc "-500đ".</summary>
    [ObservableProperty] public partial string RoundingText { get; set; } = "";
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

    /// <summary>Tính lại phần khách trả và tiền thối; tổng đơn thì lấy nguyên của máy chủ.</summary>
    private void Recalculate()
    {
        Subtotal = _cart.Subtotal;
        RoundingText = _cart.Rounding > 0 ? "+" + Format.Money(_cart.Rounding) : Format.Money(_cart.Rounding);
        Total = _cart.Total;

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
            var items = await api.SearchProductsAsync(value, 15, token);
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

        var product = chosen ?? (await api.SearchProductsAsync(text, 1)).FirstOrDefault();
        if (product is null) { ErrorMessage = $"Không tìm thấy hàng \"{text}\"."; return; }
        await MutateCartAsync(() => api.AddCartItemAsync(product.Id, DefaultUnit(product).Id, qty));
        ProductSearchText = "";
        ProductSuggestions.Clear();
    });

    /// <summary>
    /// Quét mã vạch (camera hoặc máy quét) hoặc gõ mã 6 số rồi Enter/OK: hàng vào giỏ ngay với số lượng 1 và hiện lên để sửa số lượng.
    /// Muốn xem giá mà không bán thì dùng màn hình Tra cứu giá.
    /// </summary>
    [RelayCommand]
    private Task SubmitScanAsync(string? code) => RunAsync(async () =>
    {
        var text = (code ?? ScanText).Trim();
        await CommitScannedAsync(focusScan: text.Length == 0);
        if (text.Length == 0) return;

        var match = await api.ScanAsync(text, _cart.CustomerId);
        if (match is null)
        {
            ErrorMessage = $"Không có hàng nào mã {text}.";
            FocusRequested?.Invoke("scan");
            return;
        }
        var product = match.Product;
        var unit = product.Units.FirstOrDefault(u => u.Id == match.UnitId) ?? DefaultUnit(product);
        var before = FindLine(product.Id, unit.Id)?.Quantity ?? 0;
        await MutateCartAsync(() => api.AddCartItemAsync(product.Id, unit.Id, 1));
        if (FindLine(product.Id, unit.Id) is { } line) Scanned = new ScannedItem(product, unit, line, before);
        ScanText = "";
        FocusRequested?.Invoke("quantity");
    });

    private CartLineDto? FindLine(Guid productId, Guid unitId) => _cart.Lines.FirstOrDefault(l => l.ProductId == productId && l.ProductUnitId == unitId);

    /// <summary>Xong hàng vừa quét: số lượng đã gõ thì cập nhật vào giỏ, chưa gõ thì giữ 1.</summary>
    [RelayCommand]
    private Task CommitScannedAsync() => RunAsync(() => CommitScannedAsync(focusScan: true));

    private async Task CommitScannedAsync(bool focusScan)
    {
        if (Scanned is { } item)
        {
            Scanned = null;
            var quantity = item.Before + item.QuantityOrOne;
            if (_cart.Lines.FirstOrDefault(l => l.Id == item.LineId) is { } line && line.Quantity != quantity)
                await MutateCartAsync(() => api.ChangeCartLineAsync(item.LineId, quantity));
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

    /// <summary>Bỏ hàng vừa quét khỏi giỏ (máy chủ ghi lại như mọi lần xóa khác).</summary>
    [RelayCommand]
    private Task DiscardScannedAsync() => RunAsync(async () =>
    {
        if (Scanned is not { } item) return;
        await MutateCartAsync(() => item.Before > 0 ? api.ChangeCartLineAsync(item.LineId, item.Before) : api.RemoveCartLineAsync(item.LineId));
        Scanned = null;
        FocusRequested?.Invoke("scan");
    });

    /// <summary>Mở màn hình bán hàng: chưa có ca thì tự mở với tiền dự phòng, rồi lấy lại giỏ và đơn treo đang có ở máy chủ.</summary>
    public Task LoadAsync() => RunAsync(async () =>
    {
        await api.EnsureShiftAsync();
        await SyncAsync();
    });

    private async Task SyncAsync()
    {
        await MutateCartAsync(() => api.GetCartAsync());
        await LoadHeldOrdersAsync();
    }

    private async Task LoadHeldOrdersAsync()
    {
        var held = await api.GetHeldOrdersAsync();
        HeldOrders.Clear();
        foreach (var h in held) HeldOrders.Add(new HeldOrder(h));
    }

    /// <summary>
    /// Gửi một thao tác giỏ hàng rồi hiện đúng giỏ máy chủ trả về. Bị từ chối hay mất kết nối thì màn hình trở lại như trước khi bấm.
    /// </summary>
    private async Task MutateCartAsync(Func<Task<CartDto>> send)
    {
        await _cartGate.WaitAsync();
        try
        {
            var cart = await send();
            await ShowCartAsync(cart);
        }
        catch
        {
            ShowLines(_cart);
            throw;
        }
        finally { _cartGate.Release(); }
    }

    private async Task ShowCartAsync(CartDto cart)
    {
        var customerChanged = cart.CustomerId != Customer?.Id;
        _cart = cart;
        ShowLines(cart);
        if (Scanned is { } s && cart.Lines.All(l => l.Id != s.LineId)) Scanned = null;
        if (customerChanged) await ShowCustomerAsync(cart.CustomerId);

        _applyingCart = true;
        SelectedProject = Projects.FirstOrDefault(p => p.Id == cart.CustomerProjectId);
        ReceiverName = cart.ReceiverName ?? "";
        _applyingCart = false;
        Recalculate();
    }

    /// <summary>Cập nhật tại chỗ từng dòng để ô đang chọn trên màn hình không bị dựng lại.</summary>
    private void ShowLines(CartDto cart)
    {
        for (var i = Lines.Count - 1; i >= 0; i--)
            if (cart.Lines.All(l => l.Id != Lines[i].Id)) Lines.RemoveAt(i);
        foreach (var line in cart.Lines)
        {
            if (Lines.FirstOrDefault(l => l.Id == line.Id) is { } shown) shown.Apply(line);
            else Lines.Add(new CartLineViewModel(this, line));
        }
    }

    private async Task ShowCustomerAsync(Guid? customerId)
    {
        Credit = null;
        Projects.Clear();
        Customer = customerId is { } id ? await api.GetCustomerAsync(id) : null;
        if (customerId is not { } known) return;
        Credit = await api.GetCustomerCreditAsync(known);
        foreach (var p in await api.GetCustomerProjectsAsync(known)) Projects.Add(p);
    }

    // Mặc định bán theo đơn vị nhỏ nhất có giá, thường là đơn vị gốc hoặc "cây".
    private static ProductUnitDto DefaultUnit(ProductSearchItem product) =>
        product.Units.FirstOrDefault(u => u.RetailPrice is not null) ?? product.Units[0];

    internal Task ChangeLineAsync(CartLineViewModel line, decimal? quantity, Guid? unitId) =>
        RunAsync(() => MutateCartAsync(() => api.ChangeCartLineAsync(line.Id, quantity, unitId)));

    [RelayCommand]
    private Task RemoveLineAsync(CartLineViewModel line) => RunAsync(() => MutateCartAsync(() => api.RemoveCartLineAsync(line.Id)));

    // ---------- Khách hàng ----------

    [RelayCommand]
    private Task SearchCustomersAsync() => RunAsync(async () =>
    {
        var list = await api.SearchCustomersAsync(CustomerSearchText);
        CustomerSuggestions.Clear();
        foreach (var c in list) CustomerSuggestions.Add(c);
    });

    /// <summary>Đổi khách: máy chủ tính lại giá theo nhóm/giá riêng của khách mới.</summary>
    [RelayCommand]
    private Task SelectCustomerAsync(CustomerDto? customer) => RunAsync(async () =>
    {
        await MutateCartAsync(() => api.ChangeCartCustomerAsync(customer is { IsWalkIn: false } ? customer.Id : null));
        CustomerSearchText = "";
        CustomerSuggestions.Clear();
    });

    /// <summary>Khách chưa có trong danh sách: thêm nhanh bằng tên và số điện thoại rồi chọn luôn cho đơn này.</summary>
    [RelayCommand]
    private Task QuickAddCustomerAsync() => RunAsync(async () =>
    {
        if (await Dialogs.AskCustomerAsync(CustomerSearchText) is not var (name, phone)) return;
        var customer = await api.QuickAddCustomerAsync(name, phone);
        await MutateCartAsync(() => api.ChangeCartCustomerAsync(customer.Id));
        CustomerSearchText = "";
        InfoMessage = $"Đã thêm khách {customer.Name} ({customer.Code}).";
    });

    partial void OnSelectedProjectChanged(CustomerProjectDto? value) => SaveDelivery();
    partial void OnReceiverNameChanged(string value) => SaveDelivery();

    private void SaveDelivery()
    {
        if (_applyingCart || _cart.OrderId is null) return;
        var (project, receiver) = (SelectedProject?.Id, string.IsNullOrWhiteSpace(ReceiverName) ? null : ReceiverName.Trim());
        if (project == _cart.CustomerProjectId && receiver == _cart.ReceiverName) return;
        _ = RunAsync(() => MutateCartAsync(() => api.SetCartDeliveryAsync(project, receiver)));
    }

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
    private Task OpenPaymentAsync() => RunAsync(async () =>
    {
        await CommitScannedAsync(focusScan: false);
        if (Lines.Count == 0) { ErrorMessage = "Đơn chưa có hàng."; return; }
        if (_cart.Lines.FirstOrDefault(l => l.Problem is not null) is { } bad)
        {
            ErrorMessage = $"{bad.ProductName}: {bad.Problem}. Xóa dòng này rồi thanh toán.";
            return;
        }
        Recalculate();
        IsPaying = true;
    });

    [RelayCommand]
    private void BackToCart() => IsPaying = false;

    [RelayCommand]
    private Task CheckoutAsync() => RunWithApprovalAsync(async approval =>
    {
        if (Lines.Count == 0) { ErrorMessage = "Đơn chưa có hàng."; return; }

        // Tiền thối không ghi vào thanh toán; trả kết hợp thì ghi 2 khoản (tiền mặt + chuyển khoản/ví), phần thiếu ghi nợ.
        var (cashPaid, electronicPaid) = SplitPayment();
        var payments = new List<CheckoutPayment>();
        if (cashPaid > 0) payments.Add(new CheckoutPayment(PaymentMethod.Cash, cashPaid));
        if (electronicPaid > 0) payments.Add(new CheckoutPayment(Method, electronicPaid));

        CheckoutResult result;
        await _cartGate.WaitAsync();
        try
        {
            result = await _checkoutKey.SendAsync(key => api.CheckoutAsync(new CheckoutRequest(Total, payments, approval), key));
        }
        catch (DomainException)
        {
            // Giá vừa đổi hoặc đơn không còn: hiện lại đúng đơn máy chủ đang giữ để thu ngân xem trước khi thu tiền
            await ShowCartAsync(await api.GetCartAsync());
            if (Lines.Count == 0) IsPaying = false;
            throw;
        }
        finally { _cartGate.Release(); }

        LastResult = result;
        var change = Change;
        var method = Method;
        await ShowCartAsync(CartDto.Empty);
        ResetInputs();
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

    // ---------- Xóa hết / treo đơn ----------

    /// <summary>Đăng xuất: xóa những gì đang hiện để người sau không thấy (đơn của ai vẫn ở máy chủ, đăng nhập lại là thấy).</summary>
    public void Reset()
    {
        _cart = CartDto.Empty;
        ShowLines(_cart);
        Customer = null;
        Credit = null;
        Projects.Clear();
        HeldOrders.Clear();
        LastResult = null;
        IsPaying = false;
        ErrorMessage = InfoMessage = null;
        ResetInputs();
    }

    /// <summary>Bỏ cả giỏ hàng. Máy chủ ghi lại toàn bộ hàng đã bỏ.</summary>
    [RelayCommand]
    private Task ClearAllAsync() => RunAsync(async () =>
    {
        await MutateCartAsync(() => api.ClearCartAsync());
        ResetInputs();
    });

    [RelayCommand]
    private Task HoldOrderAsync() => RunAsync(async () =>
    {
        await CommitScannedAsync(focusScan: true);
        if (Lines.Count == 0) return;
        await MutateCartAsync(() => api.HoldCartAsync());
        ResetInputs();
        await LoadHeldOrdersAsync();
        InfoMessage = "Đã treo đơn.";
    });

    /// <summary>Mở lại đơn treo. Đang có giỏ khác thì máy chủ tự treo giỏ đó.</summary>
    [RelayCommand]
    private Task ResumeOrderAsync(HeldOrder order) => RunAsync(async () =>
    {
        await CommitScannedAsync(focusScan: false);
        await MutateCartAsync(() => api.ResumeHeldOrderAsync(order.Id));
        ResetInputs();
        await LoadHeldOrdersAsync();
    });

    [RelayCommand]
    private Task DiscardOrderAsync(HeldOrder order) => RunAsync(async () =>
    {
        if (!await Dialogs.ConfirmAsync("Xóa đơn treo", $"Xóa đơn treo {order.Label}?", "Xóa đơn")) return;
        await api.DiscardHeldOrderAsync(order.Id);
        await LoadHeldOrdersAsync();
        InfoMessage = "Đã xóa đơn treo.";
    });

    /// <summary>Xóa các ô đang nhập trên máy (ô quét, tiền khách đưa), không đụng tới giỏ ở máy chủ.</summary>
    private void ResetInputs()
    {
        Scanned = null;
        ScanText = "";
        ProductSearchText = "";
        CustomerSearchText = "";
        MethodIndex = 0;
        CashReceived = 0;
        _syncingElectronic = true;
        ElectronicAmount = 0;
        _syncingElectronic = false;
        _electronicEdited = false;
        Recalculate();
    }
}
