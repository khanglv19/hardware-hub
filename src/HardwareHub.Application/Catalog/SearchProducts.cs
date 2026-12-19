using HardwareHub.Application.Abstractions.Messaging;
using HardwareHub.Domain.Common;

namespace HardwareHub.Application.Catalog;

public sealed record ProductUnitDto(Guid Id, string Name, decimal Factor, bool IsBase, long? RetailPrice);

public sealed record ProductSearchItem(
    Guid Id,
    string Code,
    string Name,
    string BaseUnit,
    decimal OnHand,
    bool IsDiscontinued,
    IReadOnlyList<ProductUnitDto> Units,
    decimal AwaitingDelivery = 0)
{
    /// <summary>Tồn còn bán được: tồn kho trừ hàng đã bán chờ giao.</summary>
    public decimal Available => OnHand - AwaitingDelivery;
}

/// <summary>Tìm hàng theo một phần mã/tên/tên gọi tắt, không dấu ("ong 21 binh minh"), hoặc đúng mã vạch.</summary>
public sealed record SearchProductsQuery(string Text, int Take = 30, bool IncludeDiscontinued = false)
    : IQuery<IReadOnlyList<ProductSearchItem>>;

/// <summary>Phía đọc (CQRS): truy vấn tối ưu riêng, trả DTO, không tải aggregate.</summary>
public interface IProductReadService
{
    Task<IReadOnlyList<ProductSearchItem>> SearchAsync(string[] terms, string rawText, int take, bool includeDiscontinued, CancellationToken ct);
    Task<IReadOnlyList<ProductSearchItem>> GetByIdsAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct);
    /// <summary>Khớp tuyệt đối mã vạch (kèm đơn vị gắn với mã vạch, nếu có) hoặc mã hàng.</summary>
    Task<ScanMatch?> FindByScanAsync(string code, CancellationToken ct);
}

/// <param name="UnitId">Đơn vị gắn với mã vạch (vd mã vạch của thùng); null = dùng đơn vị bán mặc định.</param>
public sealed record ScanMatch(ProductSearchItem Product, Guid? UnitId);

/// <summary>Quét mã vạch hoặc gõ mã 6 số ở quầy: chỉ nhận khớp đúng, không tìm gần đúng.</summary>
public sealed record FindProductByScanQuery(string Code) : IQuery<ScanMatch?>;

internal sealed class FindProductByScanHandler(IProductReadService reader) : IQueryHandler<FindProductByScanQuery, ScanMatch?>
{
    public Task<ScanMatch?> HandleAsync(FindProductByScanQuery query, CancellationToken ct) =>
        string.IsNullOrWhiteSpace(query.Code) ? Task.FromResult<ScanMatch?>(null) : reader.FindByScanAsync(query.Code.Trim(), ct);
}

public sealed record GetProductItemsQuery(IReadOnlyCollection<Guid> Ids) : IQuery<IReadOnlyList<ProductSearchItem>>;

internal sealed class GetProductItemsHandler(IProductReadService reader) : IQueryHandler<GetProductItemsQuery, IReadOnlyList<ProductSearchItem>>
{
    public Task<IReadOnlyList<ProductSearchItem>> HandleAsync(GetProductItemsQuery query, CancellationToken ct) => reader.GetByIdsAsync(query.Ids, ct);
}

internal sealed class SearchProductsHandler(IProductReadService reader) : IQueryHandler<SearchProductsQuery, IReadOnlyList<ProductSearchItem>>
{
    public Task<IReadOnlyList<ProductSearchItem>> HandleAsync(SearchProductsQuery query, CancellationToken ct)
    {
        var terms = TextNormalizer.ToSearchKey(query.Text).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return reader.SearchAsync(terms, query.Text.Trim(), Math.Clamp(query.Take, 1, 200), query.IncludeDiscontinued, ct);
    }
}
