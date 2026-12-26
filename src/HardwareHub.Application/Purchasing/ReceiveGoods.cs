using HardwareHub.Application.Abstractions;
using HardwareHub.Application.Abstractions.Messaging;
using HardwareHub.Application.Abstractions.Persistence;
using HardwareHub.Application.Abstractions.Services;
using HardwareHub.Application.Behaviors;
using HardwareHub.Application.Cash;
using HardwareHub.Domain.Common;
using HardwareHub.Domain.Identity;
using HardwareHub.Domain.Purchasing;

namespace HardwareHub.Application.Purchasing;

/// <param name="ActualBaseQuantity">Số cân thực tế theo đơn vị gốc (thép); bỏ trống = theo barem.</param>
public sealed record ReceiveLine(Guid ProductId, Guid ProductUnitId, decimal Quantity, long UnitCost, decimal? ActualBaseQuantity = null);

public sealed record ReceiveGoodsCommand(
    Guid SupplierId,
    IReadOnlyList<ReceiveLine> Lines,
    long FreightCost = 0,
    long PaidAmount = 0,
    PaymentMethod? PaymentMethod = null,
    string? SupplierReference = null,
    DateTime? ReceivedAt = null,
    MoneySource? PaidFrom = null,
    Guid? PaidShiftId = null,
    string? IdempotencyKey = null) : ICommand<ReceiveGoodsResult>, IRequirePermission, IValidatable, IIdempotentCommand
{
    public Permission RequiredPermission => Permission.ReceiveGoods;

    public IEnumerable<string> Validate()
    {
        if (Lines.Count == 0) yield return "Phiếu nhập chưa có hàng.";
        if (Lines.Any(l => l.Quantity <= 0)) yield return "Số lượng nhập phải lớn hơn 0.";
        if (Lines.Any(l => l.UnitCost < 0)) yield return "Giá nhập không được âm.";
        if (FreightCost < 0 || PaidAmount < 0) yield return "Số tiền không được âm.";
        if (PaidAmount > 0)
            foreach (var error in DrawerCash.Validate(PaymentMethod == Domain.Common.PaymentMethod.Cash, PaidFrom, PaidShiftId)) yield return error;
    }
}

public sealed record ReceiveGoodsResult(Guid ReceiptId, string Number, long Total, long Payable);

internal sealed class ReceiveGoodsHandler(
    ISupplierRepository suppliers,
    IProductRepository products,
    IRepository<PurchaseReceipt> receipts,
    IShiftRepository shifts,
    IDocumentNumberGenerator numbers,
    ICurrentUser user,
    IClock clock) : ICommandHandler<ReceiveGoodsCommand, ReceiveGoodsResult>
{
    public async Task<ReceiveGoodsResult> HandleAsync(ReceiveGoodsCommand cmd, CancellationToken ct)
    {
        var now = clock.Now;
        var supplier = await suppliers.FindAsync(cmd.SupplierId, ct) ?? throw new NotFoundException("nhà cung cấp", cmd.SupplierId);
        var productMap = (await products.GetManyAsync(cmd.Lines.Select(l => l.ProductId).Distinct(), ct)).ToDictionary(p => p.Id);

        var receipt = PurchaseReceipt.Start(supplier.Id, user.UserId, cmd.ReceivedAt ?? now, cmd.SupplierReference);
        foreach (var line in cmd.Lines)
        {
            var product = productMap.GetValueOrDefault(line.ProductId) ?? throw new NotFoundException("mặt hàng", line.ProductId);
            var unit = product.GetUnit(line.ProductUnitId);
            receipt.AddLine(product.Id, unit.Id, product.Name, unit.Name, unit.Factor, line.Quantity, new Money(line.UnitCost),
                line.ActualBaseQuantity is { } actual ? new Quantity(actual) : null);
        }
        receipt.SetFreightCost(new Money(cmd.FreightCost));

        var number = await numbers.NextAsync(DocumentType.PurchaseReceipt, now, ct);
        var drawer = cmd.PaidAmount > 0 ? await shifts.FindShiftAsync(cmd.PaidFrom, cmd.PaidShiftId, ct) : null;
        receipt.Complete(number, new Money(cmd.PaidAmount), cmd.PaymentMethod, drawer);
        receipts.Add(receipt);

        return new ReceiveGoodsResult(receipt.Id, number, receipt.Total.Amount, receipt.PayableAmount.Amount);
    }
}
