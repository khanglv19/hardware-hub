using HardwareHub.Contracts;
using HardwareHub.Domain.Common;

namespace HardwareHub.IntegrationTests;

public sealed class RetryKeyTests
{
    [Fact]
    public async Task Keeps_the_key_only_while_the_outcome_is_unknown()
    {
        var retry = new RetryKey();
        var keys = new List<string>();
        Task<int> Send(Exception? failure) => retry.SendAsync(key =>
        {
            keys.Add(key);
            return failure is null ? Task.FromResult(1) : Task.FromException<int>(failure);
        });

        // Mất kết nối hai lần rồi thành công: cùng một khóa
        await Should.ThrowAsync<ServerUnavailableException>(() => Send(new ServerUnavailableException("mất kết nối")));
        await Should.ThrowAsync<ServerUnavailableException>(() => Send(new ServerUnavailableException("mất kết nối")));
        await Send(null);
        // Đơn sau là khóa mới; máy chủ từ chối thì lần sửa tiếp theo cũng là khóa mới
        await Should.ThrowAsync<DomainException>(() => Send(new DomainException("vượt tồn kho")));
        await Send(null);

        keys.Take(3).Distinct().ShouldHaveSingleItem();
        keys.Skip(2).Distinct().Count().ShouldBe(3);
    }
}
