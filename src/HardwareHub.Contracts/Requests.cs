using HardwareHub.Application.Abstractions.Services;
using HardwareHub.Application.Cash;
using HardwareHub.Application.Catalog;
using HardwareHub.Application.Sales;
using HardwareHub.Domain.Common;
using HardwareHub.Domain.Pricing;
using HardwareHub.Domain.Sales;

namespace HardwareHub.Contracts;

// Nội dung app gửi lên API. Dữ liệu trả về dùng chung các DTO của lớp Application.
// Không yêu cầu nào mang theo giá bán hay giảm giá: máy chủ tự tính giá.

public sealed record SignInRequest(string Username, string Password);

public sealed record CreateOwnerRequest(string Username, string DisplayName, string Password);

public sealed record ChangePasswordRequest(string CurrentPassword, string NewPassword);

public sealed record AddCartItemRequest(Guid ProductId, Guid ProductUnitId, decimal Quantity);

/// <summary>Trường bỏ trống thì giữ nguyên.</summary>
public sealed record ChangeCartLineRequest(decimal? Quantity = null, Guid? ProductUnitId = null);

/// <param name="CustomerId">Bỏ trống = khách lẻ.</param>
public sealed record ChangeCartCustomerRequest(Guid? CustomerId);

public sealed record SetCartDeliveryRequest(Guid? CustomerProjectId, string? ReceiverName);

public sealed record CheckoutRequest(long ExpectedTotal, IReadOnlyList<CheckoutPayment> Payments, ApprovalCredentials? Approval = null);

public sealed record QuickAddCustomerRequest(string Name, string Phone);

// ---------- Web quản trị ----------

/// <param name="RefundFrom">Bắt buộc khi hóa đơn đã thu tiền.</param>
/// <param name="RefundShiftId">Ca có két trả tiền, khi lấy từ két.</param>
public sealed record CancelInvoiceRequest(string Reason, RefundSource? RefundFrom = null, Guid? RefundShiftId = null);

public sealed record NameRequest(string Name);

public sealed record CustomerProjectRequest(string Name, string? Address = null);

public sealed record ProductUpdateRequest(string Name, string? Aliases, string? Specification, Guid? CategoryId, Guid? BrandId,
    decimal MinStock, string? Location, bool SoldByWeight, bool AllowCutting, bool IsDiscontinued,
    IReadOnlyList<UnitEdit> Units, IReadOnlyList<string> NewBarcodes);

public sealed record ProductPricesRequest(IReadOnlyList<PriceChange> Prices, string? Reason = null);

public sealed record CustomerRequest(string? Code, string Name, string? Phone, string? Address, PriceTier Tier,
    long CreditLimit, int? MaxDebtDays, string? Note, bool IsActive = true);

public sealed record SupplierRequest(string? Code, string Name, string? Phone, string? Address, string? Note, bool IsActive = true);

public sealed record PromotionRequest(string Name, DateOnly StartDate, DateOnly EndDate, PromotionKind Kind, decimal Value,
    bool IsActive, IReadOnlyList<Guid> ProductIds);

public sealed record CustomerReturnRequest(Guid? InvoiceId, Guid? CustomerId, IReadOnlyList<ReturnLineRequest>? Lines, IReadOnlyList<FreeReturnLine>? FreeLines,
    long Fee, RefundMethod Method, string? Reason, ApprovalCredentials? Approval = null);

public sealed record CollectDebtRequest(Guid CustomerId, long Amount, PaymentMethod Method, string? Note = null);

public sealed record RecordExpenseRequest(long Amount, string Note);

public sealed record CloseShiftRequest(IReadOnlyList<CashCountLine> Count);

/// <summary>Thông tin cửa hàng in trên hóa đơn và tiền dự phòng mỗi ca.</summary>
public sealed record StoreProfile(string Name, string? Address, string? Phone, string? BankInfo, string InvoiceFooter, long CashFloat);

/// <summary>Hàng tìm theo mã, kèm giá đang bán của mọi đơn vị cho khách đang chọn.</summary>
/// <param name="UnitId">Đơn vị gắn với mã vạch; null = mã chung của mặt hàng.</param>
public sealed record ProductPrices(Application.Catalog.ProductSearchItem Product, Guid? UnitId, IReadOnlyDictionary<Guid, SalePrice> Prices);
