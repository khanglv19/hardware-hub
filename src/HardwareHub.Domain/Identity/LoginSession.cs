using HardwareHub.Domain.Common;

namespace HardwareHub.Domain.Identity;

/// <summary>
/// Phiên đăng nhập qua API. Chỉ lưu mã băm của token: lộ cơ sở dữ liệu cũng không dùng lại được phiên.
/// </summary>
public sealed class LoginSession : Entity
{
    public Guid UserId { get; private set; }
    public string TokenHash { get; private set; } = null!;
    public DateTime CreatedAt { get; private set; }
    public DateTime ExpiresAt { get; private set; }

    private LoginSession() { }

    public static LoginSession Start(Guid userId, string tokenHash, DateTime now, TimeSpan lifetime) => new()
    {
        UserId = userId,
        TokenHash = Guard.NotBlank(tokenHash, "Mã phiên"),
        CreatedAt = now,
        ExpiresAt = now + lifetime,
    };
}
