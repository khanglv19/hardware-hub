using HardwareHub.Domain.Common;

namespace HardwareHub.Domain.Inventory;

public enum StockMovementType
{
    OpeningBalance = 1,   // Tồn đầu kỳ (nhập từ Excel)
    Purchase = 2,         // Nhập hàng
    Sale = 3,             // Bán hàng
    SaleReturn = 4,       // Khách trả hàng
    PurchaseReturn = 5,   // Trả hàng NCC
    SaleCancellation = 6, // Hủy hóa đơn → hoàn kho
    Adjustment = 7,       // Điều chỉnh sau kiểm kho
    DeliveryReturn = 8,   // Giao không hết, phần còn lại nhập lại kho
}

/// <summary>
/// Một dòng sổ cái kho, chỉ ghi thêm, không sửa, không xóa. Số lượng có dấu theo đơn vị gốc
/// (+ nhập, − xuất). Tồn kho tại mọi thời điểm tính lại được bằng cách cộng dồn sổ này.
/// </summary>
public sealed class StockMovement : Entity
{
    public Guid ProductId { get; private set; }
    public DateTime OccurredAt { get; private set; }
    public StockMovementType Type { get; private set; }
    public Quantity Quantity { get; private set; }
    /// <summary>Giá vốn/đơn vị gốc áp cho dòng này (giá nhập với phiếu nhập, giá bình quân với phiếu xuất).</summary>
    public decimal UnitCost { get; private set; }
    public Quantity BalanceAfter { get; private set; }
    public decimal AverageCostAfter { get; private set; }
    public Guid? SourceDocumentId { get; private set; }
    public string? SourceDocumentNumber { get; private set; }
    public string? Note { get; private set; }

    public Money CostAmount => Money.FromDecimal(Quantity.Value * UnitCost);

    private StockMovement() { }

    internal static StockMovement Create(Guid productId, DateTime at, StockMovementType type, Quantity quantity,
        decimal unitCost, Quantity balanceAfter, decimal averageCostAfter, DocumentRef? source, string? note) => new()
    {
        ProductId = productId,
        OccurredAt = at,
        Type = type,
        Quantity = quantity,
        UnitCost = unitCost,
        BalanceAfter = balanceAfter,
        AverageCostAfter = averageCostAfter,
        SourceDocumentId = source?.Id,
        SourceDocumentNumber = source?.Number,
        Note = note,
    };
}

public sealed record DocumentRef(Guid Id, string Number);
