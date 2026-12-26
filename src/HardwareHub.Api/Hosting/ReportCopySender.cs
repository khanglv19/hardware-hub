using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Encodings.Web;
using System.Text.Json;
using HardwareHub.Application.Reports;
using HardwareHub.Contracts;
using Microsoft.Extensions.Options;

namespace HardwareHub.Api.Hosting;

/// <summary>Nơi nhận bản sao báo cáo trên cloud. Bỏ trống thì máy cửa hàng không gửi gì ra ngoài.</summary>
internal sealed class ReportCopyOptions
{
    public const string Section = "ReportCopy";
    public string Url { get; set; } = "";
    public string Key { get; set; } = "";
    public double IntervalMinutes { get; set; } = 15;
    public bool IsEnabled => Url != "" && Key != "";
}

public sealed record ReportCopyStatus(bool Enabled, DateTime? LastSentAt, string? Error);

/// <summary>Tình trạng gửi, và cách yêu cầu gửi ngay (sau khi kết toán hoặc bấm nút trên web).</summary>
internal sealed class ReportCopyMonitor(IOptions<ReportCopyOptions> options)
{
    private readonly SemaphoreSlim _request = new(0, 1);
    public ReportCopyStatus Status { get; private set; } = new(options.Value.IsEnabled, null, null);

    public void SendSoon()
    {
        try { _request.Release(); }
        catch (SemaphoreFullException) { } // đã có một yêu cầu đang chờ
    }

    public Task WaitAsync(TimeSpan delay, CancellationToken ct) => _request.WaitAsync(delay, ct);
    public void Sent(DateTime at) => Status = Status with { LastSentAt = at, Error = null };
    public void Failed(string error) => Status = Status with { Error = error };
}

/// <summary>
/// Gửi bản sao báo cáo lên cloud mỗi 15 phút và ngay sau khi kết toán. Chỉ gửi phần đã đổi.
/// Rớt mạng thì thử lại mỗi phút; cloud thay bản cũ bằng bản mới nên gửi lại không làm sai số.
/// </summary>
internal sealed class ReportCopySender(IServiceScopeFactory scopes, DatabaseReadiness readiness, ReportCopyMonitor monitor,
    IOptions<ReportCopyOptions> options, IHttpClientFactory http, ILogger<ReportCopySender> logger) : BackgroundService
{
    public const string ClientName = "ReportCopy";
    private static readonly TimeSpan RetryDelay = TimeSpan.FromMinutes(1);
    // Chữ có dấu để nguyên cho gọn; nội dung chỉ được đọc như JSON, không chèn vào HTML
    private static readonly JsonSerializerOptions Json = new(ApiProtocol.CreateJsonOptions()) { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private readonly Dictionary<string, string> _sent = []; // mã băm của từng phần cloud đang giữ
    private ReportCopyMark? _mark;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.IsEnabled) return;
        try
        {
            await readiness.WaitAsync(stoppingToken);
            while (true)
            {
                var delay = TimeSpan.FromMinutes(options.Value.IntervalMinutes);
                try { await SendAsync(stoppingToken); }
                catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
                {
                    // Mất mạng nhiều giờ thì chỉ ghi log lần đầu
                    if (monitor.Status.Error is null) logger.LogWarning(ex, "Chưa gửi được bản sao báo cáo, sẽ thử lại mỗi phút");
                    monitor.Failed(ex is HttpRequestException { StatusCode: HttpStatusCode.Unauthorized } ? "Cloud từ chối khóa gửi báo cáo."
                        : ex is HttpRequestException or OperationCanceledException ? "Không gửi được lên cloud. Kiểm tra mạng của máy cửa hàng."
                        : "Lỗi khi soạn bản sao báo cáo. Xem log của máy chủ.");
                    if (RetryDelay < delay) delay = RetryDelay;
                }
                await monitor.WaitAsync(delay, stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
    }

    private async Task SendAsync(CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var copy = await scope.ServiceProvider.GetRequiredService<ReportCopyBuilder>().BuildAsync(_mark, ct);
        using var client = http.CreateClient(ClientName);

        foreach (var section in copy.Changed)
        {
            var content = JsonSerializer.SerializeToUtf8Bytes(section.Content, Json);
            var hash = Convert.ToHexString(SHA256.HashData(content));
            if (_sent.GetValueOrDefault(section.Key) == hash) continue;
            using var response = await PutAsync(client, "sections/" + section.Key, content, ct);
            response.EnsureSuccessStatusCode();
            _sent[section.Key] = hash;
        }

        var manifest = JsonSerializer.SerializeToUtf8Bytes(new { copy.AsOf, copy.StoreName, Sections = copy.AllKeys }, Json);
        using var closing = await PutAsync(client, "manifest", manifest, ct);
        if (closing.StatusCode == HttpStatusCode.Conflict)
        {
            // Cloud thiếu phần đã gửi trước đây (vừa tạo lại CSDL): lần sau gửi lại từ đầu
            _mark = null;
            _sent.Clear();
        }
        closing.EnsureSuccessStatusCode();
        _mark = copy.Mark;
        monitor.Sent(copy.AsOf);
    }

    private static Task<HttpResponseMessage> PutAsync(HttpClient client, string path, byte[] json, CancellationToken ct)
    {
        var content = new ByteArrayContent(json);
        content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        return client.PutAsync(path, content, ct);
    }
}

internal static class ReportCopySetup
{
    public static void AddReportCopy(this WebApplicationBuilder builder)
    {
        builder.Services.Configure<ReportCopyOptions>(builder.Configuration.GetSection(ReportCopyOptions.Section));
        builder.Services.AddSingleton<ReportCopyMonitor>();
        builder.Services.AddHostedService<ReportCopySender>();
        builder.Services.AddHttpClient(ReportCopySender.ClientName, (services, client) =>
        {
            var options = services.GetRequiredService<IOptions<ReportCopyOptions>>().Value;
            client.BaseAddress = new Uri(options.Url.TrimEnd('/') + "/");
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", options.Key);
            client.Timeout = TimeSpan.FromSeconds(30);
        });
    }
}
