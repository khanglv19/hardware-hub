using System.Globalization;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using HardwareHub.Application.Abstractions;
using HardwareHub.Application.Cash;
using HardwareHub.Application.Catalog;
using HardwareHub.Application.Debts;
using HardwareHub.Application.Identity;
using HardwareHub.Application.Partners;
using HardwareHub.Application.Sales;
using HardwareHub.Domain.Common;

namespace HardwareHub.Contracts;

/// <summary>Không gọi được máy chủ (dịch vụ tắt, đang khởi động, hết giờ chờ). Với thao tác ghi tiền: chưa biết đã ghi hay chưa, gửi lại đúng khóa cũ.</summary>
public sealed class ServerUnavailableException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>Phiên hết hạn hoặc bị quản trị kết thúc: phải đăng nhập lại.</summary>
public sealed class SessionExpiredException(string message) : Exception(message);

/// <summary>
/// Cách duy nhất app tính tiền nói chuyện với máy chủ. Lỗi máy chủ trả về được đổi lại thành đúng loại lỗi nghiệp vụ
/// (<see cref="DomainException"/>, <see cref="ApprovalRequiredException"/>...) nên màn hình xử lý như khi gọi trực tiếp.
/// </summary>
public sealed class HardwareHubClient(HttpClient http)
{
    private static readonly JsonSerializerOptions Json = ApiProtocol.CreateJsonOptions();
    private string? _token;

    // ---------- Phiên ----------
    public async Task<bool> IsSetupRequiredAsync(CancellationToken ct = default) => (await GetAsync<SetupState>("setup", ct)).Required;

    /// <summary>Máy chủ có trả lời không. Hỏi một việc có đọc CSDL nên SQL Server tắt cũng là không.</summary>
    public async Task<bool> IsReachableAsync(TimeSpan timeout)
    {
        using var limit = new CancellationTokenSource(timeout);
        try
        {
            await IsSetupRequiredAsync(limit.Token);
            return true;
        }
        catch (Exception) { return false; } // trả lời sai, từ chối hay quá giờ đều như nhau với người đứng quầy
    }

    public async Task<SignedInUser> CreateOwnerAsync(CreateOwnerRequest request, CancellationToken ct = default) =>
        Remember(await SendAsync<SignInResult>(HttpMethod.Post, "setup", request, ct: ct));

    public async Task<SignedInUser> SignInAsync(string username, string password, CancellationToken ct = default) =>
        Remember(await SendAsync<SignInResult>(HttpMethod.Post, "session", new SignInRequest(username, password), ct: ct));

    /// <summary>Quên phiên trên máy này kể cả khi không báo được cho máy chủ.</summary>
    public async Task SignOutAsync(CancellationToken ct = default)
    {
        if (_token is null) return;
        try { await SendAsync(HttpMethod.Delete, "session", ct: ct); }
        finally { _token = null; }
    }

    public Task ChangePasswordAsync(string currentPassword, string newPassword, CancellationToken ct = default) =>
        SendAsync(HttpMethod.Put, "session/password", new ChangePasswordRequest(currentPassword, newPassword), ct: ct);

    public Task<StoreProfile> GetStoreAsync(CancellationToken ct = default) => GetAsync<StoreProfile>("store", ct);

    // ---------- Giỏ hàng và đơn treo ----------
    public Task<CartDto> GetCartAsync(CancellationToken ct = default) => GetAsync<CartDto>("cart", ct);

    public Task<CartDto> AddCartItemAsync(Guid productId, Guid productUnitId, decimal quantity, CancellationToken ct = default) =>
        SendAsync<CartDto>(HttpMethod.Post, "cart/items", new AddCartItemRequest(productId, productUnitId, quantity), ct: ct);

    public Task<CartDto> ChangeCartLineAsync(Guid lineId, decimal quantity, CancellationToken ct = default) =>
        SendAsync<CartDto>(HttpMethod.Patch, $"cart/items/{lineId}", new ChangeCartLineRequest(quantity), ct: ct);

    public Task<CartDto> RemoveCartLineAsync(Guid lineId, CancellationToken ct = default) => SendAsync<CartDto>(HttpMethod.Delete, $"cart/items/{lineId}", ct: ct);

