namespace HardwareHub.IntegrationTests;

/// <summary>Giờ Việt Nam như máy chủ dùng, để test đúng cả khi máy chạy test ở múi giờ khác.</summary>
internal static class ShopTime
{
    public static DateTime Now => DateTime.UtcNow.AddHours(7);
    public static DateTime Today => Now.Date;
}
