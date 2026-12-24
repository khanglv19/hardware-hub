using System.Security.Claims;
using System.Text.Encodings.Web;
using HardwareHub.Api.Hosting;
using HardwareHub.Application.Abstractions;
using HardwareHub.Application.Abstractions.Messaging;
using HardwareHub.Application.Abstractions.Services;
using HardwareHub.Application.Identity;
using HardwareHub.Contracts;
using HardwareHub.Domain.Identity;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace HardwareHub.Api.Security;

/// <summary>Đọc token ở đầu mục <c>Authorization: Bearer</c>, tìm phiên và người dùng trong CSDL ở mỗi yêu cầu.</summary>
internal sealed class SessionAuthentication(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder, IDispatcher dispatcher)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public new const string Scheme = "Session";
    private const string Prefix = "Bearer ";

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var header = Request.Headers.Authorization.ToString();
        if (!header.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase)) return AuthenticateResult.NoResult();
        var session = await dispatcher.QueryAsync(new GetSessionQuery(header[Prefix.Length..].Trim()), Context.RequestAborted);
        if (session is null) return AuthenticateResult.Fail("Phiên không còn hiệu lực.");

        Context.Features.Set(session);
        var identity = new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, session.User.Id.ToString())], Scheme);
        return AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), Scheme));
    }

    protected override Task HandleChallengeAsync(AuthenticationProperties properties) =>
        Problems.Create(StatusCodes.Status401Unauthorized, ApiErrorCodes.Unauthenticated, "Phiên đăng nhập đã hết. Hãy đăng nhập lại.").ExecuteAsync(Context);
}

/// <summary>Người dùng của yêu cầu HTTP hiện tại, lấy từ phiên đã xác thực.</summary>
internal sealed class RequestUser(IHttpContextAccessor http) : ICurrentUser
{
    private ActiveSession? Session => http.HttpContext?.Features.Get<ActiveSession>();

    public Guid UserId => Session?.User.Id ?? Guid.Empty;
    public string DisplayName => Session?.User.DisplayName ?? "(chưa đăng nhập)";
    public Role Roles => Session?.User.Roles ?? Role.None;
    public bool IsAuthenticated => Session is not null;
    public Guid? SessionId => Session?.SessionId;
    /// <summary>Theo quyền admin đã tick cho từng người, không chỉ theo vai trò mẫu.</summary>
    public bool Can(Permission permission) => Session?.User.Permissions.Contains(permission) ?? false;
}

internal static class PermissionFilter
{
    /// <summary>
    /// Chặn người không có quyền ngay ở endpoint. Command đã tự khai báo quyền; phần đọc dữ liệu thì khai báo ở đây.
    /// Có một trong các quyền là được.
    /// </summary>
    public static TBuilder Require<TBuilder>(this TBuilder builder, params Permission[] anyOf) where TBuilder : IEndpointConventionBuilder =>
        builder.AddEndpointFilter(async (context, next) =>
        {
            var user = context.HttpContext.RequestServices.GetRequiredService<ICurrentUser>();
            if (!anyOf.Any(user.Can)) throw new ForbiddenException("Bạn không có quyền dùng tính năng này.");
            return await next(context);
        });
}
