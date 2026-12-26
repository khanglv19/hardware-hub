using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using HardwareHub.Application.Cash;
using HardwareHub.Application.Catalog;
using HardwareHub.Application.Partners;
using HardwareHub.Application.Pricing;
using HardwareHub.Application.Reports;
using HardwareHub.Application.Sales;
using HardwareHub.Contracts;
using HardwareHub.Domain.Common;
using HardwareHub.Domain.Inventory;
using HardwareHub.Domain.Pricing;
using HardwareHub.Domain.Sales;

namespace HardwareHub.IntegrationTests;

/// <summary>Phần API dành cho web quản trị, gọi như trình duyệt gọi: cookie phiên và đầu mục của web.</summary>
public sealed partial class ApiTests
{
    private static readonly JsonSerializerOptions Json = ApiProtocol.CreateJsonOptions();

    private async Task<HttpClient> WebAsync(string username = "chu", string password = OwnerPassword)
    {
        var http = _factory.CreateClient();
        http.DefaultRequestHeaders.Add(ApiProtocol.WebHeader, "1");
        (await http.PostAsJsonAsync("/api/v1/session/web", new SignInRequest(username, password))).EnsureSuccessStatusCode();
        return http;
    }

    private static async Task<T> ReadAsync<T>(HttpResponseMessage response)
    {
        response.IsSuccessStatusCode.ShouldBeTrue(await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<T>(Json))!;
    }

    private static async Task<T> GetAsync<T>(HttpClient web, string path) => await ReadAsync<T>(await web.GetAsync("/api/v1/" + path));
    private static Task<HttpResponseMessage> PostAsync(HttpClient web, string path, object body) => web.PostAsJsonAsync("/api/v1/" + path, body, Json);
    private static Task<HttpResponseMessage> PutAsync(HttpClient web, string path, object body) => web.PutAsJsonAsync("/api/v1/" + path, body, Json);
    private static string Period => $"from={Today:yyyy-MM-dd}&to={Today:yyyy-MM-dd}";

