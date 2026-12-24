using HardwareHub.Application.Abstractions.Services;

namespace HardwareHub.Api.Hosting;

/// <summary>Sao lưu tự động: kiểm tra mỗi giờ, bản mới nhất cũ hơn chu kỳ cài đặt (mặc định 24 giờ) thì sao lưu.</summary>
internal sealed class AutoBackup(IServiceScopeFactory scopes, DatabaseReadiness readiness, ILogger<AutoBackup> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await readiness.WaitAsync(stoppingToken);
            using var timer = new PeriodicTimer(TimeSpan.FromHours(1));
            do
            {
                try
                {
                    await using var scope = scopes.CreateAsyncScope();
                    await scope.ServiceProvider.GetRequiredService<IBackupService>().BackupIfDueAsync(stoppingToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogError(ex, "Sao lưu tự động thất bại");
                }
            } while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
    }
}
