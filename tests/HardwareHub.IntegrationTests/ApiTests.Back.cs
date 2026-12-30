using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using HardwareHub.Application.Abstractions.Services;
using HardwareHub.Application.Behaviors;
using HardwareHub.Application.Cash;
using HardwareHub.Application.Catalog;
using HardwareHub.Application.Debts;
using HardwareHub.Application.Identity;
using HardwareHub.Application.Inventory;
using HardwareHub.Application.Partners;
using HardwareHub.Application.Purchasing;
using HardwareHub.Application.Sales;
using HardwareHub.Application.Settings;
using HardwareHub.Contracts;
using HardwareHub.Domain.Common;
using HardwareHub.Domain.Identity;
using HardwareHub.Domain.Inventory;
using HardwareHub.Domain.Pricing;
using HardwareHub.Domain.Sales;

namespace HardwareHub.IntegrationTests;

/// <summary>Phần API thay cho các màn hình quản trị cũ của app: nhập hàng, kiểm kho, công nợ, Excel, người dùng, cài đặt.</summary>
public sealed partial class ApiTests
{
    private static Task<HttpResponseMessage> PayAsync(HttpClient web, string path, object body, string? key = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/" + path) { Content = JsonContent.Create(body, body.GetType(), options: Json) };
        request.Headers.Add(ApiProtocol.IdempotencyHeader, key ?? NewKey());
        return web.SendAsync(request);
    }

    private static async Task<byte[]> FileAsync(HttpResponseMessage response, string mediaType)
    {
        response.IsSuccessStatusCode.ShouldBeTrue(await response.Content.ReadAsStringAsync());
        response.Content.Headers.ContentType!.MediaType.ShouldBe(mediaType);
        return await response.Content.ReadAsByteArrayAsync();
    }

    private static Task<HttpResponseMessage> UploadAsync(HttpClient web, string path, byte[] file)
    {
        var content = new ByteArrayContent(file);
        content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        return web.PostAsync("/api/v1/" + path, content);
    }

    private async Task<(Guid Supplier, Guid Drawer)> SupplierAndDrawerAsync(HttpClient web) =>
        ((await GetAsync<List<SupplierDto>>(web, "suppliers")).Single().Id,
            (await GetAsync<List<OpenShiftItem>>(web, "shifts/open")).Single(s => s.CashierName == "Chị Lan").ShiftId);

