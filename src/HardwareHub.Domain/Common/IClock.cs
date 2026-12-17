namespace HardwareHub.Domain.Common;

/// <summary>Giờ hiện tại theo giờ Việt Nam. Trừu tượng hóa để test được.</summary>
public interface IClock
{
    DateTime Now { get; }
    DateOnly Today => DateOnly.FromDateTime(Now);
}
