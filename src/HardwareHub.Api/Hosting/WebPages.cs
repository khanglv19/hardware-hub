using HardwareHub.Contracts;

namespace HardwareHub.Api.Hosting;

/// <summary>
/// Phục vụ web quản trị đã xuất thành trang tĩnh (thư mục <c>wwwroot</c> cạnh file chạy, chép từ <c>web/out</c> khi build).
/// Trang không chứa dữ liệu nên ai mở cũng được; dữ liệu nằm sau API và phải đăng nhập.
/// </summary>
internal static class WebPages
{
    /// <summary>Trang xuất tĩnh của Next.js có script nằm trong HTML nên cần 'unsafe-inline' cho script.</summary>
    private const string ContentSecurityPolicy =
        "default-src 'self'; script-src 'self' 'unsafe-inline'; style-src 'self' 'unsafe-inline'; img-src 'self' data: blob:; " +
        "object-src 'none'; base-uri 'self'; form-action 'self'; frame-ancestors 'none'";

    public static void UseWebPages(this WebApplication app)
    {
        app.Use((context, next) =>
        {
            var headers = context.Response.Headers;
            headers.XContentTypeOptions = "nosniff";
            headers["Referrer-Policy"] = "same-origin";
            headers.ContentSecurityPolicy = ContentSecurityPolicy;
            // Số liệu kinh doanh không được nằm lại trong bộ nhớ đệm của trình duyệt
            if (context.Request.Path.StartsWithSegments(ApiProtocol.BasePath)) headers.CacheControl = "no-store";
            return next(context);
        });

        app.UseDefaultFiles();
        app.UseStaticFiles(new StaticFileOptions
        {
            // Tên tệp trong _next/static đổi theo nội dung nên giữ được mãi; trang HTML thì luôn hỏi lại
            OnPrepareResponse = file => file.Context.Response.Headers.CacheControl =
                file.Context.Request.Path.StartsWithSegments("/_next/static") ? "public, max-age=31536000, immutable" : "no-cache",
        });

        var notFound = app.Environment.WebRootFileProvider.GetFileInfo("404.html");
        app.Use(async (context, next) =>
        {
            var isPage = HttpMethods.IsGet(context.Request.Method) && !context.Request.Path.StartsWithSegments("/api") && context.Request.Path != "/health";
            if (!isPage) { await next(context); return; }
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            context.Response.ContentType = "text/html; charset=utf-8";
            if (notFound.Exists) await context.Response.SendFileAsync(notFound);
            else await context.Response.WriteAsync("Chưa có web quản trị. Hãy build thư mục web rồi build lại máy chủ.");
        });
    }
}
