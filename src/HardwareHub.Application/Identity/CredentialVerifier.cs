using HardwareHub.Application.Abstractions;
using HardwareHub.Application.Abstractions.Persistence;
using HardwareHub.Application.Abstractions.Services;
using HardwareHub.Domain.Common;
using HardwareHub.Domain.Identity;

namespace HardwareHub.Application.Identity;

/// <summary>
/// Ghi nhận lần nhập sai mật khẩu trong transaction riêng: thao tác chính bị từ chối và hoàn tác, nhưng số lần sai vẫn được lưu.
/// </summary>
public interface IFailedSignInRecorder
{
    Task RecordAsync(Guid userId, CancellationToken ct);
}

/// <summary>Kiểm tra mật khẩu dùng chung cho đăng nhập, duyệt tại quầy và đổi mật khẩu. Sai nhiều lần thì khóa tạm tài khoản.</summary>
internal sealed class CredentialVerifier(IUserRepository users, IPasswordHasher hasher, IFailedSignInRecorder failures, IClock clock)
{
    public async Task<User> VerifyAsync(string username, string password, string failureMessage, CancellationToken ct)
    {
        var user = await users.FindByUsernameAsync(username, ct);
        if (user is not { IsActive: true }) throw new ForbiddenException(failureMessage);
        await VerifyAsync(user, password, failureMessage, ct);
        return user;
    }

    public async Task VerifyAsync(User user, string password, string failureMessage, CancellationToken ct)
    {
        if (user.IsLockedAt(clock.Now))
            throw new ForbiddenException($"Tài khoản {user.Username} bị khóa tạm vì nhập sai mật khẩu nhiều lần. Thử lại sau {user.LockedUntil:HH:mm}.");
        if (!hasher.Verify(password, user.PasswordHash))
        {
            await failures.RecordAsync(user.Id, ct);
            throw new ForbiddenException(failureMessage);
        }
        if (user.FailedSignIns > 0) user.ClearFailedSignIns();
    }
}