    public Task<CartDto> ChangeCartCustomerAsync(Guid? customerId, CancellationToken ct = default) =>
        SendAsync<CartDto>(HttpMethod.Put, "cart/customer", new ChangeCartCustomerRequest(customerId), ct: ct);

    public Task<CartDto> SetCartDeliveryAsync(Guid? customerProjectId, string? receiverName, CancellationToken ct = default) =>
        SendAsync<CartDto>(HttpMethod.Put, "cart/delivery", new SetCartDeliveryRequest(customerProjectId, receiverName), ct: ct);

    public Task<CartDto> ClearCartAsync(CancellationToken ct = default) => SendAsync<CartDto>(HttpMethod.Delete, "cart", ct: ct);
    public Task<CartDto> HoldCartAsync(CancellationToken ct = default) => SendAsync<CartDto>(HttpMethod.Post, "cart/hold", ct: ct);

    public Task<CheckoutResult> CheckoutAsync(CheckoutRequest request, string idempotencyKey, CancellationToken ct = default) =>
        SendAsync<CheckoutResult>(HttpMethod.Post, "cart/checkout", request, idempotencyKey, ct);

    public Task<IReadOnlyList<CartDto>> GetHeldOrdersAsync(CancellationToken ct = default) => GetAsync<IReadOnlyList<CartDto>>("held-orders", ct);
    public Task<CartDto> ResumeHeldOrderAsync(Guid orderId, CancellationToken ct = default) => SendAsync<CartDto>(HttpMethod.Post, $"held-orders/{orderId}/resume", ct: ct);
    public Task DiscardHeldOrderAsync(Guid orderId, CancellationToken ct = default) => SendAsync(HttpMethod.Delete, $"held-orders/{orderId}", ct: ct);

    // ---------- Hàng và khách ----------
    public Task<IReadOnlyList<ProductSearchItem>> SearchProductsAsync(string text, int take = 15, CancellationToken ct = default) =>
        GetAsync<IReadOnlyList<ProductSearchItem>>($"products?search={Escape(text)}&take={take}", ct);

    /// <summary>Tìm theo mã vạch hoặc mã hàng kèm giá bán; null = không có mã này.</summary>
    public async Task<ProductPrices?> ScanAsync(string code, Guid? customerId = null, CancellationToken ct = default)
    {
        try { return await GetAsync<ProductPrices>($"products/scan?code={Escape(code)}{(customerId is { } id ? $"&customerId={id}" : "")}", ct); }
        catch (RemoteNotFoundException) { return null; }
    }

    /// <summary>Tra cứu ở quầy: tìm theo mã, tên, tên gọi khác hoặc mã vạch, kèm giá bán và cả hàng ngừng bán. Bỏ trống thì liệt kê hết.</summary>
    public Task<IReadOnlyList<ProductPrices>> LookupProductsAsync(string text, Guid? categoryId = null, int skip = 0, int take = 50, CancellationToken ct = default) =>
        GetAsync<IReadOnlyList<ProductPrices>>($"products/lookup?search={Escape(text)}&skip={skip}&take={take}{(categoryId is { } id ? $"&categoryId={id}" : "")}", ct);

    public Task<ProductInfoDto> GetProductInfoAsync(Guid id, CancellationToken ct = default) => GetAsync<ProductInfoDto>($"products/{id}/info", ct);
    public Task<IReadOnlyList<NamedItem>> GetCategoriesAsync(CancellationToken ct = default) => GetAsync<IReadOnlyList<NamedItem>>("products/categories", ct);

    public Task<IReadOnlyList<CustomerDto>> SearchCustomersAsync(string text, int take = 15, CancellationToken ct = default) =>
        GetAsync<IReadOnlyList<CustomerDto>>($"customers?search={Escape(text)}&take={take}", ct);

