using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using HardwareHub.Application.Abstractions.Messaging;
using HardwareHub.Application.Abstractions.Services;
using HardwareHub.Domain.Common;

namespace HardwareHub.Application.Behaviors;

/// <summary>
/// Command ghi tiền hoặc chứng từ có thể bị gửi lại khi mất mạng hay bấm hai lần. App gửi kèm một khóa cho mỗi lần thanh toán;
/// cùng khóa thì trả lại kết quả cũ, không ghi thêm chứng từ.
/// </summary>
public interface IIdempotentCommand
{
    string? IdempotencyKey { get; }
}

public sealed record IdempotentResult(string RequestHash, string ResultJson);

public interface IIdempotencyStore
{
    /// <summary>Khóa tới hết transaction: yêu cầu trùng đến cùng lúc phải đợi yêu cầu trước xong.</summary>
    Task LockAsync(Guid userId, string key, CancellationToken ct);
    Task<IdempotentResult?> FindAsync(Guid userId, string key, CancellationToken ct);
    void Save(Guid userId, string key, string command, IdempotentResult result);
}

/// <summary>Chạy trong transaction, bọc ngoài nhật ký: gửi trùng thì không có thêm chứng từ lẫn dòng nhật ký.</summary>
internal sealed class IdempotencyBehavior(IIdempotencyStore store, ICurrentUser user) : ICommandBehavior
{
    public async Task<TResult> HandleAsync<TResult>(ICommand<TResult> command, Func<Task<TResult>> next, CancellationToken ct)
    {
        if (command is not IIdempotentCommand { IdempotencyKey: { Length: > 0 } key }) return await next();
        if (key.Length > 64) throw new DomainException("Khóa chống ghi trùng quá dài.");

        var hash = Hash(command);
        await store.LockAsync(user.UserId, key, ct);
        if (await store.FindAsync(user.UserId, key, ct) is { } done)
        {
            if (done.RequestHash != hash) throw new DomainException("Thao tác này đã được lưu với nội dung khác. Hãy tải lại màn hình rồi kiểm tra.");
            return JsonSerializer.Deserialize<TResult>(done.ResultJson)!;
        }

        var result = await next();
        store.Save(user.UserId, key, command.GetType().Name, new IdempotentResult(hash, JsonSerializer.Serialize(result)));
        return result;
    }

    /// <summary>Băm nội dung yêu cầu, bỏ khóa và tài khoản duyệt (gửi lại có thể có hoặc không kèm người duyệt).</summary>
    private static string Hash(object command)
    {
        var node = (JsonObject)JsonSerializer.SerializeToNode(command, command.GetType())!;
        node.Remove(nameof(IIdempotentCommand.IdempotencyKey));
        node.Remove("Approval");
        var text = command.GetType().Name + node.ToJsonString();
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
    }
}
