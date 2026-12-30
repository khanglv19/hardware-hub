using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using HardwareHub.Application.Cash;
using HardwareHub.Application.Reports;
using HardwareHub.Application.Sales;
using HardwareHub.Contracts;
using HardwareHub.Domain.Cash;
using HardwareHub.Domain.Common;
using HardwareHub.Domain.Pricing;
using HardwareHub.Domain.Sales;
using HardwareHub.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace HardwareHub.IntegrationTests;

/// <summary>Máy cửa hàng gửi bản sao báo cáo lên cloud, và những việc không được làm từ xa.</summary>
public sealed partial class ApiTests
{
    /// <summary>Cloud giả: nhớ từng phần đã nhận, có thể giả rớt mạng hoặc mất dữ liệu.</summary>
    private sealed class FakeCloud : HttpMessageHandler
    {
        public readonly ConcurrentDictionary<string, string> Sections = new();
        public readonly ConcurrentQueue<string> Puts = new();
        public JsonElement? Manifest;
        public volatile bool Offline;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            if (Offline) throw new HttpRequestException("Không có mạng");
            request.Method.ShouldBe(HttpMethod.Put);
            request.Headers.Authorization!.ToString().ShouldBe("Bearer khoa-thu");
            var key = request.RequestUri!.Segments[^1];
            var json = await request.Content!.ReadAsStringAsync(ct);
            Puts.Enqueue(key);
            if (key != "manifest") { Sections[key] = json; return new(HttpStatusCode.NoContent); }
            var manifest = JsonDocument.Parse(json).RootElement;
            if (manifest.GetProperty("sections").EnumerateArray().Any(s => !Sections.ContainsKey(s.GetString()!))) return new(HttpStatusCode.Conflict);
            Manifest = manifest;
            return new(HttpStatusCode.NoContent);
        }

