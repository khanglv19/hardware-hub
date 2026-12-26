using HardwareHub.Application.Abstractions;
using HardwareHub.Contracts;

namespace HardwareHub.Api.Security;

/// <summary>Yêu cầu từ ngoài cửa hàng chỉ có một đường vào: cổng Cloudflare, nơi luôn gắn <see cref="ApiProtocol.RemoteHeader"/>.</summary>
internal static class RemoteAccess
{
    public static bool IsRemote(HttpContext context) => context.Request.Headers.ContainsKey(ApiProtocol.RemoteHeader);

    /// <summary>Việc của quầy và việc tạo tài khoản chủ lần đầu: không làm từ xa, dù có đủ quyền.</summary>
    public static TBuilder AtShopOnly<TBuilder>(this TBuilder builder) where TBuilder : IEndpointConventionBuilder =>
        builder.AddEndpointFilter(async (context, next) =>
        {
            if (IsRemote(context.HttpContext)) throw new ForbiddenException("Việc này chỉ làm được trên máy ở cửa hàng.");
            return await next(context);
        });
}
