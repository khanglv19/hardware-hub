using HardwareHub.Application.Behaviors;
using HardwareHub.Domain.Common;
using HardwareHub.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace HardwareHub.Infrastructure.Services;

internal sealed class IdempotencyStore(HardwareHubDbContext db, IClock clock) : IIdempotencyStore
{
    public Task LockAsync(Guid userId, string key, CancellationToken ct) => db.LockAsync($"idem:{userId:N}:{key}", ct);

    public Task<IdempotentResult?> FindAsync(Guid userId, string key, CancellationToken ct) =>
        db.IdempotencyKeys.AsNoTracking().Where(k => k.UserId == userId && k.Key == key)
            .Select(k => new IdempotentResult(k.RequestHash, k.ResultJson)).FirstOrDefaultAsync(ct);

    public void Save(Guid userId, string key, string command, IdempotentResult result) => db.IdempotencyKeys.Add(new IdempotencyRecord
    {
        UserId = userId,
        Key = key,
        Command = command,
        RequestHash = result.RequestHash,
        ResultJson = result.ResultJson,
        CreatedAt = clock.Now,
    });
}
