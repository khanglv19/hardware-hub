using HardwareHub.Contracts;
using HardwareHub.Infrastructure.Persistence;

namespace HardwareHub.Api.Hosting;

/// <summary>Cơ sở dữ liệu đã sẵn sàng (nối được và đã cập nhật cấu trúc) hay chưa.</summary>
internal sealed class DatabaseReadiness
{
    private readonly TaskCompletionSource _ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public bool IsReady => _ready.Task.IsCompletedSuccessfully;
    public void MarkReady() => _ready.TrySetResult();
    public Task WaitAsync(CancellationToken ct) => _ready.Task.WaitAsync(ct);
}

/// <summary>
/// Cập nhật cấu trúc CSDL khi khởi động. Lúc mở máy, SQL Server có thể lên sau dịch vụ này nên thử lại cho tới khi được,
/// thay vì để dịch vụ dừng hẳn.
/// </summary>
internal sealed class DatabaseStartup(IServiceScopeFactory scopes, DatabaseReadiness readiness, ILogger<DatabaseStartup> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        for (var attempt = 1; !stoppingToken.IsCancellationRequested; attempt++)
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<DatabaseInitializer>().InitializeAsync(stoppingToken);
                readiness.MarkReady();
                logger.LogInformation("Cơ sở dữ liệu sẵn sàng");
                return;
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogError(ex, "Chưa chuẩn bị được cơ sở dữ liệu (lần {Attempt}), thử lại sau 5 giây", attempt);
                await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
            }
        }
    }
}

/// <summary>Trả lời rõ ràng "đang khởi động" thay vì lỗi khó hiểu khi CSDL chưa sẵn sàng.</summary>
internal sealed class ReadinessMiddleware(RequestDelegate next, DatabaseReadiness readiness)
{
    public Task InvokeAsync(HttpContext context) => readiness.IsReady
        ? next(context)
        : Problems.Create(StatusCodes.Status503ServiceUnavailable, ApiErrorCodes.Starting,
            "Máy chủ đang khởi động hoặc chưa kết nối được SQL Server. Đợi một chút rồi thử lại.").ExecuteAsync(context);
}