    public Task<CustomerDto> GetCustomerAsync(Guid id, CancellationToken ct = default) => GetAsync<CustomerDto>($"customers/{id}", ct);
    public Task<CustomerCreditDto> GetCustomerCreditAsync(Guid id, CancellationToken ct = default) => GetAsync<CustomerCreditDto>($"customers/{id}/credit", ct);
    public Task<IReadOnlyList<CustomerProjectDto>> GetCustomerProjectsAsync(Guid id, CancellationToken ct = default) =>
        GetAsync<IReadOnlyList<CustomerProjectDto>>($"customers/{id}/projects", ct);

    public Task<CustomerDto> QuickAddCustomerAsync(string name, string phone, CancellationToken ct = default) =>
        SendAsync<CustomerDto>(HttpMethod.Post, "customers/quick", new QuickAddCustomerRequest(name, phone), ct: ct);

    // ---------- Hóa đơn, trả hàng ----------
    public Task<IReadOnlyList<InvoiceListItem>> SearchInvoicesAsync(DateOnly from, DateOnly to, string? number = null, Guid? customerId = null, int take = 50, CancellationToken ct = default) =>
        GetAsync<IReadOnlyList<InvoiceListItem>>($"invoices?from={Day(from)}&to={Day(to)}&take={take}"
            + (string.IsNullOrWhiteSpace(number) ? "" : $"&number={Escape(number)}") + (customerId is { } id ? $"&customerId={id}" : ""), ct);

    /// <summary>Ghi nhận một lần in; từ lần thứ hai hóa đơn có chữ "Bản in lại".</summary>
    public Task<PrintableInvoice> PrintInvoiceAsync(Guid id, CancellationToken ct = default) => SendAsync<PrintableInvoice>(HttpMethod.Post, $"invoices/{id}/print", ct: ct);
    public Task<ReturnableInvoiceDto> GetReturnableInvoiceAsync(Guid id, CancellationToken ct = default) => GetAsync<ReturnableInvoiceDto>($"invoices/{id}/returnable", ct);

    public Task<SalesReturnResult> CreateReturnAsync(CustomerReturnRequest request, string idempotencyKey, CancellationToken ct = default) =>
        SendAsync<SalesReturnResult>(HttpMethod.Post, "returns", request, idempotencyKey, ct);

    public Task<IReadOnlyList<ReturnListItem>> GetReturnsAsync(DateOnly from, DateOnly to, CancellationToken ct = default) =>
        GetAsync<IReadOnlyList<ReturnListItem>>($"returns?from={Day(from)}&to={Day(to)}", ct);

    // ---------- Thu nợ ----------
    public Task<IReadOnlyList<DebtorDto>> GetDebtorsAsync(string? search = null, bool onlyWithDebt = true, CancellationToken ct = default) =>
        GetAsync<IReadOnlyList<DebtorDto>>($"customer-debts?search={Escape(search ?? "")}&onlyWithDebt={(onlyWithDebt ? "true" : "false")}", ct);

    public Task<IReadOnlyList<OpenDebtItemDto>> GetOpenDebtItemsAsync(Guid customerId, CancellationToken ct = default) =>
        GetAsync<IReadOnlyList<OpenDebtItemDto>>($"customer-debts/{customerId}/items", ct);

    public Task<CollectDebtResult> CollectDebtAsync(CollectDebtRequest request, string idempotencyKey, CancellationToken ct = default) =>
        SendAsync<CollectDebtResult>(HttpMethod.Post, "debt-receipts", request, idempotencyKey, ct);

    public Task<DebtPaymentDto> GetDebtReceiptAsync(Guid id, CancellationToken ct = default) => GetAsync<DebtPaymentDto>($"debt-receipts/{id}", ct);

    // ---------- Ca và kết toán ----------
    /// <summary>Lấy ca đang mở của mình, chưa có thì mở ca mới.</summary>
    public Task<OpenShiftDto> EnsureShiftAsync(CancellationToken ct = default) => SendAsync<OpenShiftDto>(HttpMethod.Put, "shifts/current", ct: ct);

    public Task<IReadOnlyList<ShiftExpenseDto>> GetMyExpensesAsync(CancellationToken ct = default) =>
        GetAsync<IReadOnlyList<ShiftExpenseDto>>("shifts/current/expenses", ct);

