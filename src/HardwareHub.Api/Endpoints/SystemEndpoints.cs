using HardwareHub.Api.Hosting;
using HardwareHub.Api.Security;
using HardwareHub.Application.Abstractions.Messaging;
using HardwareHub.Application.Abstractions.Services;
using HardwareHub.Application.Behaviors;
using HardwareHub.Application.Identity;
using HardwareHub.Application.Settings;
using HardwareHub.Contracts;
using HardwareHub.Domain.Identity;

namespace HardwareHub.Api.Endpoints;

/// <summary>Người dùng và phân quyền, nhật ký thao tác, sao lưu, cài đặt cửa hàng.</summary>
internal static class SystemEndpoints
{
    public static void MapSystem(this IEndpointRouteBuilder api)
    {
        var users = api.MapGroup("/users").Require(Permission.ManageUsers);
        users.MapGet("/", (IDispatcher app, CancellationToken ct) => app.QueryAsync(new ListUsersQuery(), ct));
        users.MapPost("/", (UserRequest r, IDispatcher app, CancellationToken ct) => SaveAsync(null, r, app, ct));
        users.MapPut("/{id:guid}", (Guid id, UserRequest r, IDispatcher app, CancellationToken ct) => SaveAsync(id, r, app, ct));

        api.MapGet("/audit-log", (DateOnly from, DateOnly to, string? search, string? action, IDispatcher app, CancellationToken ct) =>
            app.QueryAsync(new SearchAuditQuery(from, to, search, action), ct)).Require(Permission.ViewAuditLog);

        var backups = api.MapGroup("/backups").Require(Permission.ManageBackup);
        backups.MapGet("/", async (IBackupService backup, CancellationToken ct) => (await backup.ListAsync(ct)).Take(30));
        backups.MapPost("/", (IBackupService backup, CancellationToken ct) => backup.BackupAsync(ct));

        var copy = api.MapGroup("/report-copy").Require(Permission.ManageBackup);
        copy.MapGet("/", (ReportCopyMonitor monitor) => monitor.Status);
        copy.MapPost("/", (ReportCopyMonitor monitor) => { monitor.SendSoon(); return Results.Accepted(); });

        var settings = api.MapGroup("/settings").Require(Permission.ManageSettings);
        settings.MapGet("/", (IDispatcher app, CancellationToken ct) => app.QueryAsync(new GetStoreSettingsQuery(), ct));
        settings.MapPut("/", async (StoreSettingsDto r, IDispatcher app, CancellationToken ct) =>
        {
            await app.SendAsync(new SaveStoreSettingsCommand(r.Store, r.Backup), ct);
            return await app.QueryAsync(new GetStoreSettingsQuery(), ct);
        });
    }

    private static async Task<object> SaveAsync(Guid? id, UserRequest r, IDispatcher app, CancellationToken ct) =>
        new { id = await app.SendAsync(new SaveUserCommand(id, r.Username, r.DisplayName, r.Roles, r.IsActive, r.Password, r.Permissions), ct) };
}
