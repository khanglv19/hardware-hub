namespace HardwareHub.Domain.Common;

/// <summary>Vi phạm quy tắc nghiệp vụ. Message viết bằng tiếng Việt để hiện thẳng cho người dùng.</summary>
public class DomainException(string message) : Exception(message);
