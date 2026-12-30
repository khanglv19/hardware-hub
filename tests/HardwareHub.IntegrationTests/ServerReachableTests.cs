using System.Net;
using HardwareHub.Contracts;
using Shouldly;

namespace HardwareHub.IntegrationTests;

/// <summary>Thanh trạng thái của app hỏi máy chủ vài giây một lần: phải trả lời được hoặc không, không ném lỗi và không treo.</summary>
public sealed class ServerReachableTests
{
    [Fact]
    public async Task Reachable_only_when_the_server_answers_properly_and_in_time()
    {
        (await Ask((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("""{"required":false}""", null, "application/json") }))).ShouldBeTrue();
        (await Ask((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.InternalServerError)))).ShouldBeFalse("máy chủ chạy nhưng không đọc được CSDL");
        (await Ask((_, _) => throw new HttpRequestException("từ chối kết nối"))).ShouldBeFalse("dịch vụ đang tắt");
        (await Ask(async (_, ct) => { await Task.Delay(Timeout.Infinite, ct); return new(); }, waitMs: 200)).ShouldBeFalse("máy chủ treo");
    }

    /// <summary>Chờ dài khi máy chủ có trả lời, để máy đang bận chạy test khác không làm hỏng kết quả.</summary>
    private static Task<bool> Ask(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> answer, int waitMs = 30_000) =>
        new HardwareHubClient(new HttpClient(new Stub(answer)) { BaseAddress = new Uri("http://may-chu") }).IsReachableAsync(TimeSpan.FromMilliseconds(waitMs));

    private sealed class Stub(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> answer) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => answer(request, cancellationToken);
    }
}
