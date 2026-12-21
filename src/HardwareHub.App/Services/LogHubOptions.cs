using Serilog.Events;

namespace HardwareHub.App.Services;

/// <summary>
/// Cấu hình gửi log sang LogHub (hệ thống log tập trung). Để trống ApiKey thì không gửi, chỉ ghi file như trước.
/// Không ghi API key vào repo: điền trong appsettings.json ở máy cửa hàng hoặc qua biến môi trường LogHub__ApiKey.
/// </summary>
public sealed class LogHubOptions
{
    public const string Section = "LogHub";

    /// <summary>Địa chỉ LogHub, vd http://localhost:5080 (LogHub chạy cùng máy) hoặc http://192.168.1.10:5080.</summary>
    public string? ServerUrl { get; set; }

    /// <summary>API key tạo trên màn hình "Ứng dụng &amp; API key" của LogHub (bắt đầu bằng lh_live_ hoặc lh_test_).</summary>
    public string? ApiKey { get; set; }

    /// <summary>Mức thấp nhất gửi sang LogHub. Mặc định Information để không gửi log Debug.</summary>
    public LogEventLevel MinimumLevel { get; set; } = LogEventLevel.Information;

    public bool IsConfigured => !string.IsNullOrWhiteSpace(ServerUrl) && !string.IsNullOrWhiteSpace(ApiKey);
}
