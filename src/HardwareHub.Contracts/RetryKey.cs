namespace HardwareHub.Contracts;

/// <summary>
/// Giữ khóa chống ghi trùng cho một thao tác ghi tiền: chưa biết máy chủ đã ghi hay chưa thì lần bấm lại dùng đúng khóa cũ,
/// còn khi máy chủ đã trả lời (thành công hoặc từ chối) thì lần sau là khóa mới.
/// </summary>
public sealed class RetryKey
{
    private string? _key;

    public async Task<T> SendAsync<T>(Func<string, Task<T>> send)
    {
        var key = _key ??= Guid.NewGuid().ToString("N");
        try
        {
            var result = await send(key);
            _key = null;
            return result;
        }
        catch (Exception ex) when (ex is not ServerUnavailableException)
        {
            _key = null;
            throw;
        }
    }

    public Task SendAsync(Func<string, Task> send) => SendAsync(async key => { await send(key); return true; });
}
