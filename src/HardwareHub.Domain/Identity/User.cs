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

    public bool Can(Permission permission) => IsActive && RolePermissions.Has(Roles, permission);

    public bool CanGiveDiscount(decimal percent) =>
        Can(Permission.ApproveOverLimitDiscount) || percent <= MaxDiscountPercent;

    public void ChangeRoles(Role roles)
    {
        if (roles == Role.None) throw new DomainException("Người dùng phải có ít nhất một vai trò.");
        Roles = roles;
    }

    public void ChangePassword(string passwordHash) => PasswordHash = Guard.NotBlank(passwordHash, "Mật khẩu");
    public void SetMaxDiscount(decimal percent) => MaxDiscountPercent = percent is >= 0 and <= 100 ? percent : throw new DomainException("Ngưỡng giảm giá phải từ 0 đến 100%.");
    public void Deactivate() => IsActive = false;
    public void Activate() => IsActive = true;
    public void Rename(string displayName) => DisplayName = Guard.NotBlank(displayName, "Tên hiển thị").Trim();
}