    [Fact]
    public async Task One_permission_is_enough_for_the_work_it_names()
    {
        using var web = await WebAsync();
        var customer = await ReadAsync<Saved>(await PostAsync(web, "customers", new CustomerRequest(null, "Anh Thợ", "0900000009", null, PriceTier.Worker, 0, null, null, true)));
        (await PostAsync(web, "users", new UserRequest("khach", "Chị Khách", Role.Cashier, true, "khach123", [Permission.ManageCustomers]))).EnsureSuccessStatusCode();
        (await PostAsync(web, "users", new UserRequest("tra", "Anh Trả", Role.Cashier, true, "trahang123", [Permission.ProcessReturns]))).EnsureSuccessStatusCode();

        // Chỉ có quyền sửa khách thì vẫn thêm được công trình của khách
        using var partner = await WebAsync("khach", "khach123");
        (await PostAsync(partner, $"customers/{customer.Id}/projects", new CustomerProjectRequest("Nhà cô Ba", null))).EnsureSuccessStatusCode();

        // Chỉ có quyền nhận trả hàng thì yêu cầu phải tới được nghiệp vụ: ở đây là lỗi chưa mở ca, không phải lỗi quyền
        using var returns = await WebAsync("tra", "trahang123");
        var sale = await SellAsync(1);
        var line = (await GetAsync<ReturnableInvoiceDto>(returns, $"invoices/{sale.InvoiceId}/returnable")).Lines[0];
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/returns")
        {
            Content = JsonContent.Create(new CustomerReturnRequest(sale.InvoiceId, null, [new ReturnLineRequest(line.InvoiceLineId, 1, true)], null, 0, RefundMethod.Cash, null), options: Json),
        };
        request.Headers.Add(ApiProtocol.IdempotencyHeader, NewKey());
        (await returns.SendAsync(request)).StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task Supplier_money_only_touches_the_drawer_when_the_admin_says_so()
    {
        using var web = await WebAsync();
        var (supplier, drawer) = await SupplierAndDrawerAsync(web);
        ReceiveGoodsRequest Receipt(long paid, PaymentMethod? method, MoneySource? from, Guid? shift) =>
            new(supplier, [new ReceiveLine(_product, _unit, 10, 32_000)], 10_000, "GH-77", paid, method, from, shift);

        // Tiền mặt phải nói rõ lấy từ đâu; chuyển khoản không thể lấy từ két
        (await PayAsync(web, "purchases", Receipt(50_000, PaymentMethod.Cash, null, null))).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await PayAsync(web, "purchases", Receipt(50_000, PaymentMethod.Cash, MoneySource.Drawer, null))).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await PayAsync(web, "purchases", Receipt(50_000, PaymentMethod.BankTransfer, MoneySource.Drawer, drawer))).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await PostAsync(web, "purchases", Receipt(0, null, null, null))).StatusCode.ShouldBe(HttpStatusCode.BadRequest); // thiếu khóa chống ghi trùng

        // Gửi trùng cùng khóa chỉ có một phiếu nhập
        var key = NewKey();
        var receipt = await ReadAsync<ReceiveGoodsResult>(await PayAsync(web, "purchases", Receipt(50_000, PaymentMethod.Cash, MoneySource.Drawer, drawer), key));
        (await ReadAsync<ReceiveGoodsResult>(await PayAsync(web, "purchases", Receipt(50_000, PaymentMethod.Cash, MoneySource.Drawer, drawer), key))).ReceiptId.ShouldBe(receipt.ReceiptId);
        receipt.Payable.ShouldBe(280_000);
        await ReadAsync<ReceiveGoodsResult>(await PayAsync(web, "purchases", Receipt(30_000, PaymentMethod.Cash, MoneySource.Other, null)));
        (await GetAsync<List<PurchaseListItem>>(web, $"purchases?{Period}")).Count.ShouldBe(3); // một phiếu có sẵn và hai phiếu vừa lập
        (await GetAsync<PurchaseDetailDto>(web, $"purchases/{receipt.ReceiptId}")).SupplierReference.ShouldBe("GH-77");
        (await FileAsync(await web.GetAsync($"/api/v1/purchases/{receipt.ReceiptId}/pdf"), "application/pdf")).Length.ShouldBeGreaterThan(1000);
        (await GetAsync<JsonElement>(web, $"product-units/{_unit}/last-cost")).GetProperty("cost").GetInt64().ShouldBe(32_000);

        // Trả nợ: 100.000 từ két, 70.000 từ nguồn khác, 200.000 chuyển khoản
        var paid = await ReadAsync<CollectDebtResult>(await PayAsync(web, $"supplier-debts/{supplier}/payments", new PaySupplierRequest(100_000, PaymentMethod.Cash, null, MoneySource.Drawer, drawer)));
        (await PayAsync(web, $"supplier-debts/{supplier}/payments", new PaySupplierRequest(70_000, PaymentMethod.Cash, null, MoneySource.Other))).EnsureSuccessStatusCode();
        (await PayAsync(web, $"supplier-debts/{supplier}/payments", new PaySupplierRequest(200_000, PaymentMethod.BankTransfer))).EnsureSuccessStatusCode();
        (await FileAsync(await web.GetAsync($"/api/v1/supplier-payments/{paid.PaymentId}/pdf"), "application/pdf")).Length.ShouldBeGreaterThan(1000);

        // Trả hàng: 64.000 trừ nợ, 32.000 nhận tiền mặt bỏ vào két
        SupplierReturnRequest Return(decimal quantity, RefundMethod method, MoneySource? into = null, Guid? shift = null) =>
            new(supplier, [new SupplierReturnLine(_product, _unit, quantity, 32_000)], method, "Hàng lỗi", into, shift);
        (await PayAsync(web, "supplier-returns", Return(1, RefundMethod.Cash))).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await PayAsync(web, "supplier-returns", Return(2, RefundMethod.DebtCredit))).EnsureSuccessStatusCode();
        (await PayAsync(web, "supplier-returns", Return(1, RefundMethod.Cash, MoneySource.Drawer, drawer))).EnsureSuccessStatusCode();
        (await GetAsync<List<ReturnListItem>>(web, $"supplier-returns?{Period}")).Count.ShouldBe(2);
        (await GetAsync<List<ReturnListItem>>(web, $"returns?{Period}")).ShouldBeEmpty();

        var debt = 3_000_000 + 280_000 + 300_000 - 100_000 - 70_000 - 200_000 - 64_000;
        (await GetAsync<List<DebtorDto>>(web, "supplier-debts")).ShouldHaveSingleItem().Outstanding.ShouldBe(debt);
        (await GetAsync<DebtStatementDto>(web, $"supplier-debts/{supplier}/statement?{Period}")).ClosingBalance.ShouldBe(debt);
        (await GetAsync<DebtStatementDto>(web, $"supplier-debts/{supplier}/statement?{Period}")).Lines.ShouldContain(l => l.Description == "Trả hàng, trừ vào nợ" && l.Decrease == 64_000);
        (await FileAsync(await web.GetAsync($"/api/v1/supplier-debts/{supplier}/statement/pdf?{Period}"), "application/pdf")).Length.ShouldBeGreaterThan(1000);

        // Kết toán chỉ tính tiền đi qua két
        var opening = (await _cashier.EnsureShiftAsync()).Float;
        var closed = await _cashier.CloseShiftAsync([new CashCountLine(1_000, 0)], NewKey());
        closed.ExpectedCash.ShouldBe(opening - 50_000 - 100_000 + 32_000);
        (await PayAsync(web, $"supplier-debts/{supplier}/payments", new PaySupplierRequest(1_000, PaymentMethod.Cash, null, MoneySource.Drawer, drawer))).StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await GetAsync<List<DebtorDto>>(web, "supplier-debts")).ShouldHaveSingleItem().Outstanding.ShouldBe(debt);
    }

    [Fact]
    public async Task Customer_debt_statement_and_write_off_on_the_web()
    {
        using var web = await WebAsync();
        var customer = await _cashier.QuickAddCustomerAsync("Anh Tư", "0909123456");
        (await PutAsync(web, $"customers/{customer.Id}", new CustomerRequest(customer.Code, customer.Name, customer.Phone, null, Domain.Pricing.PriceTier.Retail, 1_000_000, 30, null))).EnsureSuccessStatusCode();
        await _cashier.ChangeCartCustomerAsync(customer.Id);
        var cart = await _cashier.AddCartItemAsync(_product, _unit, 2);
        await _cashier.CheckoutAsync(new CheckoutRequest(cart.Total, []), NewKey());

        var key = NewKey();
        var writeOff = new WriteOffRequest(5_000, "Bỏ tiền lẻ");
        (await PayAsync(web, $"customer-debts/{customer.Id}/write-offs", writeOff, key)).EnsureSuccessStatusCode();
        (await PayAsync(web, $"customer-debts/{customer.Id}/write-offs", writeOff, key)).EnsureSuccessStatusCode();
        (await GetAsync<List<OpenDebtItemDto>>(web, $"customer-debts/{customer.Id}/items")).ShouldHaveSingleItem().Outstanding.ShouldBe(85_000);
        var statement = await GetAsync<DebtStatementDto>(web, $"customer-debts/{customer.Id}/statement?{Period}");
        statement.Lines.Count.ShouldBe(2);
        statement.ClosingBalance.ShouldBe(85_000);

        // Thu ngân xem được nợ khách để thu, nhưng không xóa nợ
        using var cashier = await WebAsync("lan", "thungan1");
        (await PayAsync(cashier, $"customer-debts/{customer.Id}/write-offs", writeOff)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Stock_count_on_the_web_adjusts_stock_once()
    {
        using var web = await WebAsync();
        var count = await ReadAsync<StockCountDto>(await PostAsync(web, "stock-counts", new StartStockCountRequest(Search: "led")));
        var line = count.Lines.ShouldHaveSingleItem();
        line.Snapshot.ShouldBe(100);
        (await PostAsync(web, $"stock-counts/{count.Id}/approve", new ApproveStockCountRequest())).StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity); // chưa đếm

        await SellAsync(3); // bán trong lúc đang đếm vẫn tính đúng
        (await PutAsync(web, $"stock-counts/{count.Id}/counts", new StockCountEntriesRequest([new CountEntry(line.Id, 98, "Vỡ 2 cái")]))).EnsureSuccessStatusCode();
        (await FileAsync(await web.GetAsync($"/api/v1/stock-counts/{count.Id}/pdf?blank=true"), "application/pdf")).Length.ShouldBeGreaterThan(1000);
        var approved = await ReadAsync<StockCountDto>(await PostAsync(web, $"stock-counts/{count.Id}/approve", new ApproveStockCountRequest("Kiểm cuối năm")));
        approved.Status.ShouldBe(StockCountStatus.Approved);
        approved.Shortage.ShouldBe(-60_000);
        (await PostAsync(web, $"stock-counts/{count.Id}/approve", new ApproveStockCountRequest())).StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await _cashier.SearchProductsAsync("LED9")).Single().OnHand.ShouldBe(95);

        var second = await ReadAsync<StockCountDto>(await PostAsync(web, "stock-counts", new StartStockCountRequest()));
        (await PostAsync(web, $"stock-counts/{second.Id}/cancel", new { })).EnsureSuccessStatusCode();
        (await GetAsync<List<StockCountListItem>>(web, "stock-counts")).Select(c => c.Status).ShouldBe([StockCountStatus.Cancelled, StockCountStatus.Approved]);
    }

    [Fact]
    public async Task Excel_import_previews_first_and_never_adds_twice()
    {
        const string excel = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
        using var web = await WebAsync();
        var template = await FileAsync(await web.GetAsync("/api/v1/imports/Products/template"), excel);
        var preview = await ReadAsync<JsonElement>(await UploadAsync(web, "imports/Products/preview", template));
        preview.GetProperty("valid").GetInt32().ShouldBe(3);
        (await _cashier.SearchProductsAsync("ONG21")).ShouldBeEmpty();

        (await ReadAsync<JsonElement>(await UploadAsync(web, "imports/Products", template))).GetProperty("imported").GetInt32().ShouldBe(3);
        (await ReadAsync<JsonElement>(await UploadAsync(web, "imports/Products", template))).GetProperty("imported").GetInt32().ShouldBe(0);
        (await _cashier.SearchProductsAsync("ONG21")).ShouldHaveSingleItem();

        (await UploadAsync(web, "imports/Products/preview", "không phải excel"u8.ToArray())).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await UploadAsync(web, "imports/Products/preview", [])).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var wrong = await UploadAsync(web, "imports/Products/preview", await FileAsync(await web.GetAsync("/api/v1/imports/Suppliers/template"), excel));
        wrong.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await wrong.Content.ReadAsStringAsync()).ShouldContain("ĐVT");

        foreach (var kind in new[] { "PriceList", "Stock", "Receivables", "Payables", "Invoices", "SalesReport" })
            (await FileAsync(await web.GetAsync($"/api/v1/exports/{kind}?{Period}"), excel)).Length.ShouldBeGreaterThan(1000);
    }

    [Fact]
    public async Task Users_audit_log_and_settings_on_the_web()
    {
        using var web = await WebAsync();
        var created = await ReadAsync<Saved>(await PostAsync(web, "users", new UserRequest("hai", "Anh Hai", Role.Manager, true, "quanly123", [Permission.ManageUsers, Permission.ReceiveGoods])));
        (await GetAsync<List<UserDto>>(web, "users")).Single(u => u.Id == created.Id).Permissions.ShouldBe([Permission.ReceiveGoods, Permission.ManageUsers], ignoreOrder: true);

        // Người quản lý tài khoản không phải admin thì không cấp được quyền mình không có
        using var manager = await WebAsync("hai", "quanly123");
        UserRequest Self(params Permission[] permissions) => new("hai", "Anh Hai", Role.Manager, true, null, permissions);
        (await PutAsync(manager, $"users/{created.Id}", Self(Permission.ManageUsers, Permission.ReceiveGoods, Permission.ManageSettings))).StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await PutAsync(manager, $"users/{created.Id}", Self(Permission.ManageUsers))).EnsureSuccessStatusCode();
        (await manager.GetAsync("/api/v1/purchases?" + Period)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        // Cũng không đặt lại mật khẩu của người nhiều quyền hơn để mượn tài khoản
        var lan = (await GetAsync<List<UserDto>>(manager, "users")).Single(u => u.Username == "lan");
        (await PutAsync(manager, $"users/{lan.Id}", new UserRequest("lan", lan.DisplayName, lan.Roles, true, "matkhaumoi", lan.Permissions))).StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await PutAsync(manager, $"users/{lan.Id}", new UserRequest("lan", lan.DisplayName, lan.Roles, true, null, lan.Permissions))).EnsureSuccessStatusCode();

        // Khóa tài khoản thì phiên đang mở mất hiệu lực ngay
        (await PutAsync(web, $"users/{created.Id}", new UserRequest("hai", "Anh Hai", Role.Manager, false, null, [Permission.ManageUsers]))).EnsureSuccessStatusCode();
        (await manager.GetAsync("/api/v1/users")).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);

        var audit = await GetAsync<List<AuditEntryDto>>(web, $"audit-log?{Period}&action=SaveUser&search=hai");
        audit.Count.ShouldBe(4); // ba lần sửa anh Hai, một lần anh Hai sửa chị Lan
        audit.ShouldAllBe(a => !a.Details!.Contains("quanly123"));

        (await GetAsync<List<AuditEntryDto>>(web, $"audit-log?{Period}&action=SignIn")).ShouldContain(a => a.UserName == "Anh Hai");

        var settings = await GetAsync<StoreSettingsDto>(web, "settings");
        settings.Store.Name = "Vật tư Dì Hoa";
        settings.Store.PriceUnitBelow = 500;
        settings.Store.RoundingUnit = 500;
        settings.Backup.Folder = TestDatabase.BackupFolder;
        (await PutAsync(web, "settings", settings)).EnsureSuccessStatusCode();
        var store = await _cashier.GetStoreAsync();
        store.Name.ShouldBe("Vật tư Dì Hoa");
        store.RoundingUnit.ShouldBe(500);
        settings.Store.RoundingUnit = 1_000; // các bài thử khác tính theo mức mặc định
        (await PutAsync(web, "settings", settings)).EnsureSuccessStatusCode();
        settings.Store.RoundingUnit = 0;
        (await PutAsync(web, "settings", settings)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        var backup = await ReadAsync<BackupInfo>(await PostAsync(web, "backups", new { }));
        (await GetAsync<List<BackupInfo>>(web, "backups")).ShouldContain(b => b.Path == backup.Path);
    }

    [Fact]
    public async Task Cashier_cannot_use_the_back_office()
    {
        using var web = await WebAsync("lan", "thungan1");
        string[] reads = [$"purchases?{Period}", $"supplier-returns?{Period}", "supplier-debts", "stock-counts", "imports/Products/template", "exports/Stock",
            "users", $"audit-log?{Period}", "backups", "settings", $"product-units/{_unit}/last-cost"];
        foreach (var path in reads) (await web.GetAsync("/api/v1/" + path)).StatusCode.ShouldBe(HttpStatusCode.Forbidden, path);
        string[] writes = ["sample-data", "backups", $"stock-counts/{Guid.NewGuid()}/approve"];
        foreach (var path in writes) (await PostAsync(web, path, new { })).StatusCode.ShouldBe(HttpStatusCode.Forbidden, path);
        (await PostAsync(web, "users", new UserRequest("x", "X", Role.Owner, true, "123456"))).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }
}
