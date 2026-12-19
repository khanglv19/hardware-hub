using Microsoft.Extensions.DependencyInjection;
using HardwareHub.Application.Abstractions.Messaging;
using HardwareHub.Application.Abstractions.Services;
using HardwareHub.Application.Identity;
using HardwareHub.Domain.Identity;

namespace HardwareHub.App.Services;

/// <summary>
/// Cửa ngõ từ ViewModel vào Application. Mỗi lần gửi tạo một DI scope mới,
/// nên mỗi thao tác có DbContext riêng, ngắn hạn (đúng cách dùng EF Core trong app desktop).
/// </summary>
public interface IUseCases
{
    Task<T> SendAsync<T>(ICommand<T> command, CancellationToken ct = default);
    Task<T> QueryAsync<T>(IQuery<T> query, CancellationToken ct = default);
}

internal sealed class ScopedUseCases(IServiceScopeFactory scopes) : IUseCases
{
    public async Task<T> SendAsync<T>(ICommand<T> command, CancellationToken ct = default)
    {
        await using var scope = scopes.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IDispatcher>().SendAsync(command, ct);
    }

    public async Task<T> QueryAsync<T>(IQuery<T> query, CancellationToken ct = default)
    {
        await using var scope = scopes.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IDispatcher>().QueryAsync(query, ct);
    }
}

/// <summary>Phiên đăng nhập trên máy (một người dùng tại một thời điểm).</summary>
public sealed class UserSession : ICurrentUser
{
    private SignedInUser? _user;

    public event EventHandler? Changed;

    public Guid UserId => _user?.Id ?? Guid.Empty;
    public string DisplayName => _user?.DisplayName ?? "(chưa đăng nhập)";
    public Role Roles => _user?.Roles ?? Role.None;
    public bool Can(Permission permission) => _user?.Permissions.Contains(permission) ?? false;
    public decimal MaxDiscountPercent => _user?.MaxDiscountPercent ?? 0;
    public bool IsAuthenticated => _user is not null;

    public void SignIn(SignedInUser user) { _user = user; Changed?.Invoke(this, EventArgs.Empty); }
    public void SignOut() { _user = null; Changed?.Invoke(this, EventArgs.Empty); }
}
