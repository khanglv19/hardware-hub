using HardwareHub.Application.Abstractions;
using HardwareHub.Application.Abstractions.Messaging;
using HardwareHub.Application.Abstractions.Persistence;
using HardwareHub.Application.Abstractions.Services;
using HardwareHub.Application.Behaviors;
using HardwareHub.Domain.Common;
using HardwareHub.Domain.Identity;

namespace HardwareHub.Application.Identity;

public sealed record UserDto(Guid Id, string Username, string DisplayName, Role Roles, bool IsActive, long? GrantedPermissions = null)
{
    public bool IsAdmin => Roles.HasFlag(Role.Owner);
    public IReadOnlyList<Permission> Permissions =>
        IsAdmin ? Enum.GetValues<Permission>() : GrantedPermissions is { } m ? RolePermissions.FromMask(m) : RolePermissions.Of(Roles);
}

public interface IUserReadService
{
    Task<IReadOnlyList<UserDto>> ListAsync(CancellationToken ct);
}

public sealed record ListUsersQuery : IQuery<IReadOnlyList<UserDto>>;

internal sealed class ListUsersHandler(IUserReadService reader, ICurrentUser user) : IQueryHandler<ListUsersQuery, IReadOnlyList<UserDto>>
{
    public Task<IReadOnlyList<UserDto>> HandleAsync(ListUsersQuery q, CancellationToken ct)
    {
        if (!user.Can(Permission.ManageUsers)) throw new ForbiddenException("Chỉ tài khoản quản trị (admin) được quản lý người dùng.");
        return reader.ListAsync(ct);
    }
}

/// <param name="Password">Bắt buộc khi tạo mới; khi sửa, bỏ trống = giữ mật khẩu cũ.</param>
/// <param name="Permissions">Tính năng admin cho phép dùng; null = theo vai trò mẫu. Admin luôn có mọi quyền.</param>
public sealed record SaveUserCommand(Guid? Id, string Username, string DisplayName, Role Roles, bool IsActive, string? Password,
    IReadOnlyList<Permission>? Permissions = null)
    : ICommand<Guid>, IRequirePermission, IValidatable
{
    // Không ghi mật khẩu vào nhật ký
    public override string ToString() => $"{nameof(SaveUserCommand)} {Username}";

    public Permission RequiredPermission => Permission.ManageUsers;

    public IEnumerable<string> Validate()
    {
        if (string.IsNullOrWhiteSpace(Username)) yield return "Chưa nhập tên đăng nhập.";
        if (string.IsNullOrWhiteSpace(DisplayName)) yield return "Chưa nhập tên hiển thị.";
        if (Roles == Role.None) yield return "Chọn ít nhất một vai trò.";
        if (Id is null && string.IsNullOrWhiteSpace(Password)) yield return "Người dùng mới cần mật khẩu.";
        if (!string.IsNullOrEmpty(Password) && Password.Length < 6) yield return "Mật khẩu tối thiểu 6 ký tự.";
    }
}

