using Microsoft.EntityFrameworkCore;
using HardwareHub.Application.Abstractions.Services;
using HardwareHub.Application.Behaviors;
using HardwareHub.Application.Identity;
using HardwareHub.Domain.Common;
using HardwareHub.Infrastructure.Persistence;

namespace HardwareHub.Infrastructure.Services;

internal sealed class AuditTrail(HardwareHubDbContext db, ICurrentUser user, IClock clock) : IAuditTrail
{
    public void Record(string action, string? details, SignedInUser? actor = null) => db.AuditLog.Add(new AuditEntry
    {
        At = clock.Now,
        UserId = actor?.Id ?? user.UserId,
        UserName = actor?.DisplayName ?? (user.IsAuthenticated ? user.DisplayName : "(chưa đăng nhập)"),
        Action = action,
        Details = details,
    });
}

internal sealed class AuditReadService(HardwareHubDbContext db) : IAuditReadService
{
    public async Task<IReadOnlyList<AuditEntryDto>> SearchAsync(DateTime from, DateTime to, string? action, string? text, int take, CancellationToken ct)
    {
        var q = db.AuditLog.AsNoTracking().Where(a => a.At >= from && a.At < to);
        if (!string.IsNullOrWhiteSpace(action)) q = q.Where(a => a.Action == action);
        if (!string.IsNullOrWhiteSpace(text)) q = q.Where(a => a.Action.Contains(text) || a.UserName.Contains(text) || (a.Details != null && a.Details.Contains(text)));
        return await q.OrderByDescending(a => a.Id).Take(take).Select(a => new AuditEntryDto(a.At, a.UserName, a.Action, a.Details)).ToListAsync(ct);
    }
}
