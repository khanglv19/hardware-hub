using HardwareHub.Domain.Identity;

namespace HardwareHub.Application.Abstractions.Services;

public enum DocumentType
{
    SalesInvoice,    // HD
    PurchaseReceipt, // PN
    CustomerReceipt, // PT (phiếu thu)
    SupplierPayment, // PC (phiếu chi)
    SalesReturn,     // TH
    StockAdjustment, // DC
    Quotation,       // BG
    Delivery,        // GH
    StockCount,      // KK
    PurchaseReturn,  // TN (trả NCC)
}

/// <summary>Cấp số chứng từ tăng dần theo loại và năm: HD-2026-0001.</summary>
public interface IDocumentNumberGenerator
{
    Task<string> NextAsync(DocumentType type, DateTime at, CancellationToken ct);

    /// <summary>Mã danh mục tăng dần không theo năm: KH0001, NCC001.</summary>
    Task<string> NextCodeAsync(string prefix, int digits, CancellationToken ct);
}

/// <summary>Người dùng đang đăng nhập trên máy.</summary>
public interface ICurrentUser
{
    Guid UserId { get; }
    string DisplayName { get; }
    Role Roles { get; }
    decimal MaxDiscountPercent { get; }
    bool IsAuthenticated { get; }
    bool Can(Permission permission) => IsAuthenticated && RolePermissions.Has(Roles, permission);
}

/// <summary>Cấu hình cửa hàng do chủ đặt.</summary>
public sealed class StoreOptions
{
    public const string Section = "Store";
    public string Name { get; set; } = "Cửa hàng";
    public string? Address { get; set; }
    public string? Phone { get; set; }
    public string? BankInfo { get; set; }
    public string InvoiceFooter { get; set; } = "Cảm ơn quý khách!";
    public bool AllowNegativeStock { get; set; } = true;
    public long RoundingUnit { get; set; } = 1000;
    public int DefaultCustomerDebtDays { get; set; } = 30;
}

public interface IPasswordHasher
{
    string Hash(string password);
    bool Verify(string password, string hash);
}
