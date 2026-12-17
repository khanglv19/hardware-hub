using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using HardwareHub.Application.Abstractions.Messaging;
using HardwareHub.Application.Abstractions.Persistence;
using HardwareHub.Domain.Common;

namespace HardwareHub.Infrastructure.Persistence;

/// <summary>
/// Chạy command trong một transaction SQL. Sau khi handler xong, lần lượt phát các domain event
/// đang chờ tới handler của module khác (có thể sinh thêm event), rồi mới SaveChanges và commit.
/// </summary>
internal sealed class UnitOfWork(HardwareHubDbContext db, IServiceProvider services) : IUnitOfWork
{
    private const int MaxEventRounds = 10;

    public async Task<TResult> ExecuteInTransactionAsync<TResult>(Func<Task<TResult>> work, CancellationToken ct)
    {
        if (db.Database.CurrentTransaction is not null) return await work();

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        try
        {
            var result = await work();
            await DispatchDomainEventsAsync(ct);
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return result;
        }
        catch
        {
            await tx.RollbackAsync(CancellationToken.None);
            db.ChangeTracker.Clear();
            throw;
        }
    }

    private async Task DispatchDomainEventsAsync(CancellationToken ct)
    {
        for (var round = 0; round < MaxEventRounds; round++)
        {
            var aggregates = db.ChangeTracker.Entries<AggregateRoot>()
                .Select(e => e.Entity)
                .Where(a => a.DomainEvents.Count > 0)
                .ToList();
            if (aggregates.Count == 0) return;

            var events = aggregates.SelectMany(a => a.DomainEvents).ToList();
            aggregates.ForEach(a => a.ClearDomainEvents());

            foreach (var domainEvent in events)
            {
                var handlerType = typeof(IDomainEventHandler<>).MakeGenericType(domainEvent.GetType());
                foreach (var handler in services.GetServices(handlerType))
                {
                    var method = handlerType.GetMethod(nameof(IDomainEventHandler<IDomainEvent>.HandleAsync))!;
                    await (Task)method.Invoke(handler, [domainEvent, ct])!;
                }
            }
        }
        throw new InvalidOperationException("Domain event lặp vô hạn.");
    }
}
