using HardwareHub.Application.Abstractions.Services;
using HardwareHub.Application.Cash;
using HardwareHub.Application.Catalog;
using HardwareHub.Application.Inventory;
using HardwareHub.Application.Purchasing;
using HardwareHub.Application.Sales;
using HardwareHub.Domain.Common;
using HardwareHub.Domain.Identity;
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
public sealed record ChangeCartLineRequest(decimal Quantity);

/// <param name="CustomerId">Bỏ trống = khách lẻ.</param>
public sealed record ChangeCartCustomerRequest(Guid? CustomerId);

public sealed record SetCartDeliveryRequest(Guid? CustomerProjectId, string? ReceiverName);

public sealed record CheckoutRequest(long ExpectedTotal, IReadOnlyList<CheckoutPayment> Payments, ApprovalCredentials? Approval = null);

public sealed record QuickAddCustomerRequest(string Name, string Phone);

// ---------- Web quản trị ----------

/// <param name="RefundFrom">Bắt buộc khi hóa đơn đã thu tiền.</param>
/// <param name="RefundShiftId">Ca có két trả tiền, khi lấy từ két.</param>
public sealed record CancelInvoiceRequest(string Reason, MoneySource? RefundFrom = null, Guid? RefundShiftId = null);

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

/// <param name="PaidFrom">Bắt buộc khi trả tiền mặt; lấy từ két thì kèm <paramref name="ShiftId"/> là ca có két đó.</param>
public sealed record ReceiveGoodsRequest(Guid SupplierId, IReadOnlyList<ReceiveLine> Lines, long FreightCost, string? SupplierReference,
    long PaidAmount, PaymentMethod? Method = null, MoneySource? PaidFrom = null, Guid? ShiftId = null);

/// <param name="ReceivedInto">Bắt buộc khi nhà cung cấp hoàn tiền mặt; bỏ vào két thì kèm <paramref name="ShiftId"/>.</param>
public sealed record SupplierReturnRequest(Guid SupplierId, IReadOnlyList<SupplierReturnLine> Lines, RefundMethod Method, string Reason,
    MoneySource? ReceivedInto = null, Guid? ShiftId = null);

public sealed record PaySupplierRequest(long Amount, PaymentMethod Method, string? Note = null, MoneySource? PaidFrom = null, Guid? ShiftId = null);

public sealed record WriteOffRequest(long Amount, string Reason);

public sealed record StartStockCountRequest(string? Scope = null, Guid? CategoryId = null, string? Search = null, bool OnlyInStock = false);

public sealed record StockCountEntriesRequest(IReadOnlyList<CountEntry> Entries);

public sealed record ApproveStockCountRequest(string? Note = null);

/// <param name="Password">Bắt buộc khi tạo mới; khi sửa, bỏ trống = giữ mật khẩu cũ.</param>
public sealed record UserRequest(string Username, string DisplayName, Role Roles, bool IsActive, string? Password, IReadOnlyList<Permission>? Permissions = null);

// ---------- Quầy ----------

public sealed record CustomerReturnRequest(Guid? InvoiceId, Guid? CustomerId, IReadOnlyList<ReturnLineRequest>? Lines, IReadOnlyList<FreeReturnLine>? FreeLines,
    long Fee, RefundMethod Method, string? Reason, ApprovalCredentials? Approval = null);

public sealed record CollectDebtRequest(Guid CustomerId, long Amount, PaymentMethod Method, string? Note = null);

public sealed record RecordExpenseRequest(long Amount, string Note);

public sealed record CancelExpenseRequest(string Reason);

public sealed record CloseShiftRequest(IReadOnlyList<CashCountLine> Count);

/// <summary>Thông tin cửa hàng in trên hóa đơn và tiền dự phòng mỗi ca.</summary>
public sealed record StoreProfile(string Name, string? Address, string? Phone, string? BankInfo, string InvoiceFooter, long CashFloat,
    long RoundingUnit = 1_000);

/// <summary>Hàng tìm theo mã, kèm giá đang bán của mọi đơn vị cho khách đang chọn.</summary>
/// <param name="UnitId">Đơn vị gắn với mã vạch; null = mã chung của mặt hàng.</param>
public sealed record ProductPrices(Application.Catalog.ProductSearchItem Product, Guid? UnitId, IReadOnlyDictionary<Guid, SalePrice> Prices);
