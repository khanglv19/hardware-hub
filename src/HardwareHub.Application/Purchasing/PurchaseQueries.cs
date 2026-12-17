using HardwareHub.Application.Abstractions.Messaging;
using HardwareHub.Domain.Common;
using HardwareHub.Domain.Purchasing;

namespace HardwareHub.Application.Purchasing;

public sealed record PurchaseListItem(Guid Id, string? Number, DateTime ReceivedAt, string SupplierName, string? SupplierReference,
    long Total, long Paid, long Payable, PurchaseReceiptStatus Status);

public sealed record PurchaseLineDto(string ProductName, string UnitName, decimal Quantity, long UnitCost, decimal? ActualBaseQuantity,
    decimal BaseQuantity, long Amount);

public sealed record PurchaseDetailDto(Guid Id, string? Number, DateTime ReceivedAt, Guid SupplierId, string SupplierName, string? SupplierPhone,
    string? SupplierReference, string CreatedByName, IReadOnlyList<PurchaseLineDto> Lines, long GoodsTotal, long FreightCost, long Total,
    long Paid, PaymentMethod? PaymentMethod, long Payable, string? Note);

public interface IPurchaseReadService
{
    Task<IReadOnlyList<PurchaseListItem>> SearchAsync(DateOnly from, DateOnly to, Guid? supplierId, int take, CancellationToken ct);
    Task<PurchaseDetailDto?> GetAsync(Guid id, CancellationToken ct);
    Task<long?> GetLastCostAsync(Guid productUnitId, CancellationToken ct);
}

public sealed record SearchPurchasesQuery(DateOnly From, DateOnly To, Guid? SupplierId = null, int Take = 500) : IQuery<IReadOnlyList<PurchaseListItem>>;

internal sealed class SearchPurchasesHandler(IPurchaseReadService reader) : IQueryHandler<SearchPurchasesQuery, IReadOnlyList<PurchaseListItem>>
{
    public Task<IReadOnlyList<PurchaseListItem>> HandleAsync(SearchPurchasesQuery q, CancellationToken ct) =>
        reader.SearchAsync(q.From, q.To, q.SupplierId, q.Take, ct);
}

public sealed record GetPurchaseQuery(Guid Id) : IQuery<PurchaseDetailDto?>;

internal sealed class GetPurchaseHandler(IPurchaseReadService reader) : IQueryHandler<GetPurchaseQuery, PurchaseDetailDto?>
{
    public Task<PurchaseDetailDto?> HandleAsync(GetPurchaseQuery q, CancellationToken ct) => reader.GetAsync(q.Id, ct);
}

/// <summary>Giá nhập lần gần nhất của một đơn vị hàng, để gợi ý khi lập phiếu nhập.</summary>
public sealed record GetLastPurchaseCostQuery(Guid ProductUnitId) : IQuery<long?>;

internal sealed class GetLastPurchaseCostHandler(IPurchaseReadService reader) : IQueryHandler<GetLastPurchaseCostQuery, long?>
{
    public Task<long?> HandleAsync(GetLastPurchaseCostQuery q, CancellationToken ct) => reader.GetLastCostAsync(q.ProductUnitId, ct);
}
