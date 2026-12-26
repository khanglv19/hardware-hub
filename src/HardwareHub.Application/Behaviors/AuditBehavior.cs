using System.Text.Json;
using System.Text.Json.Nodes;
using HardwareHub.Application.Abstractions.Messaging;
using HardwareHub.Application.Abstractions.Services;
using HardwareHub.Application.Identity;

namespace HardwareHub.Application.Behaviors;

/// <summary>Sổ nhật ký thao tác (ai, lúc nào, làm gì) lưu trong CSDL, cùng transaction với thao tác.</summary>
public interface IAuditTrail
{
    /// <param name="actor">Người vừa đăng nhập, khi thao tác bắt đầu lúc chưa có phiên.</param>
    void Record(string action, string? details, SignedInUser? actor = null);
}

public sealed record AuditEntryDto(DateTime At, string UserName, string Action, string? Details);

public interface IAuditReadService
{
    Task<IReadOnlyList<AuditEntryDto>> SearchAsync(DateTime from, DateTime to, string? action, string? text, int take, CancellationToken ct);
}

/// <summary>Command đã có nhật ký riêng chi tiết hơn, không ghi thêm vào nhật ký thao tác chung.</summary>
public interface ISkipAudit;

/// <summary>
/// Chạy bên trong transaction, sau handler: thao tác thành công thì có đúng một dòng nhật ký, thất bại thì không có.
/// Mật khẩu (kể cả mật khẩu chủ duyệt) được che trước khi ghi.
/// </summary>
internal sealed class AuditBehavior(IAuditTrail audit) : ICommandBehavior
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = false };

    public async Task<TResult> HandleAsync<TResult>(ICommand<TResult> command, Func<Task<TResult>> next, CancellationToken ct)
    {
        var result = await next();
        if (command is ISkipAudit) return result;
        audit.Record(command.GetType().Name.Replace("Command", ""), Describe(command), (result as SignInResult)?.User);
        return result;
    }

    internal static string? Describe(object command)
    {
        try
        {
            var node = JsonSerializer.SerializeToNode(command, command.GetType(), Json);
            Redact(node);
            var text = node?.ToJsonString(Json);
            return text is { Length: > 4000 } ? text[..4000] + "…" : text;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static void Redact(JsonNode? node)
    {
        switch (node)
        {
            case JsonObject obj:
                foreach (var key in obj.Select(p => p.Key).ToList())
                {
                    if (key.Contains("Password", StringComparison.OrdinalIgnoreCase)) obj[key] = "***";
                    else Redact(obj[key]);
                }
                break;
            case JsonArray arr:
                foreach (var item in arr) Redact(item);
                break;
        }
    }
}

public sealed record SearchAuditQuery(DateOnly From, DateOnly To, string? Text = null, string? Action = null) : IQuery<IReadOnlyList<AuditEntryDto>>;

internal sealed class SearchAuditHandler(IAuditReadService reader, ICurrentUser user) : IQueryHandler<SearchAuditQuery, IReadOnlyList<AuditEntryDto>>
{
    private const int MaxRows = 1000;

    public Task<IReadOnlyList<AuditEntryDto>> HandleAsync(SearchAuditQuery q, CancellationToken ct)
    {
        if (!user.Can(Domain.Identity.Permission.ViewAuditLog)) throw new Abstractions.ForbiddenException("Chưa được admin cấp quyền xem nhật ký thao tác.");
        return reader.SearchAsync(q.From.ToDateTime(TimeOnly.MinValue), q.To.AddDays(1).ToDateTime(TimeOnly.MinValue), q.Action, q.Text, MaxRows, ct);
    }
}
