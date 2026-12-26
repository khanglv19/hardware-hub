namespace HardwareHub.Domain.Common;

/// <summary>Tiền chi ra hay nhận vào đi qua đâu. Chỉ tiền qua két mới tính vào kết toán của thu ngân.</summary>
public enum MoneySource
{
    Drawer = 1, // Két của một ca đang mở
    Other = 2,  // Nguồn khác, không qua két
}
