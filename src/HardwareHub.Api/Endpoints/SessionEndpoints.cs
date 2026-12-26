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
            app.SendAsync(new CreateOwnerAccountCommand(r.Username, r.DisplayName, r.Password), ct)).AllowAnonymous();

        var session = api.MapGroup("/session");
        session.MapPost("/", (SignInRequest r, IDispatcher app, CancellationToken ct) =>
            app.SendAsync(new SignInCommand(r.Username, r.Password), ct)).AllowAnonymous();
        session.MapGet("/", (HttpContext context) => context.Features.Get<ActiveSession>()!.User);
        session.MapDelete("/", async (IDispatcher app, CancellationToken ct) =>
        {
            await app.SendAsync(new SignOutCommand(), ct);
            return Results.NoContent();
        });
        session.MapPut("/password", async (ChangePasswordRequest r, IDispatcher app, CancellationToken ct) =>
        {
            await app.SendAsync(new ChangeOwnPasswordCommand(r.CurrentPassword, r.NewPassword), ct);
            return Results.NoContent();
        });
    }
}
