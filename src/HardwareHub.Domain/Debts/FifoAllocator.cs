using HardwareHub.Domain.Common;

namespace HardwareHub.Domain.Debts;

/// <summary>Chia một khoản tiền vào các khoản nợ theo đúng thứ tự được đưa vào, khoản trước trả hết mới sang khoản sau.</summary>
public static class FifoAllocator
{
    public static IReadOnlyList<(DebtItem Item, Money Amount)> Allocate(Money amount, IEnumerable<DebtItem> itemsInOrder)
    {
        var remaining = amount;
        var result = new List<(DebtItem, Money)>();

        foreach (var item in itemsInOrder)
        {
            if (!remaining.IsPositive) break;
            if (item.IsSettled) continue;

            var take = Money.Min(remaining, item.Outstanding);
            result.Add((item, take));
            remaining -= take;
        }
        return result;
    }
}
