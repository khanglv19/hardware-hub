using HardwareHub.Application.Abstractions;
using HardwareHub.Application.Abstractions.Messaging;
using HardwareHub.Application.Abstractions.Persistence;
using HardwareHub.Application.Abstractions.Services;
using HardwareHub.Application.Behaviors;
using HardwareHub.Domain.Common;
using HardwareHub.Domain.Identity;

namespace HardwareHub.Application.Identity;

public sealed record SignedInUser(Guid Id, string Username, string DisplayName, Role Roles, decimal MaxDiscountPercent)
{
    /// <summary>Quyền đang có (admin cấp riêng hoặc theo vai trò).</summary>
    public IReadOnlyList<Permission> Permissions { get; init; } = RolePermissions.Of(Roles);
}

/// <summary>Kết quả đăng nhập: <paramref name="Token"/> gửi kèm mọi yêu cầu sau đó, máy chủ chỉ lưu mã băm của nó.</summary>
public sealed record SignInResult(string Token, DateTime ExpiresAt, SignedInUser User);

/// <summary>Đăng nhập: đúng mật khẩu thì mở phiên mới. Sai 5 lần liên tiếp thì khóa tạm 15 phút.</summary>
public sealed record SignInCommand(string Username, string Password) : ICommand<SignInResult>
{
    // Không ghi mật khẩu vào nhật ký
    public override string ToString() => $"{nameof(SignInCommand)} {Username}";
}

internal sealed class SignInHandler(CredentialVerifier verifier, IPasswordHasher hasher, SessionIssuer sessions) : ICommandHandler<SignInCommand, SignInResult>
{
    public async Task<SignInResult> HandleAsync(SignInCommand cmd, CancellationToken ct)
    {
        var user = await verifier.VerifyAsync(cmd.Username ?? "", cmd.Password ?? "", "Sai tên đăng nhập hoặc mật khẩu.", ct);
        // Mật khẩu còn băm theo cách cũ (PBKDF2): đăng nhập đúng thì băm lại bằng Argon2id.
        if (hasher.NeedsRehash(user.PasswordHash)) user.ChangePassword(hasher.Hash(cmd.Password!));
        return await sessions.StartAsync(user, ct);
    }
}

public sealed record IsFirstRunQuery : IQuery<bool>;

internal sealed class IsFirstRunHandler(IUserRepository users) : IQueryHandler<IsFirstRunQuery, bool>
{
    public async Task<bool> HandleAsync(IsFirstRunQuery query, CancellationToken ct) => !await users.AnyAsync(ct);
}

/// <summary>Lần chạy đầu tiên: tạo tài khoản chủ cửa hàng. Chỉ được làm khi chưa có người dùng nào.</summary>
public sealed record CreateOwnerAccountCommand(string Username, string DisplayName, string Password) : ICommand<SignInResult>, IValidatable
{
    public IEnumerable<string> Validate()
    {
        if (string.IsNullOrWhiteSpace(Username)) yield return "Chưa nhập tên đăng nhập.";
        if (string.IsNullOrWhiteSpace(DisplayName)) yield return "Chưa nhập tên hiển thị.";
        if (Password is null || Password.Length < 6) yield return "Mật khẩu cần ít nhất 6 ký tự.";
    }
}

internal sealed class CreateOwnerAccountHandler(IUserRepository users, IPasswordHasher hasher, SessionIssuer sessions)
    : ICommandHandler<CreateOwnerAccountCommand, SignInResult>
{
    public async Task<SignInResult> HandleAsync(CreateOwnerAccountCommand cmd, CancellationToken ct)
    {
        if (await users.AnyAsync(ct)) throw new DomainException("Đã có tài khoản chủ cửa hàng.");
        var user = User.Create(cmd.Username, cmd.DisplayName, hasher.Hash(cmd.Password), Role.Owner | Role.Cashier, maxDiscountPercent: 100);
        users.Add(user);
        return await sessions.StartAsync(user, ct);
    }
}

internal static class UserMapping
{
    public static SignedInUser ToDto(this User u) => new(u.Id, u.Username, u.DisplayName, u.Roles, u.MaxDiscountPercent) { Permissions = u.Permissions };
}
