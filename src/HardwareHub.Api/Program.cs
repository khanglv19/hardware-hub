using HardwareHub.Api.Endpoints;
using HardwareHub.Api.Hosting;
using HardwareHub.Api.Security;
using HardwareHub.Application;
using HardwareHub.Application.Abstractions.Services;
using HardwareHub.Application.Documents;
using HardwareHub.Contracts;
using HardwareHub.Infrastructure;
using HardwareHub.Printing;
using Microsoft.AspNetCore.Authentication;

// Windows Service khởi động ở thư mục System32: lấy file cấu hình cạnh file chạy.
var builder = WebApplication.CreateBuilder(new WebApplicationOptions { Args = args, ContentRootPath = AppContext.BaseDirectory });
builder.Host.UseWindowsService(o => o.ServiceName = "HardwareHubApi");
builder.AddLogging();

builder.Services.AddApplication();
// Thư mục sao lưu mặc định do install-api.ps1 đặt; quản trị đổi trên web thì theo web
builder.Services.AddSingleton(builder.Configuration.GetSection(BackupOptions.Section).Get<BackupOptions>() ?? new BackupOptions());
builder.Services.AddInfrastructure(builder.Configuration.GetConnectionString("HardwareHub")
                                   ?? throw new InvalidOperationException("Thiếu chuỗi kết nối 'HardwareHub' trong appsettings.json."));
builder.Services.AddSingleton<IDocumentRenderer, DocumentRenderer>();
builder.Services.AddScoped<ICurrentUser, RequestUser>();
builder.Services.AddHttpContextAccessor();

builder.Services.AddSingleton<DatabaseReadiness>();
builder.Services.AddHostedService<DatabaseStartup>();
builder.Services.AddHostedService<AutoBackup>();
builder.AddReportCopy();

builder.Services.ConfigureHttpJsonOptions(o => ApiProtocol.Configure(o.SerializerOptions));
builder.Services.AddResponseCompression();
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<ApiExceptionHandler>();
builder.Services.AddAuthentication(SessionAuthentication.Scheme)
    .AddScheme<AuthenticationSchemeOptions, SessionAuthentication>(SessionAuthentication.Scheme, null);
// Mặc định mọi endpoint đều phải đăng nhập; endpoint công khai phải ghi rõ AllowAnonymous.
builder.Services.AddAuthorizationBuilder().SetFallbackPolicy(
    new Microsoft.AspNetCore.Authorization.AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());

var app = builder.Build();
app.UseExceptionHandler();
// Mạng cửa hàng tải lên chậm nên nén dữ liệu gửi ra ngoài; trong máy thì nén chỉ tốn công
app.UseWhen(RemoteAccess.IsRemote, remote => remote.UseResponseCompression());
app.UseWebPages();
app.UseMiddleware<ReadinessMiddleware>();
app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/health", () => Results.Ok(new { status = "ok" })).AllowAnonymous();
var api = app.MapGroup(ApiProtocol.BasePath);
api.MapSession();
api.MapStore();
api.MapCart();
api.MapProducts();
api.MapCustomers();
api.MapInvoices();
api.MapReturns();
api.MapDebts();
api.MapShifts();
api.MapReviews();
api.MapReports();
api.MapPromotions();
api.MapSuppliers();
api.MapPurchases();
api.MapStockCounts();
api.MapData();
api.MapSystem();

app.Run();
