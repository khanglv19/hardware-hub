using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using HardwareHub.Application.Abstractions.Messaging;
using HardwareHub.Application.Abstractions.Persistence;
using HardwareHub.Application.Abstractions.Services;
using HardwareHub.Domain.Common;
using HardwareHub.Domain.Identity;

namespace HardwareHub.Application.Identity;

/// <summary>Mở phiên đăng nhập: token ngẫu nhiên 256 bit, cơ sở dữ liệu chỉ giữ mã băm SHA-256.</summary>
internal sealed class SessionIssuer(ILoginSessionRepository sessions, IClock clock)
{
    /// <summary>Đủ cho một ngày bán hàng (8h đến 21h) mà không phải đăng nhập lại giữa chừng.</summary>
    private static readonly TimeSpan Lifetime = TimeSpan.FromHours(24);

    public async Task<SignInResult> StartAsync(User user, CancellationToken ct)
    {
        var token = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));
        await sessions.DeleteExpiredAsync(clock.Now, ct);
        var session = LoginSession.Start(user.Id, HashToken(token), clock.Now, Lifetime);
        sessions.Add(session);
        return new SignInResult(token, session.ExpiresAt, user.ToDto());
    }

    public static string HashToken(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}

public sealed record ActiveSession(Guid SessionId, SignedInUser User);

/// <summary>
/// Tìm phiên theo token. Đọc lại người dùng mỗi lần nên khóa tài khoản hay đổi quyền có hiệu lực ngay ở yêu cầu kế tiếp.
/// </summary>
public sealed record GetSessionQuery(string Token) : IQuery<ActiveSession?>;

internal sealed class GetSessionHandler(ILoginSessionRepository sessions, IUserRepository users, IClock clock) : IQueryHandler<GetSessionQuery, ActiveSession?>
{
    public async Task<ActiveSession?> HandleAsync(GetSessionQuery q, CancellationToken ct)
    {
        var session = await sessions.FindAsync(SessionIssuer.HashToken(q.Token), ct);
        if (session is null || session.ExpiresAt <= clock.Now) return null;
        return await users.FindAsync(session.UserId, ct) is { IsActive: true } user ? new ActiveSession(session.Id, user.ToDto()) : null;
    }
}

public sealed record SignOutCommand : ICommand<Unit>;

internal sealed class SignOutHandler(ILoginSessionRepository sessions, ICurrentUser user) : ICommandHandler<SignOutCommand, Unit>
{
    public async Task<Unit> HandleAsync(SignOutCommand cmd, CancellationToken ct)
    {
        if (user.SessionId is { } id) await sessions.EndAsync(id, ct);
        return Unit.Value;
    }
}
