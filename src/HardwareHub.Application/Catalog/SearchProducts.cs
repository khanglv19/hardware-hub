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
    IReadOnlyList<ProductUnitDto> Units);

/// <summary>Tìm hàng theo một phần mã/tên/tên gọi tắt, không dấu ("ong 21 binh minh"), hoặc đúng mã vạch.</summary>
public sealed record SearchProductsQuery(string Text, int Take = 30, bool IncludeDiscontinued = false)
    : IQuery<IReadOnlyList<ProductSearchItem>>;

/// <summary>Phía đọc (CQRS): truy vấn tối ưu riêng, trả DTO, không tải aggregate.</summary>
public interface IProductReadService
{
    Task<IReadOnlyList<ProductSearchItem>> SearchAsync(string[] terms, string rawText, int take, bool includeDiscontinued, CancellationToken ct);
}

internal sealed class SearchProductsHandler(IProductReadService reader) : IQueryHandler<SearchProductsQuery, IReadOnlyList<ProductSearchItem>>
{
    public Task<IReadOnlyList<ProductSearchItem>> HandleAsync(SearchProductsQuery query, CancellationToken ct)
    {
        var terms = TextNormalizer.ToSearchKey(query.Text).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return reader.SearchAsync(terms, query.Text.Trim(), Math.Clamp(query.Take, 1, 200), query.IncludeDiscontinued, ct);
    }
}