    public Task<ShiftExpenseDto> RecordExpenseAsync(long amount, string note, string idempotencyKey, CancellationToken ct = default) =>
        SendAsync<ShiftExpenseDto>(HttpMethod.Post, "shifts/current/expenses", new RecordExpenseRequest(amount, note), idempotencyKey, ct);

    public Task CancelExpenseAsync(string number, string reason, string idempotencyKey, CancellationToken ct = default) =>
        SendAsync(HttpMethod.Post, $"shifts/current/expenses/{Escape(number)}/cancel", new CancelExpenseRequest(reason), idempotencyKey, ct);

    /// <summary>Gửi số tiền đếm được; doanh thu và chênh lệch chỉ có trong kết quả trả về.</summary>
    public Task<CloseOutDto> CloseShiftAsync(IReadOnlyList<CashCountLine> count, string idempotencyKey, CancellationToken ct = default) =>
        SendAsync<CloseOutDto>(HttpMethod.Post, "shifts/current/close", new CloseShiftRequest(count), idempotencyKey, ct);

    // ---------- Gửi yêu cầu ----------
    private sealed record SetupState(bool Required);
    private sealed record Problem(string? Detail, string? Code);

    private sealed class RemoteNotFoundException(string message) : DomainException(message);

    private static string Escape(string text) => Uri.EscapeDataString(text);
    private static string Day(DateOnly day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private SignedInUser Remember(SignInResult result)
    {
        _token = result.Token;
        return result.User;
    }

    private Task<T> GetAsync<T>(string path, CancellationToken ct) => SendAsync<T>(HttpMethod.Get, path, ct: ct);

    private async Task<T> SendAsync<T>(HttpMethod method, string path, object? body = null, string? idempotencyKey = null, CancellationToken ct = default)
    {
        using var response = await SendCoreAsync(method, path, body, idempotencyKey, ct);
        return await response.Content.ReadFromJsonAsync<T>(Json, ct) ?? throw new InvalidDataException($"Máy chủ trả về nội dung trống ({path}).");
    }

    private async Task SendAsync(HttpMethod method, string path, object? body = null, string? idempotencyKey = null, CancellationToken ct = default) =>
        (await SendCoreAsync(method, path, body, idempotencyKey, ct)).Dispose();

    private async Task<HttpResponseMessage> SendCoreAsync(HttpMethod method, string path, object? body, string? idempotencyKey, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(method, $"{ApiProtocol.BasePath}/{path}");
        if (_token is not null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _token);
        if (idempotencyKey is not null) request.Headers.Add(ApiProtocol.IdempotencyHeader, idempotencyKey);
        if (body is not null) request.Content = JsonContent.Create(body, body.GetType(), options: Json);

        HttpResponseMessage response;
        try
        {
            response = await http.SendAsync(request, ct);
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException && !ct.IsCancellationRequested)
        {
            throw new ServerUnavailableException("Không kết nối được máy chủ HardwareHub trên máy này. Đợi một chút rồi bấm lại.", ex);
        }
        if (response.IsSuccessStatusCode) return response;
        using (response) throw await ToExceptionAsync(response, ct);
    }

    private static async Task<Exception> ToExceptionAsync(HttpResponseMessage response, CancellationToken ct)
    {
        Problem? problem = null;
        try { problem = await response.Content.ReadFromJsonAsync<Problem>(Json, ct); }
        catch (Exception ex) when (ex is JsonException or NotSupportedException) { }
        var message = problem?.Detail ?? $"Máy chủ trả về lỗi {(int)response.StatusCode}.";
        return problem?.Code switch
        {
            ApiErrorCodes.Validation => new ValidationException([message]),
            ApiErrorCodes.ApprovalRequired => new ApprovalRequiredException(message),
            ApiErrorCodes.Forbidden => new ForbiddenException(message),
            ApiErrorCodes.NotFound => new RemoteNotFoundException(message),
            ApiErrorCodes.Rule or ApiErrorCodes.Conflict => new DomainException(message),
            ApiErrorCodes.Unauthenticated => new SessionExpiredException(message),
            ApiErrorCodes.Starting => new ServerUnavailableException(message),
            _ => new HttpRequestException(message, null, response.StatusCode),
        };
    }
}
