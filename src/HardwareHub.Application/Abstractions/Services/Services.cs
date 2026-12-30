using HardwareHub.Domain.Cash;
using HardwareHub.Domain.Identity;
using HardwareHub.Domain.Pricing;

namespace HardwareHub.Application.Abstractions.Services;

public enum DocumentType
{
    SalesInvoice,    // HD
    PurchaseReceipt, // PN
    CustomerReceipt, // PT (phiếu thu)
    SupplierPayment, // PC (phiếu chi)
    SalesReturn,     // TH
    StockCount,      // KK
    PurchaseReturn,  // TN (trả NCC)
    CounterOrder,    // DQ (đơn tại quầy, theo ngày)
    PettyCash,       // CV (chi vặt)
}

/// <summary>Cấp số chứng từ tăng dần theo loại và năm (PN-2026-0001); hóa đơn bán theo ngày: 20261220.0001.</summary>
public interface IDocumentNumberGenerator
{
    Task<string> NextAsync(DocumentType type, DateTime at, CancellationToken ct);

    /// <summary>Mã danh mục tăng dần không theo năm: KH0001, NCC001.</summary>
    Task<string> NextCodeAsync(string prefix, int digits, CancellationToken ct);
}

/// <summary>Người đang thực hiện thao tác.</summary>
public interface ICurrentUser
{
    Guid UserId { get; }
    string DisplayName { get; }
    Role Roles { get; }
    bool IsAuthenticated { get; }
    /// <summary>Phiên đăng nhập qua API; null khi không đi qua API.</summary>
    Guid? SessionId => null;
    bool Can(Permission permission) => IsAuthenticated && RolePermissions.Has(Roles, permission);
}

/// <summary>Cấu hình cửa hàng do chủ đặt, lưu trong cơ sở dữ liệu để app tính tiền và web dùng chung.</summary>
public sealed class StoreOptions
{
    public const string Section = "Store";
    public string Name { get; set; } = "Cửa hàng";
    public string? Address { get; set; }
    public string? Phone { get; set; }
    public string? BankInfo { get; set; }
    public string InvoiceFooter { get; set; } = "Cảm ơn quý khách!";
    public bool AllowNegativeStock { get; set; } = true;
    /// <summary>Tổng hóa đơn làm tròn đến bội số này (đồng).</summary>
    public long RoundingUnit { get; set; } = 1000;
    /// <summary>Đơn giá từ mức này trở lên làm tròn theo <see cref="PriceUnitAbove"/>, thấp hơn thì theo <see cref="PriceUnitBelow"/>.</summary>
    public long PriceRoundingThreshold { get; set; } = 100_000;
    public long PriceUnitAbove { get; set; } = 1_000;
    public long PriceUnitBelow { get; set; } = 100;
    public int DefaultCustomerDebtDays { get; set; } = 30;

    /// <summary>Tiền dự phòng (tiền lẻ để thối) để lại trong két mỗi ca.</summary>
    public long CashFloat { get; set; } = 1_765_000;

    // Mức đánh dấu ca cần xem lại
    public long FlagVarianceAmount { get; set; } = 50_000;
    public int FlagRemovalCount { get; set; } = 5;
    public int FlagQuickReturnMinutes { get; set; } = 30;

    public PriceRounding Rounding() => new(PriceRoundingThreshold, PriceUnitAbove, PriceUnitBelow, RoundingUnit);
    public ShiftReviewRules ReviewRules() => new(FlagVarianceAmount, FlagRemovalCount, FlagQuickReturnMinutes);
}

public interface IPasswordHasher
{
    string Hash(string password);
    bool Verify(string password, string hash);
    /// <summary>Mã băm dùng thuật toán hoặc thông số cũ: nên băm lại khi người dùng đăng nhập đúng.</summary>
    bool NeedsRehash(string hash);
}

public sealed class BackupOptions
{
    public const string Section = "Backup";
    /// <summary>Thư mục SQL Server ghi được (dịch vụ SQL chạy bằng tài khoản riêng, không ghi được vào thư mục người dùng).</summary>
    public string Folder { get; set; } = @"C:\HardwareHub\Backup";
    public int KeepDays { get; set; } = 30;
    public int IntervalHours { get; set; } = 24;
}

public sealed record BackupInfo(string Path, DateTime CreatedAt, long SizeBytes);

/// <summary>Sao lưu toàn bộ CSDL ra file .bak (BACKUP DATABASE của SQL Server).</summary>
public interface IBackupService
{
    Task<BackupInfo> BackupAsync(CancellationToken ct);
    Task<IReadOnlyList<BackupInfo>> ListAsync(CancellationToken ct);
    /// <summary>Sao lưu nếu bản mới nhất đã cũ hơn chu kỳ cài đặt; chưa tới lúc thì trả null.</summary>
    Task<BackupInfo?> BackupIfDueAsync(CancellationToken ct);
}
