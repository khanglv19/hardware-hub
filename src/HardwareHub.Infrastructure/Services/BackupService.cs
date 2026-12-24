using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using HardwareHub.Application.Abstractions.Services;
using HardwareHub.Application.Settings;
using HardwareHub.Infrastructure.Persistence;

namespace HardwareHub.Infrastructure.Services;

internal sealed class BackupService(HardwareHubDbContext db, IStoreSettings settings, ILogger<BackupService> logger) : IBackupService
{
    /// <summary>
    /// Tên file bắt đầu bằng tên CSDL và chỉ tính file của đúng CSDL đó: sao lưu CSDL thử vào chung thư mục
    /// không làm lùi lịch hay xóa mất bản sao lưu của CSDL thật.
    /// </summary>
    private string Database => db.Database.GetDbConnection().Database;

    public async Task<BackupInfo> BackupAsync(CancellationToken ct)
    {
        var options = await settings.GetBackupAsync(ct);
        Directory.CreateDirectory(options.Folder);
        var database = Database;
        var path = Path.Combine(options.Folder, $"{database}_{DateTime.Now:yyyyMMdd_HHmmss}.bak");

        db.Database.SetCommandTimeout(TimeSpan.FromMinutes(10));
        // BACKUP không chạy được trong transaction; tên CSDL không nhận tham số nên bọc [] sau khi kiểm tra.
        if (database.Contains(']')) throw new InvalidOperationException("Tên cơ sở dữ liệu không hợp lệ.");
        var sql = "BACKUP DATABASE [" + database + "] TO DISK = {0} WITH INIT, CHECKSUM, NAME = N'HardwareHub'";
        await db.Database.ExecuteSqlRawAsync(sql, [path], ct);

        var info = new FileInfo(path);
        logger.LogInformation("Đã sao lưu {Database} ra {Path} ({Size} KB)", database, path, info.Length / 1024);
        Prune(options);
        return new BackupInfo(path, info.CreationTime, info.Length);
    }

    public async Task<IReadOnlyList<BackupInfo>> ListAsync(CancellationToken ct) => List(await settings.GetBackupAsync(ct));

    public async Task<BackupInfo?> BackupIfDueAsync(CancellationToken ct)
    {
        var options = await settings.GetBackupAsync(ct);
        var last = List(options).FirstOrDefault();
        if (last is not null && last.CreatedAt >= DateTime.Now.AddHours(-Math.Max(1, options.IntervalHours))) return null;
        return await BackupAsync(ct);
    }

    private IReadOnlyList<BackupInfo> List(BackupOptions options)
    {
        if (!Directory.Exists(options.Folder)) return [];
        return new DirectoryInfo(options.Folder).GetFiles(Database + "_????????_??????.bak")
            .OrderByDescending(f => f.CreationTime)
            .Select(f => new BackupInfo(f.FullName, f.CreationTime, f.Length)).ToList();
    }

    /// <summary>Giữ các bản trong <see cref="BackupOptions.KeepDays"/> ngày, luôn giữ ít nhất 5 bản mới nhất.</summary>
    private void Prune(BackupOptions options)
    {
        var old = List(options).Skip(5).Where(b => b.CreatedAt < DateTime.Now.AddDays(-options.KeepDays)).ToList();
        foreach (var b in old)
        {
            try { File.Delete(b.Path); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { logger.LogWarning(ex, "Không xóa được bản sao lưu cũ {Path}", b.Path); }
        }
    }
}
