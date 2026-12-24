using HardwareHub.Application.Identity;
using HardwareHub.Domain.Common;
using HardwareHub.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace HardwareHub.Infrastructure.Services;

/// <summary>Dùng DbContext riêng để số lần sai được lưu dù transaction của thao tác chính bị hoàn tác.</summary>
internal sealed class FailedSignInRecorder(IServiceScopeFactory scopes, IClock clock) : IFailedSignInRecorder
{
    public async Task RecordAsync(Guid userId, CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<HardwareHubDbContext>();
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        // Dò mật khẩu song song vẫn bị đếm đủ: từng lần sai phải lần lượt đi qua khóa này.
        await db.LockAsync($"signin:{userId:N}", ct);
        var user = await db.Users.SingleAsync(u => u.Id == userId, ct);
        user.RecordFailedSignIn(clock.Now);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
    }
}
