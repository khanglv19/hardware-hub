using HardwareHub.Application.Abstractions.Messaging;
using HardwareHub.Application.Sales;
using HardwareHub.Application.Settings;
using HardwareHub.Domain.Common;

namespace HardwareHub.Application.Catalog;

public sealed record ProductUnitDto(Guid Id, string Name, decimal Factor, bool IsBase, long? RetailPrice)
{
    /// <summary>Giá lẻ quầy thật sự bán sau khi làm tròn, chưa tính khuyến mãi. Chỉ có ở kết quả tìm hàng.</summary>
    public long? CounterPrice { get; init; }
}

public sealed record ProductSearchItem(
    Guid Id,
    string Code,
    string Name,
    string BaseUnit,
    decimal OnHand,
    bool IsDiscontinued,
    IReadOnlyList<ProductUnitDto> Units,
    string? Category = null);

/// <summary>Tìm hàng theo một phần mã/tên/tên gọi tắt, không dấu ("ong 21 binh minh"), hoặc đúng mã vạch.</summary>
/// <param name="CategoryId">Chỉ tìm trong một nhóm hàng; quét đúng mã vạch thì bỏ qua nhóm.</param>
public sealed record SearchProductsQuery(string Text, int Take = 30, bool IncludeDiscontinued = false, Guid? CategoryId = null, int Skip = 0)
    : IQuery<IReadOnlyList<ProductSearchItem>>;

/// <summary>Phía đọc (CQRS): truy vấn tối ưu riêng, trả DTO, không tải aggregate.</summary>
public interface IProductReadService
{
    Task<IReadOnlyList<ProductSearchItem>> SearchAsync(string[] terms, SearchProductsQuery query, CancellationToken ct);
    Task<IReadOnlyList<ProductSearchItem>> GetByIdsAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct);
    /// <summary>Khớp tuyệt đối mã vạch (kèm đơn vị gắn với mã vạch, nếu có) hoặc mã hàng.</summary>
    Task<ScanMatch?> FindByScanAsync(string code, CancellationToken ct);
    /// <summary>Thông tin một mặt hàng, chưa kèm giá.</summary>
    Task<ProductInfoDto?> GetInfoAsync(Guid id, CancellationToken ct);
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

/// <param name="Price">Giá quầy bán cho khách lẻ, kèm khuyến mãi đang chạy; null = chưa đặt giá.</param>
public sealed record ProductInfoUnit(Guid Id, string Name, decimal Factor, bool IsBase, SalePrice? Price);

/// <summary>Mọi thông tin thu ngân được xem của một mặt hàng. Không có giá vốn và giá của nhóm khách khác: hai phần đó chỉ có ở <see cref="ProductDetailDto"/>.</summary>
public sealed record ProductInfoDto(
    Guid Id, string Code, string Name, string? Aliases, string? Specification, string? Category, string? Brand,
    string? Location, bool SoldByWeight, bool AllowCutting, bool IsDiscontinued, string BaseUnit, decimal OnHand, decimal MinStock,
    IReadOnlyList<ProductInfoUnit> Units, IReadOnlyList<string> Barcodes);

public sealed record GetProductInfoQuery(Guid Id) : IQuery<ProductInfoDto?>;

internal sealed class GetProductInfoHandler(IProductReadService reader, IQueryHandler<GetSalePricesQuery, IReadOnlyDictionary<Guid, SalePrice>> salePrices)
    : IQueryHandler<GetProductInfoQuery, ProductInfoDto?>
{
    public async Task<ProductInfoDto?> HandleAsync(GetProductInfoQuery query, CancellationToken ct)
    {
        if (await reader.GetInfoAsync(query.Id, ct) is not { } info) return null;
        var prices = await salePrices.HandleAsync(new GetSalePricesQuery(null, info.Units.Select(u => u.Id).ToList()), ct);
        return info with { Units = info.Units.Select(u => u with { Price = prices.GetValueOrDefault(u.Id) }).ToList() };
    }
}

public sealed record GetProductItemsQuery(IReadOnlyCollection<Guid> Ids) : IQuery<IReadOnlyList<ProductSearchItem>>;

internal sealed class GetProductItemsHandler(IProductReadService reader) : IQueryHandler<GetProductItemsQuery, IReadOnlyList<ProductSearchItem>>
{
    public Task<IReadOnlyList<ProductSearchItem>> HandleAsync(GetProductItemsQuery query, CancellationToken ct) => reader.GetByIdsAsync(query.Ids, ct);
}

internal sealed class SearchProductsHandler(IProductReadService reader, IStoreSettings settings) : IQueryHandler<SearchProductsQuery, IReadOnlyList<ProductSearchItem>>
{
    public async Task<IReadOnlyList<ProductSearchItem>> HandleAsync(SearchProductsQuery query, CancellationToken ct)
    {
        var terms = TextNormalizer.ToSearchKey(query.Text).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var products = await reader.SearchAsync(terms, query with { Text = query.Text.Trim(), Take = Math.Clamp(query.Take, 1, 200), Skip = Math.Max(query.Skip, 0) }, ct);
        var rounding = (await settings.GetStoreAsync(ct)).Rounding();
        return products.Select(p => p with
        {
            Units = p.Units.Select(u => u with { CounterPrice = u.RetailPrice is { } price ? rounding.UnitPrice(new Money(price)).Amount : null }).ToList(),
        }).ToList();
    }
}
