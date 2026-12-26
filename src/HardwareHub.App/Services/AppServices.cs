using HardwareHub.Application.Identity;
using HardwareHub.Domain.Identity;

namespace HardwareHub.App.Services;

/// <summary>Phiên đăng nhập trên máy (một người dùng tại một thời điểm).</summary>
public sealed class UserSession
{
    private SignedInUser? _user;

    public event EventHandler? Changed;

    public Guid UserId => _user?.Id ?? Guid.Empty;
    public string DisplayName => _user?.DisplayName ?? "(chưa đăng nhập)";
    public Role Roles => _user?.Roles ?? Role.None;
    public bool Can(Permission permission) => _user?.Permissions.Contains(permission) ?? false;
    public bool IsAuthenticated => _user is not null;

    public void SignIn(SignedInUser user) { _user = user; Changed?.Invoke(this, EventArgs.Empty); }
    public void SignOut() { _user = null; Changed?.Invoke(this, EventArgs.Empty); }
}
