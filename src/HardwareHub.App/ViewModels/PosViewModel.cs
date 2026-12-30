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
using HardwareHub.Contracts;
using HardwareHub.Domain.Common;
using HardwareHub.Domain.Pricing;

namespace HardwareHub.App.ViewModels;

/// <summary>
/// Một dòng trong giỏ hàng. Giá và thành tiền do máy chủ tính; ở đây chỉ đổi được số lượng,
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
        Apply(line);
    }

    public Guid Id => _line.Id;
    public Guid ProductId => _line.ProductId;
    public string Name => _line.ProductName;
    public string Code => _line.ProductCode;
    private CartUnitDto Unit => _line.Units.First(u => u.Id == _line.ProductUnitId);
    public string UnitName => Unit.Name;

    [ObservableProperty] public partial double Quantity { get; set; }

    public string UnitPriceText => _line.Problem is null ? Format.Money(_line.UnitPrice) : "—";
    public string AmountText => Format.Money(_line.Amount);
    public string BaseQuantityText => Unit.IsBase ? "" : $"= {Format.Quantity(_line.Quantity * Unit.Factor)} {_line.BaseUnit}";
    public string PriceSourceText => _line.Problem ?? _line.Source switch
    {
        PriceSource.Customer => "giá riêng",
        PriceSource.Tier => "giá nhóm",
        PriceSource.Promotion => $"giá KM (gốc {Format.Money(_line.RegularPrice)})",
        _ => "giá lẻ",
    };

    /// <summary>Hiện đúng những gì máy chủ đang lưu (cũng dùng để trả lại giá trị cũ khi thao tác bị từ chối).</summary>
    internal void Apply(CartLineDto line)
    {
        _applying = true;
        _line = line;
        Quantity = (double)line.Quantity;
        _applying = false;
        OnPropertyChanged(nameof(UnitPriceText));
        OnPropertyChanged(nameof(AmountText));
        OnPropertyChanged(nameof(BaseQuantityText));
        OnPropertyChanged(nameof(PriceSourceText));
    }

    partial void OnQuantityChanged(double value)
    {
        if (_applying) return;
        // Ô số bị xóa trắng hoặc về 0: muốn bỏ hàng thì bấm nút xóa dòng
        if (double.IsNaN(value) || value <= 0) { Apply(_line); return; }
        if ((decimal)value != _line.Quantity) _ = _owner.ChangeLineAsync(this, (decimal)value);
    }
}

/// <summary>
/// Hàng vừa quét, hiện ở khung chờ dưới ô quét mã. Máy chủ đã giữ hàng này trong giỏ và ghi nhật ký ngay lúc quét,
/// nhưng danh sách hàng chưa hiện nó cho tới khi thu ngân Enter hoặc quét hàng khác.
/// </summary>
/// <param name="held">Số lượng đang chờ mà máy chủ đã cộng vào dòng.</param>
/// <param name="before">Số lượng đã có trong danh sách trước khi quét, để số vừa gõ cộng thêm vào.</param>
public sealed partial class ScannedItem(ProductSearchItem product, ProductUnitDto unit, CartLineDto line, decimal held, decimal before) : ObservableObject
{
    private CartLineDto _line = line;

    public ProductSearchItem Product { get; } = product;
    public Guid ProductUnitId => unit.Id;
    public Guid LineId => _line.Id;
    public decimal Held { get; } = held;
    public decimal Before { get; set; } = before;
    public string PriceText => _line.Problem ?? $"{Format.Money(_line.UnitPrice)} / {unit.Name}";

    /// <summary>Nhận lại dòng mới nhất của máy chủ, ví dụ giá đổi theo khách vừa chọn.</summary>
    internal void Update(CartLineDto line)
    {
        _line = line;
        OnPropertyChanged(nameof(PriceText));
    }

    /// <summary>Phần của dòng này đã nằm trong danh sách, không tính số đang chờ; null là chưa có gì.</summary>
    internal CartLineDto? ShownPart(CartLineDto line) =>
        Before <= 0 ? null
        : line with { Quantity = Before, Amount = (long)Math.Round(line.UnitPrice * Before, MidpointRounding.AwayFromZero) };
    public string StockText => $"Tồn {Format.Quantity(Product.OnHand)} {Product.BaseUnit}";

