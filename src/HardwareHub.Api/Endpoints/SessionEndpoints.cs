using HardwareHub.Api.Security;
using HardwareHub.Application.Abstractions;
using HardwareHub.Application.Abstractions.Messaging;
using HardwareHub.Application.Identity;
using HardwareHub.Contracts;

namespace HardwareHub.Api.Endpoints;

/// <summary>Đăng nhập, đăng xuất, đổi mật khẩu của chính mình, tạo tài khoản quản trị lần đầu.</summary>
internal static class SessionEndpoints
{
    public static void MapSession(this IEndpointRouteBuilder api)
    {
        api.MapGet("/setup", async (IDispatcher app, CancellationToken ct) => new { required = await app.QueryAsync(new IsFirstRunQuery(), ct) }).AllowAnonymous();
        api.MapPost("/setup", (CreateOwnerRequest r, IDispatcher app, CancellationToken ct) =>
            app.SendAsync(new CreateOwnerAccountCommand(r.Username, r.DisplayName, r.Password), ct)).AllowAnonymous().AtShopOnly();

        var session = api.MapGroup("/session");
        session.MapPost("/", (SignInRequest r, IDispatcher app, CancellationToken ct) =>
            app.SendAsync(new SignInCommand(r.Username, r.Password), ct)).AllowAnonymous().AtShopOnly();
        // Web: token nằm trong cookie, không trả ra cho JavaScript
        session.MapPost("/web", async (SignInRequest r, HttpContext context, IDispatcher app, CancellationToken ct) =>
        {
            if (!context.Request.Headers.ContainsKey(ApiProtocol.WebHeader)) throw new ForbiddenException("Hãy đăng nhập từ trang web HardwareHub.");
            var result = await app.SendAsync(new SignInCommand(r.Username, r.Password), ct);
            SessionCookie.Write(context, result.Token, result.ExpiresAt);
            return result.User;
        }).AllowAnonymous();
        session.MapGet("/", (HttpContext context) => context.Features.Get<ActiveSession>()!.User);
        session.MapDelete("/", async (HttpContext context, IDispatcher app, CancellationToken ct) =>
        {
            await app.SendAsync(new SignOutCommand(), ct);
            SessionCookie.Clear(context);
            return Results.NoContent();
        });
        session.MapPut("/password", async (ChangePasswordRequest r, IDispatcher app, CancellationToken ct) =>
        {
            await app.SendAsync(new ChangeOwnPasswordCommand(r.CurrentPassword, r.NewPassword), ct);
            return Results.NoContent();
        });
    }
}
