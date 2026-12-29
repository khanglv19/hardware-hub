using HardwareHub.Application.Abstractions;
using HardwareHub.Application.Abstractions.Messaging;
using HardwareHub.Application.Abstractions.Persistence;
using HardwareHub.Application.Behaviors;
using HardwareHub.Domain.Common;
using HardwareHub.Domain.Identity;
using HardwareHub.Domain.Pricing;

namespace HardwareHub.Application.Pricing;

public sealed record PromotionProductDto(Guid ProductId, string Code, string Name);

public sealed record PromotionDto(Guid Id, string Name, DateOnly StartDate, DateOnly EndDate, PromotionKind Kind, decimal Value,
    bool IsActive, IReadOnlyList<PromotionProductDto> Products)
{
    public string DiscountText => Kind == PromotionKind.Percent ? $"giảm {Value:0.##}%" : $"giảm {Value:#,0}đ/đơn vị gốc".Replace(',', '.');
    /// <summary>Ngày ở cửa hàng, không phải ngày của máy chủ: hai nơi có thể khác múi giờ.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public DateOnly Today { get; init; }
    public string StatusText => !IsActive ? "Đã tắt" : EndDate < Today ? "Đã hết hạn" : StartDate > Today ? "Sắp chạy" : "Đang chạy";
    public string ProductCountText => $"{Products.Count} mặt hàng";
    public string PeriodText => $"{StartDate:dd/MM/yyyy} - {EndDate:dd/MM/yyyy}";
}

public interface IPromotionReadService
{
    Task<IReadOnlyList<PromotionDto>> ListAsync(CancellationToken ct);
    /// <summary>Mã và tên các mặt hàng thuộc một nhóm hàng (để thêm nhanh cả nhóm vào chương trình).</summary>
    Task<IReadOnlyList<PromotionProductDto>> GetCategoryProductsAsync(Guid categoryId, CancellationToken ct);
}

public sealed record ListPromotionsQuery : IQuery<IReadOnlyList<PromotionDto>>;

internal sealed class ListPromotionsHandler(IPromotionReadService reader, IClock clock) : IQueryHandler<ListPromotionsQuery, IReadOnlyList<PromotionDto>>
{
    public async Task<IReadOnlyList<PromotionDto>> HandleAsync(ListPromotionsQuery q, CancellationToken ct) =>
        (await reader.ListAsync(ct)).Select(p => p with { Today = clock.Today }).ToList();
}

public sealed record GetCategoryProductsQuery(Guid CategoryId) : IQuery<IReadOnlyList<PromotionProductDto>>;

internal sealed class GetCategoryProductsHandler(IPromotionReadService reader) : IQueryHandler<GetCategoryProductsQuery, IReadOnlyList<PromotionProductDto>>
{
    public Task<IReadOnlyList<PromotionProductDto>> HandleAsync(GetCategoryProductsQuery q, CancellationToken ct) => reader.GetCategoryProductsAsync(q.CategoryId, ct);
}

/// <summary>Thêm (Id = null) hoặc sửa chương trình khuyến mãi.</summary>
public sealed record SavePromotionCommand(Guid? Id, string Name, DateOnly StartDate, DateOnly EndDate, PromotionKind Kind, decimal Value,
    bool IsActive, IReadOnlyList<Guid> ProductIds) : ICommand<Guid>, IRequirePermission
{
    public Permission RequiredPermission => Permission.ChangePrices;
}

internal sealed class SavePromotionHandler(IRepository<Promotion> promotions) : ICommandHandler<SavePromotionCommand, Guid>
{
    public async Task<Guid> HandleAsync(SavePromotionCommand c, CancellationToken ct)
    {
        if (c.Id is { } id)
        {
            var existing = await promotions.FindAsync(id, ct) ?? throw new NotFoundException("chương trình khuyến mãi", id);
            existing.Update(c.Name, c.StartDate, c.EndDate, c.Kind, c.Value, c.IsActive, c.ProductIds);
            return existing.Id;
        }
        var p = Promotion.Create(c.Name, c.StartDate, c.EndDate, c.Kind, c.Value, c.ProductIds);
        if (!c.IsActive) p.Update(c.Name, c.StartDate, c.EndDate, c.Kind, c.Value, false, c.ProductIds);
        promotions.Add(p);
        return p.Id;
    }
}
