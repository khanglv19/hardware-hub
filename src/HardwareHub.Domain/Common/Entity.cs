namespace HardwareHub.Domain.Common;

/// <summary>Thực thể có định danh. Id dùng Guid v7 (tăng dần theo thời gian) để index SQL Server ít phân mảnh.</summary>
public abstract class Entity
{
    public Guid Id { get; protected init; } = Guid.CreateVersion7();

    public override bool Equals(object? obj) =>
        obj is Entity other && other.GetType() == GetType() && other.Id == Id;

    public override int GetHashCode() => Id.GetHashCode();
}
