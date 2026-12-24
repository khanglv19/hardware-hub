using HardwareHub.Domain.Common;

namespace HardwareHub.Domain.Sales;

/// <summary>
/// Một dòng nhật ký thao tác tại quầy: ai, ca nào, lúc nào, làm gì với mặt hàng nào. Chỉ ghi thêm, không có cách sửa hay xóa.
/// </summary>
public sealed class CounterAction : Entity
{
    public DateTime At { get; private set; }
    public Guid CashierId { get; private set; }
    public string CashierName { get; private set; } = null!;
    public Guid? ShiftId { get; private set; }
    public Guid? OrderId { get; private set; }
    /// <summary>Mã đơn tại quầy, hoặc số hóa đơn khi in lại.</summary>
    public string DocumentNumber { get; private set; } = null!;
    public CounterActionKind Kind { get; private set; }
    public Guid? ProductId { get; private set; }
    public string? ProductName { get; private set; }
    public string? UnitName { get; private set; }
    public Quantity? QuantityBefore { get; private set; }
    public Quantity? QuantityAfter { get; private set; }
    public string? Details { get; private set; }

    private CounterAction() { }

    public static CounterAction FromOrder(CounterOrderChanged e, Guid cashierId, string cashierName, Guid? shiftId, DateTime at) => new()
    {
        At = at,
        CashierId = cashierId,
        CashierName = cashierName,
        ShiftId = shiftId,
        OrderId = e.OrderId,
        DocumentNumber = e.OrderNumber,
        Kind = e.Kind,
        ProductId = e.ProductId,
        ProductName = e.ProductName,
        UnitName = e.UnitName,
        QuantityBefore = e.QuantityBefore,
        QuantityAfter = e.QuantityAfter,
        Details = e.Details,
    };

    public static CounterAction Reprint(string invoiceNumber, int copy, Guid cashierId, string cashierName, Guid? shiftId, DateTime at) => new()
    {
        At = at,
        CashierId = cashierId,
        CashierName = cashierName,
        ShiftId = shiftId,
        DocumentNumber = invoiceNumber,
        Kind = CounterActionKind.Reprint,
        Details = $"In lần thứ {copy}",
    };
}
