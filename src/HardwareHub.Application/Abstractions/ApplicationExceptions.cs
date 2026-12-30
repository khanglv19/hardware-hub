namespace HardwareHub.Application.Abstractions;

public sealed class ForbiddenException(string message) : Exception(message);

public sealed class NotFoundException(string entity, object key) : Exception($"Không tìm thấy {entity} ({key}).");

public sealed class ValidationException(IReadOnlyList<string> errors) : Exception(string.Join(Environment.NewLine, errors));

/// <summary>Thao tác hợp lệ nhưng cần chủ cửa hàng duyệt (bán nợ vượt hạn mức, trả hàng không hóa đơn). Giao diện hỏi tài khoản chủ rồi gửi lại.</summary>
public sealed class ApprovalRequiredException(string message) : Exception(message);
