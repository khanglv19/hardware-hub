using HardwareHub.Application.Abstractions.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace HardwareHub.App.Services;

/// <summary>Sao lưu tự động: kiểm tra mỗi giờ, nếu bản mới nhất cũ hơn chu kỳ cài đặt (mặc định 24 giờ) thì sao lưu.</summary>
public sealed class AutoBackupService(IServiceScopeFactory scopes, BackupOptions options, ILogger<AutoBackupService> logger) : BackgroundService
{
    public static event EventHandler<string>? Completed;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Đợi app khởi động và migrate CSDL xong
        try { await Task.Delay(TimeSpan.FromMinutes(1), stoppingToken); } catch (OperationCanceledException) { return; }
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var backup = scope.ServiceProvider.GetRequiredService<IBackupService>();
                var last = backup.List().FirstOrDefault();
                if (last is null || last.CreatedAt < DateTime.Now.AddHours(-Math.Max(1, options.IntervalHours)))
                {
                    var info = await backup.BackupAsync(stoppingToken);
                    Completed?.Invoke(this, info.Path);
                }
            }
            catch (OperationCanceledException) { return; }
            catch (Exception ex)
            {
                logger.LogError(ex, "Sao lưu tự động thất bại (thư mục {Folder})", options.Folder);
            }
            try { await Task.Delay(TimeSpan.FromHours(1), stoppingToken); } catch (OperationCanceledException) { return; }
        }
    }
}
