using HardwareHub.Domain.Common;

namespace HardwareHub.Application.Abstractions.Messaging;

/// <summary>
/// Phản ứng của một module với sự kiện của module khác (Event-Driven trong cùng tiến trình).
/// Chạy trong cùng transaction với command gốc: hoặc tất cả cùng lưu, hoặc không gì được lưu.
/// </summary>
public interface IDomainEventHandler<in TEvent> where TEvent : IDomainEvent
{
    Task HandleAsync(TEvent domainEvent, CancellationToken ct);
}
