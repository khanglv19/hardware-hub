using HardwareHub.Domain.Common;

namespace HardwareHub.Domain.Inventory;

/// <summary>
/// Số dư tồn kho và giá vốn bình quân gia quyền của một mặt hàng (theo đơn vị gốc).
/// Mọi thay đổi đi qua phương thức của aggregate này và sinh một <see cref="StockMovement"/>.
/// </summary>
public sealed class StockItem : AggregateRoot
{
    private const int CostScale = 4;

    public Guid ProductId { get; private set; }
    public Quantity OnHand { get; private set; }
    public decimal AverageCost { get; private set; }

    public Money StockValue => Money.FromDecimal(OnHand.Value * AverageCost);

    private StockItem() { }

    public static StockItem For(Guid productId) => new() { ProductId = productId };

    /// <summary>
    /// Nhập kho, cập nhật giá vốn bình quân: (tồn × giá BQ + SL nhập × giá nhập) / (tồn + SL nhập).
    /// Nếu tồn đang âm hoặc bằng 0 (đã bán trước khi nhập phiếu) thì giá BQ = giá nhập.
    /// </summary>
    public StockMovement Receive(Quantity quantity, decimal unitCost, StockMovementType type, DateTime at,
        DocumentRef? source = null, string? note = null)
    {
        Guard.Positive(quantity, "Số lượng nhập");
        if (unitCost < 0) throw new DomainException("Giá vốn không được âm.");

        var newOnHand = OnHand + quantity;
        AverageCost = OnHand.Value <= 0 || newOnHand.Value <= 0
            ? Math.Round(unitCost, CostScale)
            : Math.Round((OnHand.Value * AverageCost + quantity.Value * unitCost) / newOnHand.Value, CostScale);
        OnHand = newOnHand;

        return StockMovement.Create(ProductId, at, type, quantity, unitCost, OnHand, AverageCost, source, note);
    }

    /// <summary>Xuất kho theo giá vốn bình quân hiện tại. Cho phép âm (hàng có ở bãi nhưng chưa nhập phiếu) nếu cửa hàng bật.</summary>
    public StockMovement Issue(Quantity quantity, StockMovementType type, DateTime at, bool allowNegative,
        DocumentRef? source = null, string? note = null)
    {
        Guard.Positive(quantity, "Số lượng xuất");
        var newOnHand = OnHand - quantity;
        if (newOnHand.IsNegative && !allowNegative)
            throw new DomainException($"Không đủ tồn kho: còn {OnHand}, cần xuất {quantity}.");

        OnHand = newOnHand;
        if (OnHand.IsNegative) Raise(new StockWentNegative(ProductId, OnHand, at));

        return StockMovement.Create(ProductId, at, type, -quantity, AverageCost, OnHand, AverageCost, source, note);
    }

    /// <summary>Hoàn kho theo đúng giá vốn lúc xuất (hủy hóa đơn, khách trả hàng).</summary>
    public StockMovement Restore(Quantity quantity, decimal unitCost, StockMovementType type, DateTime at,
        DocumentRef? source = null, string? note = null) =>
        Receive(quantity, unitCost, type, at, source, note);

    /// <summary>Điều chỉnh theo chênh lệch kiểm kho (thực đếm − số chụp lúc bắt đầu kiểm).</summary>
    public StockMovement? AdjustBy(Quantity delta, DateTime at, string reason, DocumentRef? source = null)
    {
        Guard.NotBlank(reason, "Lý do điều chỉnh");
        if (delta.IsZero) return null;
        OnHand += delta;
        if (OnHand.IsNegative) Raise(new StockWentNegative(ProductId, OnHand, at));
        return StockMovement.Create(ProductId, at, StockMovementType.Adjustment, delta, AverageCost, OnHand, AverageCost, source, reason);
    }

    /// <summary>Điều chỉnh theo số kiểm kho thực tế.</summary>
    public StockMovement? AdjustTo(Quantity counted, DateTime at, string reason, DocumentRef? source = null)
    {
        Guard.NotBlank(reason, "Lý do điều chỉnh");
        if (counted.IsNegative) throw new DomainException("Số đếm thực tế không được âm.");
        var delta = counted - OnHand;
        if (delta.IsZero) return null;

        OnHand = counted;
        return StockMovement.Create(ProductId, at, StockMovementType.Adjustment, delta, AverageCost, OnHand, AverageCost, source, reason);
    }
}

public sealed record StockWentNegative(Guid ProductId, Quantity OnHand, DateTime OccurredAt) : IDomainEvent;
