using HardwareHub.Domain.Common;

namespace HardwareHub.Domain.Identity;

public sealed class User : AggregateRoot
{
    public string Username { get; private set; } = null!;
    public string DisplayName { get; private set; } = null!;
    public string PasswordHash { get; private set; } = null!;
    public Role Roles { get; private set; }
    /// <summary>Thu ngân được giảm tối đa bao nhiêu % trên đơn; vượt cần chủ duyệt.</summary>
    public decimal MaxDiscountPercent { get; private set; }
    public bool IsActive { get; private set; } = true;
    /// <summary>Quyền admin cấp riêng cho người này (mặt nạ bit theo <see cref="Permission"/>); null = theo vai trò mẫu.</summary>
    public long? GrantedPermissions { get; private set; }
    public bool IsAdmin => Roles.HasFlag(Role.Owner);
    /// <summary>Số lần nhập sai mật khẩu liên tiếp.</summary>
    public int FailedSignIns { get; private set; }
    /// <summary>Tài khoản bị khóa tạm tới thời điểm này vì nhập sai mật khẩu nhiều lần.</summary>
    public DateTime? LockedUntil { get; private set; }

    public const int MaxFailedSignIns = 5;
    public static readonly TimeSpan LockDuration = TimeSpan.FromMinutes(15);

    private User() { }

    public static User Create(string username, string displayName, string passwordHash, Role roles, decimal maxDiscountPercent = 0)
    {
        if (roles == Role.None) throw new DomainException("Người dùng phải có ít nhất một vai trò.");
        return new User
        {
            Username = Guard.NotBlank(username, "Tên đăng nhập").ToLowerInvariant(),
            DisplayName = Guard.NotBlank(displayName, "Tên hiển thị"),
            PasswordHash = Guard.NotBlank(passwordHash, "Mật khẩu"),
            Roles = roles,
            MaxDiscountPercent = maxDiscountPercent,
        };
    }

    public bool Can(Permission permission) => IsActive && Permissions.Contains(permission);

    /// <summary>Quyền đang có: admin có mọi quyền; người khác theo quyền admin đã cấp, chưa cấp thì theo vai trò.</summary>
    public IReadOnlyList<Permission> Permissions =>
        IsAdmin ? Enum.GetValues<Permission>()
        : GrantedPermissions is { } mask ? RolePermissions.FromMask(mask)
        : RolePermissions.Of(Roles);

    /// <summary>Admin chọn từng tính năng người này được dùng.</summary>
    public void GrantPermissions(IEnumerable<Permission> permissions)
    {
        var list = permissions.Distinct().ToList();
        if (!IsAdmin && list.Count == 0) throw new DomainException("Chọn ít nhất một tính năng cho người dùng.");
        GrantedPermissions = RolePermissions.ToMask(list);
    }

    public bool CanGiveDiscount(decimal percent) =>
        Can(Permission.ApproveOverLimitDiscount) || percent <= MaxDiscountPercent;

    public void ChangeRoles(Role roles)
    {
        if (roles == Role.None) throw new DomainException("Người dùng phải có ít nhất một vai trò.");
        Roles = roles;
    }

    public bool IsLockedAt(DateTime now) => LockedUntil > now;

    /// <summary>Nhập sai mật khẩu: đủ số lần thì khóa tạm, hết hạn khóa thì đếm lại từ đầu.</summary>
    public void RecordFailedSignIn(DateTime now)
    {
        if (IsLockedAt(now)) return;
        if (LockedUntil is not null) { LockedUntil = null; FailedSignIns = 0; }
        if (++FailedSignIns >= MaxFailedSignIns) LockedUntil = now + LockDuration;
    }

    public void ClearFailedSignIns()
    {
        FailedSignIns = 0;
        LockedUntil = null;
    }

    /// <summary>Đổi mật khẩu cũng mở khóa tạm (admin đặt lại mật khẩu cho người bị khóa).</summary>
    public void ChangePassword(string passwordHash)
    {
        PasswordHash = Guard.NotBlank(passwordHash, "Mật khẩu");
        ClearFailedSignIns();
    }

    public void SetMaxDiscount(decimal percent) => MaxDiscountPercent = percent is >= 0 and <= 100 ? percent : throw new DomainException("Ngưỡng giảm giá phải từ 0 đến 100%.");
    public void Deactivate() => IsActive = false;
    public void Activate() => IsActive = true;
    public void Rename(string displayName) => DisplayName = Guard.NotBlank(displayName, "Tên hiển thị").Trim();
}