        public async Task<string[]> NextAsync(Func<bool> done)
        {
            for (var i = 0; !done(); i++)
            {
                i.ShouldBeLessThan(200, "Không thấy bản sao được gửi");
                await Task.Delay(50);
            }
            var puts = Puts.ToArray();
            Puts.Clear();
            return puts;
        }
    }

    [Fact]
    public async Task Report_copy_is_sent_after_close_out_and_never_contains_phones()
    {
        var cloud = new FakeCloud();
        var customer = await _cashier.QuickAddCustomerAsync("Anh Ba", "0909123456");
        using (var web = await WebAsync())
            (await PutAsync(web, $"customers/{customer.Id}", new CustomerRequest(null, "Anh Ba", "0909123456", null, PriceTier.Retail, 5_000_000, 30, null))).EnsureSuccessStatusCode();
        await _cashier.ChangeCartCustomerAsync(customer.Id);
        await _cashier.AddCartItemAsync(_product, _unit, 2);
        var cart = await _cashier.GetCartAsync();
        await _cashier.CheckoutAsync(new CheckoutRequest(cart.Total, [new CheckoutPayment(PaymentMethod.Cash, 40_000)]), NewKey());

        await using var api = _factory.WithWebHostBuilder(b =>
        {
            b.UseSetting("ReportCopy:Url", "https://cloud.example/");
            b.UseSetting("ReportCopy:Key", "khoa-thu");
            b.ConfigureServices(s => s.AddHttpClient("ReportCopy").ConfigurePrimaryHttpMessageHandler(() => cloud));
        });
        var cashier = new HardwareHubClient(api.CreateClient());

        // Lần đầu gửi đủ: 12 tháng doanh thu và 5 phần còn lại, chốt bằng danh sách
        (await cloud.NextAsync(() => cloud.Manifest is not null)).Length.ShouldBe(12 + 5 + 1);
        string.Concat(cloud.Sections.Values).ShouldNotContain("0909123456");
        cloud.Sections["customer-debts"].ShouldContain("Anh Ba");
        var figures = JsonDocument.Parse(cloud.Sections["overview"]).RootElement.GetProperty("figures");
        figures.GetProperty("todayRevenue").GetInt64().ShouldBe(90_000);
        figures.GetProperty("receivables").GetInt64().ShouldBe(50_000);
        cloud.Sections[$"sales-{Today:yyyy-MM}"].ShouldContain("\"revenue\":90000");

        // Kết toán xong là gửi ngay, chỉ những phần đã đổi
        cloud.Manifest = null;
        await cashier.SignInAsync("lan", "thungan1");
        await cashier.EnsureShiftAsync();
        await cashier.CloseShiftAsync([new CashCountLine(50_000, 1)], NewKey());
        var changed = await cloud.NextAsync(() => cloud.Manifest is not null);
        changed.ShouldContain("shifts");
        changed.ShouldNotContain("customer-debts");
        changed.ShouldNotContain(k => k.StartsWith("sales-"));
        cloud.Sections["shifts"].ShouldContain("\"countedCash\":50000");

        // Cloud mất dữ liệu thì gửi lại toàn bộ; rớt mạng thì báo trên web và không làm hỏng gì
        using var admin = api.CreateClient();
        admin.DefaultRequestHeaders.Add(ApiProtocol.WebHeader, "1");
        (await admin.PostAsJsonAsync("/api/v1/session/web", new SignInRequest("chu", OwnerPassword))).EnsureSuccessStatusCode();
        async Task<JsonElement> StatusAsync() => await GetAsync<JsonElement>(admin, "report-copy");
        async Task SendUntilAsync(Func<Task<bool>> done)
        {
            for (var i = 0; !await done(); i++)
            {
                i.ShouldBeLessThan(100);
                await PostAsync(admin, "report-copy", new { });
                await Task.Delay(100);
            }
        }
        cloud.Offline = true;
        await SendUntilAsync(async () => (await StatusAsync()).GetProperty("error").GetString()?.Contains("mạng") == true);
        cloud.Offline = false;
        cloud.Sections.Clear();
        await SendUntilAsync(() => Task.FromResult(cloud.Sections.Count == 17));
        await SendUntilAsync(async () => (await StatusAsync()).GetProperty("error").ValueKind == JsonValueKind.Null);
        (await StatusAsync()).GetProperty("lastSentAt").GetDateTime().ShouldBeGreaterThan(ShopTime.Now.AddMinutes(-2));
    }

    [Fact]
    public async Task Report_copy_recomputes_an_old_month_when_an_old_sale_is_cancelled()
    {
        var sale = await SellAsync(1);
        await using var db = new HardwareHubDbContext(new DbContextOptionsBuilder<HardwareHubDbContext>().UseSqlServer(TestDatabase.ConnectionString("HardwareHub_ApiTest")).Options);
        await db.Database.ExecuteSqlAsync(
            $"UPDATE sales.SalesInvoices SET CompletedAt = DATEADD(month, -3, CompletedAt) WHERE Id = {sale.InvoiceId}");

        await using var scope = _factory.Services.CreateAsyncScope();
        var builder = scope.ServiceProvider.GetRequiredService<ReportCopyBuilder>();
        var first = await builder.BuildAsync(null, default);
        (await builder.BuildAsync(first.Mark, default)).Changed.ShouldBeEmpty();

        using var web = await WebAsync();
        (await CancelAsync(web, sale.InvoiceId, new CancelInvoiceRequest("Nhập nhầm", MoneySource.Other))).EnsureSuccessStatusCode();
        var second = await builder.BuildAsync(first.Mark, default);
        var old = $"sales-{Today.AddMonths(-3):yyyy-MM}";
        second.Changed.Select(s => s.Key).Where(k => k.StartsWith("sales-")).ShouldBe([$"sales-{Today:yyyy-MM}", old], ignoreOrder: true);
        ((CopySalesMonth)second.Changed.Single(s => s.Key == old).Content).Days.ShouldBeEmpty();
    }

    [Fact]
    public async Task Counter_work_cannot_be_done_from_outside_the_shop()
    {
        using var remote = _factory.CreateClient();
        remote.DefaultRequestHeaders.Add(ApiProtocol.WebHeader, "1");
        remote.DefaultRequestHeaders.Add(ApiProtocol.RemoteHeader, "1");
        async Task ForbiddenAsync(HttpMethod method, string path, object? body = null)
        {
            var response = await remote.SendAsync(new HttpRequestMessage(method, "/api/v1/" + path) { Content = body is null ? null : JsonContent.Create(body, body.GetType(), options: Json) });
            response.StatusCode.ShouldBe(HttpStatusCode.Forbidden, path);
        }

        await ForbiddenAsync(HttpMethod.Post, "setup", new CreateOwnerRequest("la", "Lạ", "matkhau123"));
        await ForbiddenAsync(HttpMethod.Post, "session", new SignInRequest("chu", OwnerPassword));

        var signIn = await remote.PostAsJsonAsync("/api/v1/session/web", new SignInRequest("chu", OwnerPassword));
        signIn.EnsureSuccessStatusCode();
        signIn.Headers.GetValues("Set-Cookie").Single().ShouldContain("secure", Case.Insensitive);
        remote.DefaultRequestHeaders.Add("Cookie", signIn.Headers.GetValues("Set-Cookie").Single().Split(';')[0]);
        (await remote.GetAsync("/api/v1/reports/dashboard")).EnsureSuccessStatusCode();

        await ForbiddenAsync(HttpMethod.Get, "cart");
        await ForbiddenAsync(HttpMethod.Post, "cart/items", new AddCartItemRequest(_product, _unit, 1));
        await ForbiddenAsync(HttpMethod.Get, "held-orders");
        await ForbiddenAsync(HttpMethod.Put, "shifts/current");
        await ForbiddenAsync(HttpMethod.Post, "customers/quick", new QuickAddCustomerRequest("Lạ", "0900000000"));
    }

    /// <summary>Đường mạng của cửa hàng ra ngoài chậm nên dữ liệu gửi ra được nén; trong cửa hàng thì nén chỉ tốn công.</summary>
    [Fact]
    public async Task Only_answers_leaving_the_shop_are_compressed()
    {
        using var browser = _factory.CreateDefaultClient();
        browser.DefaultRequestHeaders.Add("Accept-Encoding", "gzip, br");
        async Task<HttpResponseMessage> GetAsync(string path, bool remote)
        {
            var request = new HttpRequestMessage(HttpMethod.Get, path);
            if (remote) request.Headers.Add(ApiProtocol.RemoteHeader, "1");
            return await browser.SendAsync(request);
        }

        (await GetAsync("/api/v1/setup", remote: false)).Content.Headers.ContentEncoding.ShouldBeEmpty();
        var sent = await GetAsync("/api/v1/setup", remote: true);
        sent.EnsureSuccessStatusCode();
        sent.Content.Headers.ContentEncoding.ShouldBe(["br"]);
    }
}
