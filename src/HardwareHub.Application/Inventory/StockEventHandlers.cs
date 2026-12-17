using HardwareHub.Application.Abstractions.Messaging;
using HardwareHub.Application.Abstractions.Persistence;
using HardwareHub.Application.Abstractions.Services;
using HardwareHub.Domain.Common;
using HardwareHub.Domain.Inventory;
using HardwareHub.Domain.Purchasing;
using HardwareHub.Domain.Sales;

namespace HardwareHub.Application.Inventory;

/// <summary>Module Kho phản ứng khi bán hàng: trừ tồn theo đơn vị gốc, ghi sổ kho theo giá vốn bình quân.</summary>
internal sealed class IssueStockOnSaleCompleted(IStockRepository stock, StoreOptions options) : IDomainEventHandler<SaleCompleted>
{
    public async Task HandleAsync(SaleCompleted e, CancellationToken ct)
    {
        if (e.ForDelivery) return; // đơn giao tận nơi: trừ kho khi phiếu giao xuất kho
        var items = await stock.GetOrCreateAsync(e.Items.Select(i => i.ProductId).Distinct(), ct);
        var source = new DocumentRef(e.InvoiceId, e.InvoiceNumber);

        foreach (var sold in e.Items)
            stock.AddMovement(items[sold.ProductId].Issue(sold.BaseQuantity, StockMovementType.Sale, e.OccurredAt, options.AllowNegativeStock, source));
    }
}

/// <summary>Phiếu giao xuất kho: trừ tồn, ghi sổ kho theo hóa đơn gốc (để hủy hóa đơn, trả hàng, báo cáo lãi tìm được giá vốn).</summary>
internal sealed class IssueStockOnDeliveryDispatched(IStockRepository stock, StoreOptions options) : IDomainEventHandler<DeliveryDispatched>
{
    public async Task HandleAsync(DeliveryDispatched e, CancellationToken ct)
    {
        var items = await stock.GetOrCreateAsync(e.Items.Select(i => i.ProductId).Distinct(), ct);
        var source = new DocumentRef(e.InvoiceId, e.Number);
        foreach (var sold in e.Items)
            stock.AddMovement(items[sold.ProductId].Issue(sold.BaseQuantity, StockMovementType.Sale, e.OccurredAt, options.AllowNegativeStock, source,
                "Xuất giao " + e.Number));
    }
}

/// <summary>Giao thiếu / khách từ chối một phần: nhập lại kho đúng giá vốn lúc xuất.</summary>
internal sealed class RestockOnDeliveryShortfall(IStockRepository stock) : IDomainEventHandler<DeliveryCompleted>
{
    public async Task HandleAsync(DeliveryCompleted e, CancellationToken ct)
    {
        if (e.Returned.Count == 0) return;
        var issued = (await stock.GetMovementsBySourceAsync(e.InvoiceId, ct)).Where(m => m.Type == StockMovementType.Sale).ToList();
        var items = await stock.GetOrCreateAsync(e.Returned.Select(i => i.ProductId).Distinct(), ct);
        var source = new DocumentRef(e.InvoiceId, e.Number);
        foreach (var r in e.Returned)
        {
            var cost = issued.Where(m => m.ProductId == r.ProductId).OrderByDescending(m => m.SourceDocumentNumber == e.Number)
                .Select(m => (decimal?)m.UnitCost).FirstOrDefault() ?? items[r.ProductId].AverageCost;
            stock.AddMovement(items[r.ProductId].Restore(r.BaseQuantity, cost, StockMovementType.DeliveryReturn, e.OccurredAt, source,
                "Giao không hết " + e.Number));
        }
    }
}

/// <summary>Hủy hóa đơn: hoàn kho đúng số lượng và đúng giá vốn đã xuất.</summary>
internal sealed class RestoreStockOnSaleCancelled(IStockRepository stock) : IDomainEventHandler<SaleCancelled>
{
    public async Task HandleAsync(SaleCancelled e, CancellationToken ct)
    {
        var issued = await stock.GetMovementsBySourceAsync(e.InvoiceId, ct);
        var items = await stock.GetOrCreateAsync(issued.Select(m => m.ProductId).Distinct(), ct);
        var source = new DocumentRef(e.InvoiceId, e.InvoiceNumber);

        // Tính ròng: đơn giao nhiều đợt có thể đã nhập lại phần giao không hết
        foreach (var g in issued.Where(m => m.Type is StockMovementType.Sale or StockMovementType.DeliveryReturn).GroupBy(m => m.ProductId))
        {
            var net = g.Aggregate(new Quantity(0), (sum, m) => sum + m.Quantity);
            if (net.Value >= 0) continue;
            var sold = g.Where(m => m.Type == StockMovementType.Sale).ToList();
            var cost = sold.Sum(m => -m.Quantity.Value * m.UnitCost) / sold.Sum(m => -m.Quantity.Value);
            stock.AddMovement(items[g.Key].Restore(-net, cost, StockMovementType.SaleCancellation, e.OccurredAt, source, "Hủy hóa đơn"));
        }
    }
}