internal sealed class SaveUserHandler(IUserRepository users, IPasswordHasher hasher, ICurrentUser current, ILoginSessionRepository sessions) : ICommandHandler<SaveUserCommand, Guid>
{
    public async Task<Guid> HandleAsync(SaveUserCommand cmd, CancellationToken ct)
    {
        var existing = await users.FindByUsernameAsync(cmd.Username.Trim().ToLowerInvariant(), ct);
        // Người được cấp quyền quản lý người dùng nhưng không phải admin thì không tạo/sửa tài khoản admin
        if (!current.Roles.HasFlag(Role.Owner))
        {
            if (cmd.Roles.HasFlag(Role.Owner)) throw new DomainException("Chỉ admin được tạo hoặc cấp quyền admin.");
            if (cmd.Id is { } editId && (await users.FindAsync(editId, ct))?.Roles.HasFlag(Role.Owner) == true)
                throw new DomainException("Chỉ admin được sửa tài khoản admin.");
            // Không tự cấp thêm quyền cho mình hay cho người khác vượt quá quyền mình có
            var before = cmd.Id is { } id ? (await users.FindAsync(id, ct))?.Permissions ?? [] : [];
            var after = cmd.Permissions ?? RolePermissions.Of(cmd.Roles);
            if (after.Except(before).Any(p => !current.Can(p))) throw new DomainException("Chỉ cấp được những quyền mà chính bạn đang có.");
            // Đặt được mật khẩu của người nhiều quyền hơn là đăng nhập được bằng tài khoản đó
            if (!string.IsNullOrEmpty(cmd.Password) && before.Any(p => !current.Can(p)))
                throw new DomainException("Người này có quyền mà bạn không có, nên chỉ admin đặt lại được mật khẩu của họ.");
        }
        if (cmd.Id is null)
        {
            if (existing is not null) throw new DomainException($"Tên đăng nhập {cmd.Username} đã có.");
            var user = User.Create(cmd.Username, cmd.DisplayName, hasher.Hash(cmd.Password!), cmd.Roles);
            if (!cmd.IsActive) user.Deactivate();
            if (cmd.Permissions is { } granted) user.GrantPermissions(granted);
            users.Add(user);
            return user.Id;
        }

        var u = await users.FindAsync(cmd.Id.Value, ct) ?? throw new NotFoundException("người dùng", cmd.Id.Value);
        if (existing is not null && existing.Id != u.Id) throw new DomainException($"Tên đăng nhập {cmd.Username} đã có.");
        var removesOwner = u.Roles.HasFlag(Role.Owner) && (!cmd.Roles.HasFlag(Role.Owner) || !cmd.IsActive);
        if (removesOwner && u.Id == current.UserId) throw new DomainException("Không tự gỡ quyền quản trị (admin) của chính mình.");
        u.Rename(cmd.DisplayName);
        u.ChangeRoles(cmd.Roles);
        if (cmd.Permissions is { } perms) u.GrantPermissions(perms);
        if (cmd.IsActive) u.Activate(); else u.Deactivate();
        if (!string.IsNullOrEmpty(cmd.Password)) u.ChangePassword(hasher.Hash(cmd.Password));
        // Khóa tài khoản hoặc đặt lại mật khẩu: các máy đang đăng nhập bằng tài khoản này phải đăng nhập lại
        if (!cmd.IsActive || !string.IsNullOrEmpty(cmd.Password)) await sessions.EndAllAsync(u.Id, current.SessionId, ct);
        return u.Id;
    }
}

public sealed record ChangeOwnPasswordCommand(string CurrentPassword, string NewPassword) : ICommand<Unit>, IValidatable
{
    public IEnumerable<string> Validate()
    {
        if (NewPassword is null || NewPassword.Length < 6) yield return "Mật khẩu mới tối thiểu 6 ký tự.";
    }

    // Không ghi mật khẩu vào nhật ký
    public override string ToString() => nameof(ChangeOwnPasswordCommand);
}

internal sealed class ChangeOwnPasswordHandler(IUserRepository users, CredentialVerifier verifier, IPasswordHasher hasher,
    ILoginSessionRepository sessions, ICurrentUser current) : ICommandHandler<ChangeOwnPasswordCommand, Unit>
{
    public async Task<Unit> HandleAsync(ChangeOwnPasswordCommand cmd, CancellationToken ct)
    {
        var u = await users.FindAsync(current.UserId, ct) ?? throw new ForbiddenException("Chưa đăng nhập.");
        await verifier.VerifyAsync(u, cmd.CurrentPassword, "Mật khẩu hiện tại không đúng.", ct);
        u.ChangePassword(hasher.Hash(cmd.NewPassword));
        await sessions.EndAllAsync(u.Id, current.SessionId, ct);
        return Unit.Value;
    }
}
