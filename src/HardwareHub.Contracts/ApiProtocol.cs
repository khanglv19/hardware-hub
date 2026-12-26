using System.Text.Json;
using System.Text.Json.Serialization;

namespace HardwareHub.Contracts;

/// <summary>Quy ước chung giữa API và các app gọi nó.</summary>
public static class ApiProtocol
{
    public const string BasePath = "/api/v1";
    /// <summary>Khóa chống ghi trùng cho thanh toán, thu nợ, trả hàng, chi vặt, kết toán, nhập hàng, trả nợ nhà cung cấp, xóa nợ.</summary>
    public const string IdempotencyHeader = "Idempotency-Key";

    /// <summary>
    /// Web gửi kèm đầu mục này ở mọi yêu cầu ghi. Trang của nơi khác không gửi được (trình duyệt chặn), nên không mượn được cookie đăng nhập.
    /// </summary>
    public const string WebHeader = "X-HardwareHub-Web";

    /// <summary>Cổng truy cập trên Cloudflare gắn đầu mục này vào mọi yêu cầu từ xa, và bỏ giá trị do người gọi tự đặt.</summary>
    public const string RemoteHeader = "X-HardwareHub-Remote";

    /// <summary>Tên trường camelCase, enum viết bằng chữ để log và web dễ đọc.</summary>
    public static void Configure(JsonSerializerOptions options)
    {
        options.PropertyNameCaseInsensitive = true;
        options.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
        options.Converters.Add(new JsonStringEnumConverter());
    }

    public static JsonSerializerOptions CreateJsonOptions()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        Configure(options);
        return options;
    }
}

/// <summary>Giá trị trường <c>code</c> trong ProblemDetails, để app biết xử lý thế nào mà không phải đọc câu thông báo.</summary>
public static class ApiErrorCodes
{
    public const string Validation = "validation";
    public const string Rule = "rule";                          // Vi phạm quy tắc nghiệp vụ
    public const string ApprovalRequired = "approval_required"; // Hỏi tài khoản quản trị rồi gửi lại
    public const string Unauthenticated = "unauthenticated";    // Phiên hết hạn, đăng nhập lại
    public const string Forbidden = "forbidden";
    public const string NotFound = "not_found";
    public const string Conflict = "conflict";                  // Người khác vừa sửa cùng dữ liệu
    public const string Starting = "starting";                  // Máy chủ đang khởi động hoặc chưa nối được SQL Server
    public const string Unexpected = "unexpected";
}
