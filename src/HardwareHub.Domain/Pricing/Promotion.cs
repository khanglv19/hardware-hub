using HardwareHub.Domain.Common;

namespace HardwareHub.Domain.Pricing;

public enum PromotionKind
{
    /// <summary>Giảm theo phần trăm giá bán.</summary>
    Percent = 1,
    /// <summary>Giảm số tiền cố định trên mỗi đơn vị gốc (đ/kg, đ/cái): bán theo đơn vị lớn thì nhân hệ số.</summary>
    AmountPerBaseUnit = 2,
}

/// <summary>
/// Chương trình khuyến mãi cho một hoặc nhiều mặt hàng trong một khoảng ngày.
/// Trong thời gian chạy, giá bán tự giảm; trùng nhiều chương trình thì lấy giá thấp nhất.
/// </summary>
public sealed class Promotion : AggregateRoot
{
    private readonly List<PromotionItem> _items = [];

    public string Name { get; private set; } = null!;
    public DateOnly StartDate { get; private set; }
    /// <summary>Ngày cuối cùng còn khuyến mãi (tính cả ngày này).</summary>
    public DateOnly EndDate { get; private set; }
    public PromotionKind Kind { get; private set; }
    /// <summary>% (0-100) hoặc số đồng trên mỗi đơn vị gốc.</summary>
    public decimal Value { get; private set; }
    public bool IsActive { get; private set; } = true;
    public IReadOnlyList<PromotionItem> Items => _items;

    private Promotion() { }

    public static Promotion Create(string name, DateOnly start, DateOnly end, PromotionKind kind, decimal value, IEnumerable<Guid> productIds)
    {
        var p = new Promotion();
        p.Update(name, start, end, kind, value, true, productIds);
        return p;
    }

    public void Update(string name, DateOnly start, DateOnly end, PromotionKind kind, decimal value, bool isActive, IEnumerable<Guid> productIds)
    {
        if (end < start) throw new DomainException("Ngày kết thúc phải sau ngày bắt đầu.");
        if (value <= 0) throw new DomainException("Mức giảm phải lớn hơn 0.");
        if (kind == PromotionKind.Percent && value >= 100) throw new DomainException("Giảm theo % phải nhỏ hơn 100%.");
        var ids = productIds.Distinct().ToList();
        if (ids.Count == 0) throw new DomainException("Chọn ít nhất một mặt hàng cho chương trình khuyến mãi.");

        Name = Guard.NotBlank(name, "Tên chương trình");
        StartDate = start;
        EndDate = end;
        Kind = kind;
        Value = value;
        IsActive = isActive;
        _items.RemoveAll(i => !ids.Contains(i.ProductId));
        foreach (var id in ids.Where(id => _items.All(i => i.ProductId != id))) _items.Add(PromotionItem.Create(id));
    }

    public bool IsRunningOn(DateOnly day) => IsActive && StartDate <= day && day <= EndDate;

    /// <summary>Giá sau khuyến mãi của một đơn vị bán có hệ số quy đổi <paramref name="factor"/>, không âm.</summary>
    public long Apply(long price, decimal factor)
    {
        var discounted = Kind == PromotionKind.Percent
            ? price * (1 - Value / 100m)
            : price - Value * factor;
        return Math.Max(0, (long)Math.Round(discounted, MidpointRounding.AwayFromZero));
    }

    public string DiscountText => Kind == PromotionKind.Percent ? $"giảm {Value:0.##}%" : $"giảm {Value:#,0}đ/đơn vị gốc".Replace(',', '.');
}

public sealed class PromotionItem : Entity
{
    public Guid ProductId { get; private set; }

    private PromotionItem() { }

    internal static PromotionItem Create(Guid productId) => new() { ProductId = productId };
}