    private static Task<HttpResponseMessage> CancelAsync(HttpClient web, Guid invoice, CancelInvoiceRequest body)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/invoices/{invoice}/cancel") { Content = JsonContent.Create(body, options: Json) };
        request.Headers.Add(ApiProtocol.IdempotencyHeader, NewKey());
        return web.SendAsync(request);
    }

    private async Task<CheckoutResult> SellAsync(decimal quantity)
    {
        var cart = await _cashier.AddCartItemAsync(_product, _unit, quantity);
        return await _cashier.CheckoutAsync(Pay(cart, cart.Total), NewKey());
    }

    private sealed record Saved(Guid Id);

    [Fact]
    public async Task Web_session_uses_a_cookie_that_other_sites_cannot_borrow()
    {
        using var http = _factory.CreateClient();
        (await http.PostAsJsonAsync("/api/v1/session/web", new SignInRequest("chu", OwnerPassword))).StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        http.DefaultRequestHeaders.Add(ApiProtocol.WebHeader, "1");
        var signIn = await http.PostAsJsonAsync("/api/v1/session/web", new SignInRequest("chu", OwnerPassword));
        var cookie = signIn.Headers.GetValues("Set-Cookie").ShouldHaveSingleItem();
        cookie.ShouldContain("httponly", Case.Insensitive);
        cookie.ShouldContain("samesite=strict", Case.Insensitive);
        (await signIn.Content.ReadAsStringAsync()).ShouldNotContain("token", Case.Insensitive);
        (await http.GetAsync("/api/v1/session")).StatusCode.ShouldBe(HttpStatusCode.OK);

        // Có cookie nhưng thiếu đầu mục của web thì không ghi được gì
        http.DefaultRequestHeaders.Remove(ApiProtocol.WebHeader);
        (await http.PostAsJsonAsync("/api/v1/brands", new NameRequest("Lạ"))).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);

        http.DefaultRequestHeaders.Add(ApiProtocol.WebHeader, "1");
        (await http.DeleteAsync("/api/v1/session")).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await http.GetAsync("/api/v1/session")).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Cashier_cannot_use_admin_endpoints()
    {
        using var web = await WebAsync("lan", "thungan1");
        string[] reads = ["reports/dashboard", $"reports/sales?{Period}", "reports/stock", "reports/debt-aging?party=Customer", "promotions", "suppliers",
            "catalog", $"products/{_product}", $"products/{_product}/price-history", "shifts/open", $"counter-actions?{Period}", $"shift-reviews?{Period}"];
        foreach (var path in reads) (await web.GetAsync("/api/v1/" + path)).StatusCode.ShouldBe(HttpStatusCode.Forbidden, path);

        var sale = await SellAsync(1);
        (await CancelAsync(web, sale.InvoiceId, new CancelInvoiceRequest("Thử", RefundSource.Other))).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await PutAsync(web, $"products/{_product}/prices", new ProductPricesRequest([new PriceChange(_unit, PriceTier.Retail, 1)]))).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await PostAsync(web, "customers", new CustomerRequest(null, "Tự thêm", null, null, PriceTier.Dealer, 9_000_000, 30, null))).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Cancelling_on_the_web_takes_the_refund_from_the_chosen_source()
    {
        using var web = await WebAsync();
        var fromDrawer = await SellAsync(1);
        var fromElsewhere = await SellAsync(2);
        var partlyReturned = await SellAsync(3);

        // Đã thu tiền thì phải nói rõ tiền hoàn lấy từ đâu; lấy từ két thì phải chọn ca
        (await CancelAsync(web, fromDrawer.InvoiceId, new CancelInvoiceRequest("Nhập nhầm"))).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await CancelAsync(web, fromDrawer.InvoiceId, new CancelInvoiceRequest("Nhập nhầm", RefundSource.Drawer))).StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        var shifts = await GetAsync<List<OpenShiftItem>>(web, "shifts/open");
        var shift = shifts.Single(s => s.CashierName == "Chị Lan");
        var cancelled = await ReadAsync<InvoiceDetailDto>(await CancelAsync(web, fromDrawer.InvoiceId, new CancelInvoiceRequest("Nhập nhầm", RefundSource.Drawer, shift.ShiftId)));
        cancelled.Status.ShouldBe(SalesInvoiceStatus.Cancelled);
        cancelled.RefundedFrom.ShouldBe(RefundSource.Drawer);
        cancelled.CancelledBy.ShouldBe("Chủ");
        (await ReadAsync<InvoiceDetailDto>(await CancelAsync(web, fromElsewhere.InvoiceId, new CancelInvoiceRequest("Khách trả", RefundSource.Other)))).RefundedFrom.ShouldBe(RefundSource.Other);

        // Đã trả một phần hàng thì không hủy cả hóa đơn, tránh hoàn tiền hai lần
        var line = (await _cashier.GetReturnableInvoiceAsync(partlyReturned.InvoiceId)).Lines.Single();
        await _cashier.CreateReturnAsync(new CustomerReturnRequest(partlyReturned.InvoiceId, null, [new ReturnLineRequest(line.InvoiceLineId, 1)], null, 0, RefundMethod.Cash, "Lỗi"), NewKey());
        (await CancelAsync(web, partlyReturned.InvoiceId, new CancelInvoiceRequest("Hủy", RefundSource.Other))).StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await GetAsync<List<ReturnListItem>>(web, $"returns?{Period}")).ShouldHaveSingleItem().Refund.ShouldBe(45_000);

        // Két chỉ giảm phần lấy từ két: bán 45 + 90 + 135, hoàn 45 từ két, trả hàng 45; phần 90 hoàn từ nguồn khác không tính
        var opening = (await _cashier.EnsureShiftAsync()).Float;
        await _cashier.CloseShiftAsync([new CashCountLine(1_000, (int)(opening / 1_000) + 180)], NewKey());
        var review = (await GetAsync<List<ShiftReviewDto>>(web, $"shift-reviews?{Period}")).Single(s => s.ShiftId == shift.ShiftId);
        review.ExpectedCash.ShouldBe(opening + 270_000 - 45_000 - 45_000);

        // Ca vừa kết toán thì không rút tiền từ két đó nữa
        (await GetAsync<List<OpenShiftItem>>(web, "shifts/open")).ShouldNotContain(s => s.ShiftId == shift.ShiftId);
        var report = await GetAsync<SalesReport>(web, $"reports/sales?{Period}");
        report.CancelledInvoices.ShouldBe(2);
        report.Revenue.ShouldBe(135_000 - 45_000);
        (await GetAsync<DashboardDto>(web, "reports/dashboard")).TodayRevenue.ShouldBe(90_000);
    }

    [Fact]
    public async Task Prices_and_promotions_set_on_the_web_apply_at_the_counter()
    {
        using var web = await WebAsync();
        var created = await ReadAsync<ProductDetailDto>(await PostAsync(web, "products", new
        {
            code = "ONG21", name = "Ống PVC 21", baseUnit = "cây", units = new[] { new { name = "bó", factor = 10 } },
            prices = new[] { new { unitName = "cây", tier = "Retail", price = 30_000 } }, minStock = 5,
        }));
        created.Units.Count.ShouldBe(2);
        var updated = await ReadAsync<ProductDetailDto>(await PutAsync(web, $"products/{created.Id}", new ProductUpdateRequest("Ống PVC 21 Bình Minh", null, null, null, null, 8,
            "Kệ 3", false, true, false, created.Units.Select(u => new UnitEdit(u.Id, u.Name, u.Factor)).ToList(), ["8930001"])));
        updated.Barcodes.ShouldBe(["8930001"]);
        updated.MinStock.ShouldBe(8);

        (await PutAsync(web, $"products/{_product}/prices", new ProductPricesRequest([new PriceChange(_unit, PriceTier.Retail, 50_000)], "Tăng giá"))).EnsureSuccessStatusCode();
        (await _cashier.ScanAsync("LED9"))!.Prices[_unit].Price.ShouldBe(50_000);

        // Đổi hàng loạt: xem trước, áp dụng, và áp dụng lại bản xem trước cũ thì bị từ chối
        var preview = await ReadAsync<List<PriceChangePreview>>(await PostAsync(web, "bulk-price-changes/preview",
            new BulkPriceChangeQuery(null, null, "LED", [PriceTier.Retail], null, 10, 1_000)));
        preview.ShouldHaveSingleItem().NewPrice.ShouldBe(55_000);
        var apply = new ApplyBulkPriceChangeCommand(preview, "Nhà máy tăng 10%");
        (await PostAsync(web, "bulk-price-changes", apply)).EnsureSuccessStatusCode();
        (await PostAsync(web, "bulk-price-changes", apply)).StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await _cashier.ScanAsync("LED9"))!.Prices[_unit].Price.ShouldBe(55_000);
        (await GetAsync<List<PriceHistoryDto>>(web, $"products/{_product}/price-history")).Count.ShouldBe(3);

        var promotion = await ReadAsync<Saved>(await PostAsync(web, "promotions", new PromotionRequest("Khai trương", Today, Today, PromotionKind.Percent, 20, true, [_product])));
        (await _cashier.ScanAsync("LED9"))!.Prices[_unit].Price.ShouldBe(44_000);
        (await PutAsync(web, $"promotions/{promotion.Id}", new PromotionRequest("Khai trương", Today, Today, PromotionKind.Percent, 20, false, [_product]))).EnsureSuccessStatusCode();
        (await _cashier.ScanAsync("LED9"))!.Prices[_unit].Price.ShouldBe(55_000);
        (await GetAsync<List<PromotionDto>>(web, "promotions")).ShouldHaveSingleItem().IsActive.ShouldBeFalse();
    }

    [Fact]
    public async Task Web_shows_the_rounded_counter_price_and_sales_without_cost()
    {
        using var web = await WebAsync();
        (await GetAsync<List<ProductSearchItem>>(web, "products?search=LED9")).ShouldHaveSingleItem().Units.ShouldHaveSingleItem().CounterPrice.ShouldBe(45_000);
        var price = (await GetAsync<ProductDetailDto>(web, $"products/{_product}")).Prices.ShouldHaveSingleItem();
        price.Price.ShouldBe(45_480);
        price.CounterPrice.ShouldBe(45_000);

        await SellAsync(1);
        (await GetAsync<DashboardDto>(web, "reports/dashboard")).MonthMissingCost.ShouldBe(0);

        // Bán hàng chưa nhập kho: giá vốn bằng 0 nên báo cáo phải nói rõ
        var created = await ReadAsync<ProductDetailDto>(await PostAsync(web, "products", new
        {
            code = "MOI1", name = "Hàng chưa nhập", baseUnit = "cái", units = Array.Empty<object>(),
            prices = new[] { new { unitName = "cái", tier = "Retail", price = 20_000 } },
        }));
        var cart = await _cashier.AddCartItemAsync(created.Id, created.Units.Single().Id, 1);
        await _cashier.CheckoutAsync(Pay(cart, cart.Total), NewKey());
        (await GetAsync<SalesReport>(web, $"reports/sales?{Period}")).Products.Where(p => p.MissingCost).ShouldHaveSingleItem().Code.ShouldBe("MOI1");
        (await GetAsync<DashboardDto>(web, "reports/dashboard")).MonthMissingCost.ShouldBe(1);
    }

    [Fact]
    public async Task Customers_suppliers_and_invoice_pdf_on_the_web()
    {
        using var web = await WebAsync();
        var quick = await _cashier.QuickAddCustomerAsync("Anh Tư", "0909123456");
        (await PutAsync(web, $"customers/{quick.Id}", new CustomerRequest(quick.Code, quick.Name, quick.Phone, null, PriceTier.Contractor, 5_000_000, 45, null))).EnsureSuccessStatusCode();
        (await PostAsync(web, $"customers/{quick.Id}/projects", new CustomerProjectRequest("Nhà chú Ba"))).EnsureSuccessStatusCode();
        (await GetAsync<CustomerDto>(web, $"customers/{quick.Id}")).CreditLimit.ShouldBe(5_000_000);
        (await GetAsync<List<CustomerProjectDto>>(web, $"customers/{quick.Id}/projects")).ShouldHaveSingleItem();

        var supplier = await ReadAsync<Saved>(await PostAsync(web, "suppliers", new SupplierRequest(null, "Hòa Phát", null, null, null)));
        (await PutAsync(web, $"suppliers/{supplier.Id}", new SupplierRequest(null, "Hòa Phát", null, null, null, false))).EnsureSuccessStatusCode();
        (await GetAsync<List<SupplierDto>>(web, "suppliers")).ShouldNotContain(s => s.Id == supplier.Id);
        (await GetAsync<List<SupplierDto>>(web, "suppliers?includeInactive=true")).ShouldContain(s => s.Id == supplier.Id);

        // Mở PDF cũng tính là một lần in
        var sale = await SellAsync(1);
        var pdf = await web.PostAsync($"/api/v1/invoices/{sale.InvoiceId}/pdf?paper=A5", null);
        pdf.Content.Headers.ContentType!.MediaType.ShouldBe("application/pdf");
        (await _cashier.PrintInvoiceAsync(sale.InvoiceId)).Copy.ShouldBe(2);
    }
}
