using HardwareHub.Domain.Common;
using HardwareHub.Domain.Inventory;
using HardwareHub.Domain.Sales;

namespace HardwareHub.Domain.Purchasing;

/// <summary>
/// Phiếu xuất trả hàng cho nhà cung cấp: trừ kho, giảm nợ phải trả NCC (mặc định) hoặc NCC hoàn tiền.
/// </summary>
public sealed class PurchaseReturn : AggregateRoot
{
    private readonly List<PurchaseReturnLine> _lines = [];

    public string Number { get; private set; } = null!;
    public Guid SupplierId { get; private set; }
    public Guid? ReceiptId { get; private set; }
    public string? ReceiptNumber { get; private set; }
    public DateTime ReturnedAt { get; private set; }
    public Guid CreatedBy { get; private set; }
    public Guid? ShiftId { get; private set; }
    public RefundMethod RefundMethod { get; private set; }
    public string Reason { get; private set; } = null!;

    public IReadOnlyList<PurchaseReturnLine> Lines => _lines;
    public Money Total => _lines.Aggregate(Money.Zero, (s, l) => s + l.Amount);

    private PurchaseReturn() { }

    public static PurchaseReturn Create(string number, Guid supplierId, DocumentRef? receipt, IReadOnlyList<PurchaseReturnInput> lines,
        RefundMethod method, Guid createdBy, Guid? shiftId, DateTime at, string reason)
    {
        var r = new PurchaseReturn
        {
            Number = Guard.NotBlank(number, "Số phiếu"),
            SupplierId = supplierId,
            ReceiptId = receipt?.Id,
            ReceiptNumber = receipt?.Number,
            RefundMethod = method,
            CreatedBy = createdBy,
            ShiftId = shiftId,
            ReturnedAt = at,
            Reason = Guard.NotBlank(reason, "Lý do trả hàng").Trim(),
        };
        foreach (var l in lines.Where(l => l.Quantity.IsPositive))
            r._lines.Add(PurchaseReturnLine.Create(l));
        if (r._lines.Count == 0) throw new DomainException("Chưa chọn hàng trả.");
        r.Raise(new GoodsReturnedToSupplier(r.Id, r.Number, supplierId, shiftId, at, r.Total, method,
            r._lines.Select(x => new ReturnedItem(x.ProductId, x.BaseQuantity, true)).ToList()));
        return r;
    }
}

public sealed class PurchaseReturnLine : Entity
{
    public Guid ProductId { get; private set; }
    public Guid ProductUnitId { get; private set; }
    public string ProductName { get; private set; } = null!;
    public string UnitName { get; private set; } = null!;
    public decimal ConversionFactor { get; private set; }
    public Quantity Quantity { get; private set; }
    public Money UnitCost { get; private set; }

    public Quantity BaseQuantity => Quantity * ConversionFactor;
    public Money Amount => Money.FromDecimal(Quantity.Value * UnitCost.Amount);

    private PurchaseReturnLine() { }

    internal static PurchaseReturnLine Create(PurchaseReturnInput i) => new()
    {
        ProductId = i.ProductId,
        ProductUnitId = i.ProductUnitId,
        ProductName = i.ProductName,
        UnitName = i.UnitName,
        ConversionFactor = i.ConversionFactor > 0 ? i.ConversionFactor : throw new DomainException("Hệ số quy đổi không hợp lệ."),
        Quantity = Guard.Positive(i.Quantity, "Số lượng trả"),
        UnitCost = Guard.NotNegative(i.UnitCost, "Giá trả"),
    };
}

public sealed record PurchaseReturnInput(Guid ProductId, Guid ProductUnitId, string ProductName, string UnitName, decimal ConversionFactor,
    Quantity Quantity, Money UnitCost);

public sealed record GoodsReturnedToSupplier(
    Guid ReturnId,
    string ReturnNumber,
    Guid SupplierId,
    Guid? ShiftId,
    DateTime OccurredAt,
    Money Total,
    RefundMethod RefundMethod,
    IReadOnlyList<ReturnedItem> Items) : IDomainEvent;
