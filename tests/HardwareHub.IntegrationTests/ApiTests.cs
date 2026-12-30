using System.Net;
using System.Net.Http.Json;
using HardwareHub.Application.Abstractions;
using HardwareHub.Application.Abstractions.Messaging;
using HardwareHub.Application.Abstractions.Services;
using HardwareHub.Application.Cash;
using HardwareHub.Application.Catalog;
using HardwareHub.Application.Identity;
using HardwareHub.Application.Partners;
using HardwareHub.Application.Pricing;
using HardwareHub.Application.Purchasing;
using HardwareHub.Application.Sales;
using HardwareHub.Contracts;
using HardwareHub.Domain.Common;
using HardwareHub.Domain.Identity;
using HardwareHub.Domain.Pricing;
using HardwareHub.Domain.Sales;
using HardwareHub.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace HardwareHub.IntegrationTests;

/// <summary>API chạy thật trong bộ nhớ trên SQL Server thật, gọi bằng đúng <see cref="HardwareHubClient"/> mà app dùng.</summary>
public sealed partial class ApiTests : IAsyncLifetime
{
    private const string OwnerPassword = "matkhau123";
    private readonly WebApplicationFactory<Program> _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
    {
        b.UseSetting("ConnectionStrings:HardwareHub", TestDatabase.ConnectionString("HardwareHub_ApiTest"));
        b.UseSetting("LogFolder", Path.Combine(Path.GetTempPath(), "hardwarehub-api-test"));
        // Không chạy tự sao lưu khi test
        b.ConfigureServices(s => s.Remove(s.Single(d => d.ImplementationType?.Name == "AutoBackup")));
    });
    private readonly HardwareHubClient _owner;
    private readonly HardwareHubClient _cashier;
    private Guid _product;
    private Guid _unit;

    public ApiTests()
    {
        using (var db = new HardwareHubDbContext(new DbContextOptionsBuilder<HardwareHubDbContext>()
                   .UseSqlServer(TestDatabase.ConnectionString("HardwareHub_ApiTest")).Options))
            db.Database.EnsureDeleted();
        _owner = new HardwareHubClient(_factory.CreateClient());
        _cashier = new HardwareHubClient(_factory.CreateClient());
    }

    /// <summary>Chủ tạo tài khoản qua API; hàng, kho và nhân viên tạo thẳng qua Application vì thuộc phần web quản trị.</summary>
    public async Task InitializeAsync()
    {
        await WaitUntilReadyAsync();
        (await _owner.IsSetupRequiredAsync()).ShouldBeTrue();
        var owner = await _owner.CreateOwnerAsync(new CreateOwnerRequest("chu", "Chủ", OwnerPassword));
        (await _owner.IsSetupRequiredAsync()).ShouldBeFalse();

        var admin = new Admin(owner);
        _product = await SendAs(admin, new CreateProductCommand("LED9", "Bóng đèn LED 9W", "cái", [], [new PriceInput("cái", PriceTier.Retail, 45_030)], []));
        await SendAs(admin, new EnsureShiftOpenCommand());
        var supplier = await SendAs(admin, new SaveSupplierCommand(null, null, "Rạng Đông", null, null, null));
        await SendAs(admin, new SaveUserCommand(null, "lan", "Chị Lan", Role.Cashier, true, "thungan1"));
        await _cashier.SignInAsync("lan", "thungan1");
        _unit = (await _cashier.SearchProductsAsync("LED9")).Single().Units.Single().Id;
        await SendAs(admin, new ReceiveGoodsCommand(supplier, [new ReceiveLine(_product, _unit, 100, 30_000)], PaidAmount: 0));
        await _cashier.EnsureShiftAsync();
    }

    public async Task DisposeAsync() => await _factory.DisposeAsync();

    private async Task WaitUntilReadyAsync()
    {
        for (var i = 0; ; i++)
        {
            try { await _owner.IsSetupRequiredAsync(); return; }
            catch (ServerUnavailableException) when (i < 120) { await Task.Delay(500); }
        }
    }

    private sealed class Admin(SignedInUser user) : ICurrentUser
    {
        public Guid UserId => user.Id;
        public string DisplayName => user.DisplayName;
        public Role Roles => user.Roles;
        public bool IsAuthenticated => true;
    }

    private async Task<T> SendAs<T>(Admin admin, ICommand<T> command)
    {
        await using var services = new ServiceCollection().AddLogging().AddSingleton<ICurrentUser>(admin)
            .Also(s => { Application.DependencyInjection.AddApplication(s); Infrastructure.DependencyInjection.AddInfrastructure(s, TestDatabase.ConnectionString("HardwareHub_ApiTest")); })
            .BuildServiceProvider();
        await using var scope = services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IDispatcher>().SendAsync(command);
    }

    private static string NewKey() => Guid.NewGuid().ToString("N");
    private static CheckoutRequest Pay(CartDto cart, long amount, PaymentMethod method = PaymentMethod.Cash) => new(cart.Total, [new CheckoutPayment(method, amount)]);
    private static DateOnly Today => DateOnly.FromDateTime(ShopTime.Now);

    [Fact]
    public async Task Counter_day_over_http()
    {
        // Quét, treo đơn, mở lại, thanh toán
        var found = (await _cashier.ScanAsync("LED9")).ShouldNotBeNull();
        found.Prices[_unit].Price.ShouldBe(45_000);
        (await _cashier.ScanAsync("KHONG-CO")).ShouldBeNull();
        await _cashier.AddCartItemAsync(_product, _unit, 3);
        (await _cashier.HoldCartAsync()).Lines.ShouldBeEmpty();
        var held = (await _cashier.GetHeldOrdersAsync()).ShouldHaveSingleItem();
        var cart = await _cashier.ResumeHeldOrderAsync(held.OrderId!.Value);
        cart.Total.ShouldBe(135_000);

        // Gửi lại cùng khóa (mất mạng giữa chừng) thì nhận đúng hóa đơn cũ
        var key = NewKey();
        var sale = await _cashier.CheckoutAsync(Pay(cart, 135_000), key);
        (await _cashier.CheckoutAsync(Pay(cart, 135_000), key)).ShouldBe(sale);
        (await _cashier.SearchInvoicesAsync(Today, Today)).ShouldHaveSingleItem().Number.ShouldBe(sale.Number);

        // In lần đầu rồi in lại
        (await _cashier.PrintInvoiceAsync(sale.InvoiceId)).Copy.ShouldBe(1);
        (await _cashier.PrintInvoiceAsync(sale.InvoiceId)).Copy.ShouldBe(2);

        // Trả 1 cái trong ngày
        var returnable = await _cashier.GetReturnableInvoiceAsync(sale.InvoiceId);
        var refund = await _cashier.CreateReturnAsync(new CustomerReturnRequest(sale.InvoiceId, null,
            [new ReturnLineRequest(returnable.Lines.Single().InvoiceLineId, 1)], null, 0, RefundMethod.Cash, "Khách đổi ý"), NewKey());
        refund.Refund.ShouldBe(45_000);

        // Chi vặt rồi kết toán: đếm 1 tờ 50.000đ; doanh thu và chênh lệch chỉ có sau khi lưu
        var typo = await _cashier.RecordExpenseAsync(100_000, "Mua nước", NewKey());
        await _cashier.CancelExpenseAsync(typo.Number, "Gõ dư một số 0", NewKey());
        var water = await _cashier.RecordExpenseAsync(10_000, "Mua nước", NewKey());
        (await _cashier.GetMyExpensesAsync()).ShouldBe([typo with { CancelReason = "Gõ dư một số 0" }, water]);
        var shift = await _cashier.EnsureShiftAsync();
        var result = await _cashier.CloseShiftAsync([new CashCountLine(50_000, 1)], NewKey());
        result.ShiftId.ShouldBe(shift.ShiftId);
        result.Variance.ShouldBe(50_000 - (shift.Float + 135_000 - 45_000 - 10_000));
        using var web = await WebAsync();
        (await GetAsync<List<ShiftExpenseDto>>(web, $"shift-reviews/{shift.ShiftId}/expenses")).ShouldBe(result.Expenses);
    }

    [Fact]
    public async Task Cashier_finds_a_product_code_by_name_and_sees_everything_but_the_cost()
    {
        using var web = await WebAsync();
        var category = (await ReadAsync<Saved>(await PostAsync(web, "categories", new { name = "Ống nước" }))).Id;
        var brand = (await ReadAsync<Saved>(await PostAsync(web, "brands", new { name = "Bình Minh" }))).Id;
        var pipe = await ReadAsync<ProductDetailDto>(await PostAsync(web, "products", new
        {
            code = "", name = "Ống PVC 21", baseUnit = "cây", categoryId = category, brandId = brand, units = new[] { new { name = "bó", factor = 10 } },
            prices = new[] { new { unitName = "cây", tier = "Retail", price = 30_000 }, new { unitName = "cây", tier = "Dealer", price = 26_000 } },
        }));
        ProductUpdateRequest Pipe(bool discontinued) => new("Ống PVC 21", "ống nhựa 21", "dày 1,6mm", category, brand, 8, "Kệ 3", true, true, discontinued,
            pipe.Units.Select(u => new UnitEdit(u.Id, u.Name, u.Factor)).ToList(), discontinued ? [] : ["8930001"]);
        (await PutAsync(web, $"products/{pipe.Id}", Pipe(discontinued: false))).EnsureSuccessStatusCode();
        await PostAsync(web, "promotions", new PromotionRequest("Khai trương", Today, Today, PromotionKind.Percent, 10, true, [pipe.Id]));

        // Không nhớ mã: gõ tên không dấu, tên gọi khác, quét mã vạch hoặc lọc theo nhóm đều ra
        foreach (var text in new[] { "ong 21", "nhua 21", "8930001", pipe.Code })
            (await _cashier.LookupProductsAsync(text)).ShouldHaveSingleItem().Product.Code.ShouldBe(pipe.Code, text);
        var found = (await _cashier.LookupProductsAsync("", category)).ShouldHaveSingleItem();
        found.Prices[pipe.Units.Single(u => u.IsBase).Id].Price.ShouldBe(27_000);
        found.Product.Category.ShouldBe("10 · Ống nước");
        (await _cashier.LookupProductsAsync("8930001", Guid.NewGuid())).ShouldHaveSingleItem("quét mã vạch thì bỏ qua nhóm đang lọc");
        (await _cashier.LookupProductsAsync("")).Count.ShouldBe(2);
        (await _cashier.LookupProductsAsync("", skip: 1, take: 1)).ShouldHaveSingleItem().Product.Code.ShouldBe("LED9");
        (await _cashier.GetCategoriesAsync()).ShouldHaveSingleItem().Id.ShouldBe(category);

        var info = await _cashier.GetProductInfoAsync(pipe.Id);
        (info.Code, info.Name, info.Aliases, info.Specification).ShouldBe((pipe.Code, "Ống PVC 21", "ống nhựa 21", "dày 1,6mm"));
        (info.Category, info.Brand, info.Location, info.MinStock).ShouldBe(("10 · Ống nước", "Bình Minh", "Kệ 3", 8));
        (info.SoldByWeight, info.AllowCutting, info.IsDiscontinued, info.OnHand).ShouldBe((true, true, false, 0));
        info.Barcodes.ShouldBe(["8930001"]);
        info.Units.Select(u => (u.Name, u.Factor, u.Price?.RegularPrice, u.Price?.Price, u.Price?.PromotionName))
            .ShouldBe([("cây", 1, 30_000L, 27_000L, "Khai trương"), ("bó", 10, null, null, null)]);

        // Giá vốn và giá của nhóm khách khác không được gửi xuống quầy
        using var counter = await WebAsync("lan", "thungan1");
        var raw = await counter.GetStringAsync($"/api/v1/products/{pipe.Id}/info");
        raw.ShouldNotContain("cost", Case.Insensitive);
        raw.ShouldNotContain("26000");
        (await counter.GetAsync($"/api/v1/products/{Guid.NewGuid()}/info")).StatusCode.ShouldBe(HttpStatusCode.NotFound);

        // Hàng ngừng bán vẫn tra được và có ghi rõ
        (await PutAsync(web, $"products/{pipe.Id}", Pipe(discontinued: true))).EnsureSuccessStatusCode();
        (await _cashier.LookupProductsAsync("ong 21")).ShouldHaveSingleItem().Product.IsDiscontinued.ShouldBeTrue();
        (await _cashier.SearchProductsAsync("ong 21")).ShouldBeEmpty();
    }

    [Fact]
    public async Task Search_puts_names_that_start_with_the_typed_words_first()
    {
        using var web = await WebAsync();
        foreach (var (code, name, aliases) in new[] { ("210008", "Xi phông chậu rửa", "ống xả"), ("300001", "Ống PVC 21", ""), ("300002", "Kìm 210008 mm", "") })
            (await PostAsync(web, "products", new { code, name, aliases, baseUnit = "cái" })).EnsureSuccessStatusCode();

        // Mã 210008 bắt đầu bằng 21 và xi phông có tên gọi khác là ống xả, nhưng người tìm "ong 21" cần ống 21
        (await _cashier.LookupProductsAsync("ong 21")).Select(p => p.Product.Code).ShouldBe(["300001", "210008"]);
        (await _cashier.LookupProductsAsync("210008")).Select(p => p.Product.Code).ShouldBe(["210008", "300002"], "gõ đúng mã thì món đó đứng đầu");
        (await _cashier.LookupProductsAsync("")).Select(p => p.Product.Code).ShouldBe(["210008", "300001", "300002", "LED9"]);
    }

    [Fact]
    public async Task Credit_sale_quick_customer_and_debt_collection()
    {
        // Khách thêm nhanh có hạn mức 0: không cho nợ, kể cả có người duyệt
        var customer = await _cashier.QuickAddCustomerAsync("Anh Tư", "0909123456");
        await _cashier.ChangeCartCustomerAsync(customer.Id);
        var cart = await _cashier.AddCartItemAsync(_product, _unit, 2);
        await Should.ThrowAsync<DomainException>(() => _cashier.CheckoutAsync(new CheckoutRequest(cart.Total, []), NewKey()));
        await Should.ThrowAsync<DomainException>(() => _cashier.CheckoutAsync(new CheckoutRequest(cart.Total, [], new ApprovalCredentials("chu", OwnerPassword)), NewKey()));

        // Quản trị đặt hạn mức 50.000đ: nợ 90.000đ cần duyệt, duyệt xong thì bán được
        await SendAs(new Admin((await SignInInfoAsync())), new SaveCustomerCommand(customer.Id, customer.Code, customer.Name, customer.Phone, null, customer.Tier, 50_000, 30, null));
        await Should.ThrowAsync<ApprovalRequiredException>(() => _cashier.CheckoutAsync(new CheckoutRequest(cart.Total, []), NewKey()));
        var sale = await _cashier.CheckoutAsync(new CheckoutRequest(cart.Total, [], new ApprovalCredentials("chu", OwnerPassword)), NewKey());
        sale.Debt.ShouldBe(90_000);

        (await _cashier.GetDebtorsAsync()).ShouldHaveSingleItem().Outstanding.ShouldBe(90_000);
        (await _cashier.GetOpenDebtItemsAsync(customer.Id)).ShouldHaveSingleItem();
        var key = NewKey();
        var receipt = await _cashier.CollectDebtAsync(new CollectDebtRequest(customer.Id, 40_000, PaymentMethod.Cash), key);
        (await _cashier.CollectDebtAsync(new CollectDebtRequest(customer.Id, 40_000, PaymentMethod.Cash), key)).PaymentId.ShouldBe(receipt.PaymentId);
        (await _cashier.GetDebtReceiptAsync(receipt.PaymentId)).BalanceAfter.ShouldBe(50_000);
    }

    private async Task<SignedInUser> SignInInfoAsync() => await _owner.SignInAsync("chu", OwnerPassword);

    [Fact]
    public async Task Api_checks_session_permission_and_input_on_every_request()
    {
        using var raw = _factory.CreateClient();
        (await raw.GetAsync("/health")).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await raw.GetAsync("/api/v1/cart")).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        await Should.ThrowAsync<SessionExpiredException>(() => new HardwareHubClient(raw).GetCartAsync());

        // Đã có chủ thì không tạo thêm tài khoản quản trị qua đường cài đặt lần đầu
        await Should.ThrowAsync<Exception>(() => new HardwareHubClient(raw).CreateOwnerAsync(new CreateOwnerRequest("gian", "Gian", "matkhau999")));

        var signIn = await (await raw.PostAsJsonAsync("/api/v1/session", new SignInRequest("lan", "thungan1"))).Content.ReadFromJsonAsync<Token>();
        raw.DefaultRequestHeaders.Authorization = new("Bearer", signIn!.Value);
        (await raw.GetAsync($"/api/v1/counter-actions?from={Today:yyyy-MM-dd}&to={Today:yyyy-MM-dd}")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await raw.GetAsync($"/api/v1/shift-reviews?from={Today:yyyy-MM-dd}&to={Today:yyyy-MM-dd}")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        // Thiếu khóa chống ghi trùng thì từ chối thanh toán
        var noKey = await raw.PostAsJsonAsync("/api/v1/cart/checkout", new { expectedTotal = 0, payments = Array.Empty<object>() });
        noKey.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await noKey.Content.ReadAsStringAsync()).ShouldContain("Idempotency-Key");
        // Trước khi kết toán không lộ tiền lý thuyết
        var shift = await raw.PutAsync("/api/v1/shifts/current", null);
        (await shift.Content.ReadAsStringAsync()).ShouldNotContain("expected", Case.Insensitive);

        // Đăng xuất thì token hết dùng được
        await raw.DeleteAsync("/api/v1/session");
        (await raw.GetAsync("/api/v1/cart")).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    private sealed record Token([property: System.Text.Json.Serialization.JsonPropertyName("token")] string Value);

    [Fact]
    public async Task Cashier_changes_own_password_and_owner_reviews_the_counter_log()
    {
        await Should.ThrowAsync<Exception>(() => _cashier.ChangePasswordAsync("sai-mat-khau", "thungan2"));
        await _cashier.ChangePasswordAsync("thungan1", "thungan2");
        await _cashier.AddCartItemAsync(_product, _unit, 1); // phiên đang dùng vẫn còn
        await new HardwareHubClient(_factory.CreateClient()).SignInAsync("lan", "thungan2");

        using var raw = _factory.CreateClient();
        var token = await (await raw.PostAsJsonAsync("/api/v1/session", new SignInRequest("chu", OwnerPassword))).Content.ReadFromJsonAsync<Token>();
        raw.DefaultRequestHeaders.Authorization = new("Bearer", token!.Value);
        var log = await raw.GetFromJsonAsync<List<CounterActionDto>>($"/api/v1/counter-actions?from={Today:yyyy-MM-dd}&to={Today:yyyy-MM-dd}", ApiProtocol.CreateJsonOptions());
        log!.ShouldHaveSingleItem().Kind.ShouldBe(CounterActionKind.AddItem);
        (await raw.GetAsync($"/api/v1/shift-reviews?from={Today:yyyy-MM-dd}&to={Today:yyyy-MM-dd}")).StatusCode.ShouldBe(HttpStatusCode.OK);
    }
}

internal static class FluentExtensions
{
    public static T Also<T>(this T value, Action<T> action) { action(value); return value; }
}