    /// <summary>Số lượng đang gõ; để trống thì tính là 1.</summary>
    [ObservableProperty] public partial string QuantityText { get; set; } = held == 1 ? "" : held.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);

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
    /// <summary>Phần số phía sau của mã đơn, bỏ năm tháng ngày: DQ20261227.0012 → 0012.</summary>
    public string ShortNumber => ShortNumberOf(Order);
    public string Label => $"{ShortNumber} · {Order.HeldAt:HH:mm} · {Order.CustomerName} · {Order.Lines.Count} dòng · {Format.Money(Order.Total)}";

    internal static string ShortNumberOf(CartDto order) => order.Number is { } n ? n[(n.LastIndexOf('.') + 1)..] : "";
}

public sealed partial class PosViewModel(HardwareHubClient api, PrintService printer, PrintingOptions printing, StoreOptions store, UserSession session) : ViewModelBase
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

    /// <summary>Số dòng trong giỏ ở máy chủ, tính cả hàng đang chờ ở khung quét.</summary>
    public int CartLineCount => _cart.Lines.Count;

    public override string? UnfinishedWork =>
        IsPaying ? "Bán hàng: đang ở màn hình thanh toán"
        : CartLineCount > 0 ? $"Bán hàng: giỏ hàng đang có {CartLineCount} dòng chưa thanh toán"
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

    /// <summary>
    /// Tính lại tổng đơn, phần khách trả và tiền thối. Tổng đơn lấy nguyên của máy chủ; riêng lúc còn hàng ở khung chờ thì
    /// chỉ cộng những dòng đang hiện trên danh sách. Thanh toán luôn đưa hàng chờ lên trước nên số thu tiền là của máy chủ.
    /// </summary>
    private void Recalculate()
    {
        if (Scanned is null) (Subtotal, Total) = (_cart.Subtotal, _cart.Total);
        else
        {
            Subtotal = ShownLines(_cart).Sum(l => l.Amount);
            Total = store.Rounding().Total(new Money(Subtotal)).Amount;
        }
        var rounding = Total - Subtotal;
        RoundingText = rounding > 0 ? "+" + Format.Money(rounding) : Format.Money(rounding);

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
        await CommitScannedAsync(focusScan: false);
        await AddScannedAsync(product, DefaultUnit(product), qty);
        ProductSearchText = "";
        ProductSuggestions.Clear();
        FocusRequested?.Invoke("quantity");
    });

    /// <summary>
    /// Quét mã vạch (camera hoặc máy quét) hoặc gõ mã 6 số rồi Enter/OK: hàng hiện ở khung chờ để sửa số lượng.
    /// Enter lần nữa, hoặc quét hàng khác, thì hàng đang chờ lên danh sách.
    /// Muốn xem giá mà không bán thì dùng màn hình Tra cứu.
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
        await AddScannedAsync(product, unit, 1);
        ScanText = "";
        FocusRequested?.Invoke("quantity");
    });

    /// <summary>Gửi hàng lên giỏ ở máy chủ để có giá và nhật ký, rồi để ở khung chờ.</summary>
    private Task AddScannedAsync(ProductSearchItem product, ProductUnitDto unit, decimal quantity) => MutateCartAsync(async () =>
    {
        var before = FindLine(_cart, unit.Id)?.Quantity ?? 0;
        var cart = await api.AddCartItemAsync(product.Id, unit.Id, quantity);
        // Đặt trước khi vẽ lại danh sách để hàng đang chờ không nháy lên đó
        if (FindLine(cart, unit.Id) is { } line) Scanned = new ScannedItem(product, unit, line, quantity, before);
        return cart;
    });

    private static CartLineDto? FindLine(CartDto cart, Guid unitId) => cart.Lines.FirstOrDefault(l => l.ProductUnitId == unitId);

    /// <summary>Đưa hàng đang chờ lên danh sách với số lượng đã gõ; chưa gõ thì là 1.</summary>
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
            else
            {
                ShowLines(_cart);
                Recalculate();
            }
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
    /// Enter ở ô số lượng. Trống hoặc là số lượng: hàng lên danh sách. Là mã hàng (máy quét gõ vào ô này): hàng đang chờ
    /// lên danh sách với số lượng 1 rồi hiện hàng mới quét.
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
        await MutateCartAsync(async () =>
        {
            var cart = await (item.Before > 0 ? api.ChangeCartLineAsync(item.LineId, item.Before) : api.RemoveCartLineAsync(item.LineId));
            Scanned = null;
            return cart;
        });
        FocusRequested?.Invoke("scan");
    });

    /// <summary>Mở màn hình bán hàng: chưa có ca thì tự mở với tiền dự phòng, rồi lấy lại giỏ và đơn treo đang có ở máy chủ.</summary>
    public Task LoadAsync() => RunAsync(async () =>
    {
        session.ShiftOpened((await api.EnsureShiftAsync()).OpenedAt);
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
            Recalculate();
            throw;
        }
        finally { _cartGate.Release(); }
    }

    private async Task ShowCartAsync(CartDto cart)
    {
        var customerChanged = cart.CustomerId != Customer?.Id;
        _cart = cart;
        if (Scanned is { } scanned)
        {
            if (FindLine(cart, scanned.ProductUnitId) is { } line) scanned.Update(line);
            else Scanned = null;
        }
        ShowLines(cart);
        if (customerChanged) await ShowCustomerAsync(cart.CustomerId);

        _applyingCart = true;
        SelectedProject = Projects.FirstOrDefault(p => p.Id == cart.CustomerProjectId);
        ReceiverName = cart.ReceiverName ?? "";
        _applyingCart = false;
        Recalculate();
    }

    /// <summary>
    /// Hiện giỏ lên danh sách, trừ phần hàng còn ở khung chờ. Cập nhật tại chỗ từng dòng để ô đang chọn trên màn hình không bị dựng lại.
    /// </summary>
    private void ShowLines(CartDto cart)
    {
        var lines = ShownLines(cart);
        for (var i = Lines.Count - 1; i >= 0; i--)
            if (lines.All(l => l.Id != Lines[i].Id)) Lines.RemoveAt(i);
        foreach (var line in lines)
        {
            if (Lines.FirstOrDefault(l => l.Id == line.Id) is { } shown) shown.Apply(line);
            else Lines.Add(new CartLineViewModel(this, line));
        }
    }

    /// <summary>Các dòng của giỏ, trừ phần hàng còn ở khung chờ.</summary>
    private List<CartLineDto> ShownLines(CartDto cart) =>
        cart.Lines.Select(l => Scanned is { } s && s.LineId == l.Id ? s.ShownPart(l) : l).OfType<CartLineDto>().ToList();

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

    /// <summary>Đổi số lượng trên danh sách; mặt hàng này đang có thêm ở khung chờ thì phần chờ giữ nguyên.</summary>
    internal Task ChangeLineAsync(CartLineViewModel line, decimal quantity) => RunAsync(() => MutateCartAsync(async () =>
    {
        var waiting = WaitingIn(line);
        var cart = await api.ChangeCartLineAsync(line.Id, quantity + (waiting?.Held ?? 0));
        if (waiting is not null) waiting.Before = quantity;
        return cart;
    }));

    /// <summary>Xóa cả dòng để nhật ký ghi đúng là xóa, rồi thêm lại phần còn ở khung chờ nếu có.</summary>
    [RelayCommand]
    private Task RemoveLineAsync(CartLineViewModel line) => RunAsync(() => MutateCartAsync(async () =>
    {
        var waiting = WaitingIn(line);
        var cart = await api.RemoveCartLineAsync(line.Id);
        if (waiting is null) return cart;
        waiting.Before = 0;
        return await api.AddCartItemAsync(waiting.Product.Id, waiting.ProductUnitId, waiting.Held);
    }));

    private ScannedItem? WaitingIn(CartLineViewModel line) => Scanned is { } s && s.LineId == line.Id ? s : null;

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
        var number = HeldOrder.ShortNumberOf(_cart);
        await MutateCartAsync(() => api.HoldCartAsync());
        ResetInputs();
        await LoadHeldOrdersAsync();
        InfoMessage = $"Đã treo đơn {number}.";
    });

    /// <summary>Mở lại đơn treo. Đang có giỏ khác thì máy chủ tự treo giỏ đó.</summary>
    [RelayCommand]
    private Task ResumeOrderAsync(HeldOrder order) => RunAsync(async () =>
    {
        await CommitScannedAsync(focusScan: false);
        await MutateCartAsync(() => api.ResumeHeldOrderAsync(order.Id));
        ResetInputs();
        await LoadHeldOrdersAsync();
        InfoMessage = $"Đã lấy lại đơn {order.ShortNumber}.";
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
