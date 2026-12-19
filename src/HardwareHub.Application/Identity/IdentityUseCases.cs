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

/// <summary>Đăng nhập: trả thông tin người dùng nếu đúng mật khẩu.</summary>
public sealed record SignInQuery(string Username, string Password) : IQuery<SignedInUser>;

internal sealed class SignInHandler(IUserRepository users, IPasswordHasher hasher, IUnitOfWork unitOfWork) : IQueryHandler<SignInQuery, SignedInUser>
{
    public async Task<SignedInUser> HandleAsync(SignInQuery q, CancellationToken ct)
    {
        var user = await users.FindByUsernameAsync(q.Username, ct);
        if (user is not { IsActive: true } || !hasher.Verify(q.Password, user.PasswordHash))
            throw new ForbiddenException("Sai tên đăng nhập hoặc mật khẩu.");

        // Mật khẩu còn băm theo cách cũ (PBKDF2): đăng nhập đúng thì băm lại bằng Argon2id.
        if (hasher.NeedsRehash(user.PasswordHash))
            await unitOfWork.ExecuteInTransactionAsync(() =>
            {
                user.ChangePassword(hasher.Hash(q.Password));
                return Task.FromResult(true);
            }, ct);
        return user.ToDto();
    }
}

public sealed record IsFirstRunQuery : IQuery<bool>;

internal sealed class IsFirstRunHandler(IUserRepository users) : IQueryHandler<IsFirstRunQuery, bool>
{
    public async Task<bool> HandleAsync(IsFirstRunQuery query, CancellationToken ct) => !await users.AnyAsync(ct);
}

/// <summary>Lần chạy đầu tiên: tạo tài khoản chủ cửa hàng. Chỉ được làm khi chưa có người dùng nào.</summary>
public sealed record CreateOwnerAccountCommand(string Username, string DisplayName, string Password) : ICommand<SignedInUser>, IValidatable
{
    public IEnumerable<string> Validate()
    {
        if (string.IsNullOrWhiteSpace(Username)) yield return "Chưa nhập tên đăng nhập.";
        if (string.IsNullOrWhiteSpace(DisplayName)) yield return "Chưa nhập tên hiển thị.";
        if (Password is null || Password.Length < 6) yield return "Mật khẩu cần ít nhất 6 ký tự.";
    }
}

internal sealed class CreateOwnerAccountHandler(IUserRepository users, IPasswordHasher hasher) : ICommandHandler<CreateOwnerAccountCommand, SignedInUser>
{
    public async Task<SignedInUser> HandleAsync(CreateOwnerAccountCommand cmd, CancellationToken ct)
    {
        if (await users.AnyAsync(ct)) throw new DomainException("Đã có tài khoản chủ cửa hàng.");
        var user = User.Create(cmd.Username, cmd.DisplayName, hasher.Hash(cmd.Password), Role.Owner | Role.Cashier, maxDiscountPercent: 100);
        users.Add(user);
        return user.ToDto();
    }
}

internal static class UserMapping
{
    public static SignedInUser ToDto(this User u) => new(u.Id, u.Username, u.DisplayName, u.Roles, u.MaxDiscountPercent) { Permissions = u.Permissions };
}
