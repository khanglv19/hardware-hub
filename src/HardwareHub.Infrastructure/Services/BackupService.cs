using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using HardwareHub.Application.Abstractions.Services;
using HardwareHub.Infrastructure.Persistence;

namespace HardwareHub.Infrastructure.Services;

internal sealed class BackupService(HardwareHubDbContext db, BackupOptions options, ILogger<BackupService> logger) : IBackupService
{
    private const string Prefix = "HardwareHub_";

    public async Task<BackupInfo> BackupAsync(CancellationToken ct)
    {
        Directory.CreateDirectory(options.Folder);
        var database = db.Database.GetDbConnection().Database;
        var path = Path.Combine(options.Folder, $"{Prefix}{DateTime.Now:yyyyMMdd_HHmmss}.bak");

        db.Database.SetCommandTimeout(TimeSpan.FromMinutes(10));
        // BACKUP không chạy được trong transaction; tên CSDL không nhận tham số nên bọc [] sau khi kiểm tra.
        if (database.Contains(']')) throw new InvalidOperationException("Tên cơ sở dữ liệu không hợp lệ.");
        var sql = "BACKUP DATABASE [" + database + "] TO DISK = {0} WITH INIT, CHECKSUM, NAME = N'HardwareHub'";
        await db.Database.ExecuteSqlRawAsync(sql, [path], ct);

        var info = new FileInfo(path);
        logger.LogInformation("Đã sao lưu {Database} ra {Path} ({Size} KB)", database, path, info.Length / 1024);
        Prune();
        return new BackupInfo(path, info.CreationTime, info.Length);
    }

    public IReadOnlyList<BackupInfo> List()
    {
        if (!Directory.Exists(options.Folder)) return [];
        return new DirectoryInfo(options.Folder).GetFiles(Prefix + "*.bak")
            .OrderByDescending(f => f.CreationTime)
            .Select(f => new BackupInfo(f.FullName, f.CreationTime, f.Length)).ToList();
    }

    /// <summary>Giữ các bản trong <see cref="BackupOptions.KeepDays"/> ngày, luôn giữ ít nhất 5 bản mới nhất.</summary>
    public int Prune()
    {
        var old = List().Skip(5).Where(b => b.CreatedAt < DateTime.Now.AddDays(-options.KeepDays)).ToList();
        foreach (var b in old)
        {
            try { File.Delete(b.Path); }
            catch (IOException ex) { logger.LogWarning(ex, "Không xóa được bản sao lưu cũ {Path}", b.Path); }
        }
        return old.Count;
    }
}
