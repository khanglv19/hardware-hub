using HardwareHub.Application.Abstractions.Persistence;
using HardwareHub.Domain.Identity;

namespace HardwareHub.Application.Abstractions.Services;

/// <summary>Tài khoản người duyệt (thường là chủ) nhập ngay tại quầy.</summary>
public sealed record ApprovalCredentials(string Username, string Password);

public interface IApprovalService
{
    /// <summary>Trả về người duyệt nếu đúng mật khẩu, ngược lại báo lỗi.</summary>
    Task<User> VerifyAsync(ApprovalCredentials credentials, CancellationToken ct);
}

internal sealed class ApprovalService(IUserRepository users, IPasswordHasher hasher) : IApprovalService
{
    public async Task<User> VerifyAsync(ApprovalCredentials credentials, CancellationToken ct)
    {
        var user = await users.FindByUsernameAsync(credentials.Username, ct);
        if (user is not { IsActive: true } || !hasher.Verify(credentials.Password, user.PasswordHash))
            throw new ForbiddenException("Tài khoản duyệt không đúng.");
        return user;
    }
}
