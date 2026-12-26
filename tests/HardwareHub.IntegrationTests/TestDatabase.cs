namespace HardwareHub.IntegrationTests;

/// <summary>
/// Chuỗi kết nối tới CSDL thử. Mặc định dùng SQL Server cài trên máy (<c>Server=.</c>);
/// chạy trên máy khác (Docker, CI) thì đặt biến môi trường HARDWAREHUB_TEST_SERVER.
/// </summary>
internal static class TestDatabase
{
    private static readonly string Server = Environment.GetEnvironmentVariable("HARDWAREHUB_TEST_SERVER")
        ?? "Server=.;Trusted_Connection=True;TrustServerCertificate=True";

    /// <summary>Thư mục mà cả SQL Server và chương trình test cùng ghi, đọc được.</summary>
    public static readonly string BackupFolder = Environment.GetEnvironmentVariable("HARDWAREHUB_TEST_BACKUP") ?? @"C:\HardwareHub\Backup\test";

    public static string ConnectionString(string database) => $"{Server.TrimEnd(';')};Database={database}";
}
