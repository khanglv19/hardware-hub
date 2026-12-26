using HardwareHub.Application.Identity;
using HardwareHub.Domain.Identity;

namespace HardwareHub.Application.Abstractions.Services;

/// <summary>Tài khoản người duyệt (thường là chủ) nhập ngay tại quầy.</summary>
public sealed record ApprovalCredentials(string Username, string Password);

public interface IApprovalService
{
    /// <summary>Trả về người duyệt nếu đúng mật khẩu, ngược lại báo lỗi.</summary>
    Task<User> VerifyAsync(ApprovalCredentials credentials, CancellationToken ct);
}

internal sealed class ApprovalService(CredentialVerifier verifier) : IApprovalService
{
    public Task<User> VerifyAsync(ApprovalCredentials credentials, CancellationToken ct) =>
        verifier.VerifyAsync(credentials.Username, credentials.Password, "Tài khoản duyệt không đúng.", ct);
}
