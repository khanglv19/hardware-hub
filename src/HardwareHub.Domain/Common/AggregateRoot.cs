namespace HardwareHub.Domain.Common;

/// <summary>
/// Gốc của một aggregate: ranh giới nhất quán, chỉ được sửa qua phương thức của nó.
/// Phát sinh domain event để các module khác (kho, công nợ, quỹ) phản ứng trong cùng transaction.
/// </summary>
public abstract class AggregateRoot : Entity
{
    private readonly List<IDomainEvent> _domainEvents = [];

    public IReadOnlyList<IDomainEvent> DomainEvents => _domainEvents;

    /// <summary>Khóa lạc quan: hai máy/hai người sửa cùng lúc thì người sau bị từ chối.</summary>
    public byte[] RowVersion { get; private set; } = [];

    protected void Raise(IDomainEvent domainEvent) => _domainEvents.Add(domainEvent);

    public void ClearDomainEvents() => _domainEvents.Clear();
}