/// <summary>Nhập hàng: cộng tồn và cập nhật giá vốn bình quân.</summary>
internal sealed class ReceiveStockOnGoodsReceived(IStockRepository stock) : IDomainEventHandler<GoodsReceived>
{
    public async Task HandleAsync(GoodsReceived e, CancellationToken ct)
    {
        var items = await stock.GetOrCreateAsync(e.Items.Select(i => i.ProductId).Distinct(), ct);
        var source = new DocumentRef(e.ReceiptId, e.ReceiptNumber);

        foreach (var received in e.Items)
            stock.AddMovement(items[received.ProductId].Receive(received.BaseQuantity, received.UnitCost, StockMovementType.Purchase, e.OccurredAt, source));
    }
}

/// <summary>Khách trả hàng còn bán được: nhập lại kho theo giá vốn lúc bán (nếu có hóa đơn gốc), hàng hỏng không nhập.</summary>
internal sealed class RestockOnCustomerReturn(IStockRepository stock) : IDomainEventHandler<GoodsReturnedByCustomer>
{
    public async Task HandleAsync(GoodsReturnedByCustomer e, CancellationToken ct)
    {
        var restock = e.Items.Where(i => i.Restock).ToList();
        if (restock.Count == 0) return;
        var items = await stock.GetOrCreateAsync(restock.Select(i => i.ProductId).Distinct(), ct);
        var saleCost = e.InvoiceId is { } invoiceId
            ? (await stock.GetMovementsBySourceAsync(invoiceId, ct)).Where(m => m.Type == StockMovementType.Sale)
                .GroupBy(m => m.ProductId).ToDictionary(g => g.Key, g => g.First().UnitCost)
            : [];
        var source = new DocumentRef(e.ReturnId, e.ReturnNumber);
        foreach (var r in restock)
        {
            var item = items[r.ProductId];
            var cost = saleCost.TryGetValue(r.ProductId, out var c) ? c : item.AverageCost;
            stock.AddMovement(item.Restore(r.BaseQuantity, cost, StockMovementType.SaleReturn, e.OccurredAt, source, "Khách trả hàng"));
        }
    }
}

/// <summary>Trả hàng nhà cung cấp: xuất kho theo giá vốn bình quân.</summary>
internal sealed class IssueStockOnSupplierReturn(IStockRepository stock, StoreOptions options) : IDomainEventHandler<GoodsReturnedToSupplier>
{
    public async Task HandleAsync(GoodsReturnedToSupplier e, CancellationToken ct)
    {
        var items = await stock.GetOrCreateAsync(e.Items.Select(i => i.ProductId).Distinct(), ct);
        var source = new DocumentRef(e.ReturnId, e.ReturnNumber);
        foreach (var r in e.Items)
            stock.AddMovement(items[r.ProductId].Issue(r.BaseQuantity, StockMovementType.PurchaseReturn, e.OccurredAt, options.AllowNegativeStock, source, "Trả hàng NCC"));
    }
}

/// <summary>Duyệt kiểm kho: điều chỉnh tồn theo chênh lệch, ghi sổ kho loại "Điều chỉnh".</summary>
internal sealed class AdjustStockOnCountApproved(IStockRepository stock) : IDomainEventHandler<StockCountApproved>
{
    public async Task HandleAsync(StockCountApproved e, CancellationToken ct)
    {
        if (e.Variances.Count == 0) return;
        var items = await stock.GetOrCreateAsync(e.Variances.Select(v => v.ProductId).Distinct(), ct);
        var source = new DocumentRef(e.CountId, e.Number);
        foreach (var v in e.Variances)
            if (items[v.ProductId].AdjustBy(v.Delta, e.OccurredAt, v.Reason, source) is { } m) stock.AddMovement(m);
    }
}
