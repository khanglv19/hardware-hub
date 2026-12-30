using HardwareHub.Application.Abstractions;
using HardwareHub.Application.Abstractions.Messaging;
using HardwareHub.Application.Abstractions.Persistence;
using HardwareHub.Application.Abstractions.Services;
using HardwareHub.Application.Behaviors;
using HardwareHub.Application.Settings;
using HardwareHub.Domain.Catalog;
using HardwareHub.Domain.Common;
using HardwareHub.Domain.Identity;
using HardwareHub.Domain.Pricing;

namespace HardwareHub.Application.Catalog;

public sealed record NamedItem(Guid Id, string Name);

public sealed record ProductUnitEditDto(Guid Id, string Name, decimal Factor, bool IsBase);

public sealed record TierPriceDto(Guid ProductUnitId, PriceTier Tier, long Price, DateTime EffectiveFrom)
{
    /// <summary>Giá quầy thật sự bán sau khi làm tròn, chưa tính khuyến mãi. Chỉ có khi xem chi tiết mặt hàng.</summary>
    public long? CounterPrice { get; init; }
}

public sealed record ProductDetailDto(
    Guid Id, string Code, string Name, string? Aliases, string? Specification, Guid? CategoryId, Guid? BrandId,
    decimal MinStock, string? Location, bool SoldByWeight, bool AllowCutting, bool IsDiscontinued,
    IReadOnlyList<ProductUnitEditDto> Units, IReadOnlyList<string> Barcodes, IReadOnlyList<TierPriceDto> Prices,
    decimal OnHand, decimal AverageCost);

public sealed record PriceHistoryDto(DateTime EffectiveFrom, string UnitName, PriceTier Tier, string? CustomerName, long Price, string? Reason, string ChangedBy);

/// <summary>Một dòng xem trước khi đổi giá hàng loạt.</summary>
public sealed record PriceChangePreview(Guid ProductId, string ProductCode, string ProductName, Guid ProductUnitId, string UnitName,
    decimal Factor, PriceTier Tier, long OldPrice, long NewPrice);

public interface IProductAdminReadService
{
    Task<ProductDetailDto?> GetAsync(Guid id, CancellationToken ct);
    Task<IReadOnlyList<TierPriceDto>> GetCurrentTierPricesAsync(IReadOnlyCollection<Guid> productIds, DateTime at, CancellationToken ct);
    /// <summary>Đơn vị tính của mọi mặt hàng, tra theo mã nội bộ của hàng, đơn vị nhỏ trước.</summary>
    Task<ILookup<Guid, ProductUnitEditDto>> GetUnitsAsync(CancellationToken ct);
    Task<IReadOnlyList<PriceHistoryDto>> GetPriceHistoryAsync(Guid productId, CancellationToken ct);
    Task<IReadOnlyList<Guid>> FindProductIdsAsync(Guid? categoryId, Guid? brandId, string[] terms, CancellationToken ct);
    /// <summary>Nhóm hàng, tên hiển thị kèm đầu mã: "10 · Thép xây dựng".</summary>
    Task<IReadOnlyList<NamedItem>> GetCategoriesAsync(CancellationToken ct);
    Task<IReadOnlyList<string>> GetCategoryPrefixesAsync(CancellationToken ct);
    Task<IReadOnlyList<NamedItem>> GetBrandsAsync(CancellationToken ct);
}

public sealed record GetProductDetailQuery(Guid Id) : IQuery<ProductDetailDto?>;

internal sealed class GetProductDetailHandler(IProductAdminReadService reader, IStoreSettings settings, ICurrentUser user) : IQueryHandler<GetProductDetailQuery, ProductDetailDto?>
{
    public async Task<ProductDetailDto?> HandleAsync(GetProductDetailQuery q, CancellationToken ct)
    {
        if (await reader.GetAsync(q.Id, ct) is not { } detail) return null;
        var rounding = (await settings.GetStoreAsync(ct)).Rounding();
        return detail with
        {
            AverageCost = user.Can(Permission.ViewCostAndProfit) ? detail.AverageCost : 0,
            Prices = detail.Prices.Select(p => p with { CounterPrice = rounding.UnitPrice(new Money(p.Price)).Amount }).ToList(),
        };
    }
}

public sealed record GetPriceHistoryQuery(Guid ProductId) : IQuery<IReadOnlyList<PriceHistoryDto>>;

internal sealed class GetPriceHistoryHandler(IProductAdminReadService reader) : IQueryHandler<GetPriceHistoryQuery, IReadOnlyList<PriceHistoryDto>>
{
    public Task<IReadOnlyList<PriceHistoryDto>> HandleAsync(GetPriceHistoryQuery q, CancellationToken ct) => reader.GetPriceHistoryAsync(q.ProductId, ct);
}

public sealed record GetCatalogListsQuery : IQuery<(IReadOnlyList<NamedItem> Categories, IReadOnlyList<NamedItem> Brands)>;

internal sealed class GetCatalogListsHandler(IProductAdminReadService reader)
    : IQueryHandler<GetCatalogListsQuery, (IReadOnlyList<NamedItem> Categories, IReadOnlyList<NamedItem> Brands)>
{
    public async Task<(IReadOnlyList<NamedItem> Categories, IReadOnlyList<NamedItem> Brands)> HandleAsync(GetCatalogListsQuery q, CancellationToken ct) =>
        (await reader.GetCategoriesAsync(ct), await reader.GetBrandsAsync(ct));
}

/// <param name="CodePrefix">Đầu mã 2 số; bỏ trống thì lấy đầu mã kế tiếp chưa dùng.</param>
public sealed record AddCategoryCommand(string Name, string? CodePrefix = null) : ICommand<Guid>, IRequirePermission
{
    public Permission RequiredPermission => Permission.ManageProducts;
}

internal sealed class AddCategoryHandler(IRepository<Category> categories, IProductAdminReadService reader) : ICommandHandler<AddCategoryCommand, Guid>
{
    public async Task<Guid> HandleAsync(AddCategoryCommand cmd, CancellationToken ct)
    {
        var used = await reader.GetCategoryPrefixesAsync(ct);
        // Mặc định: đầu mã sau đầu mã lớn nhất đang dùng; hết chỗ thì lấy số trống đầu tiên; hết hẳn thì nhóm không có đầu mã.
        var free = Enumerable.Range(10, 90).Select(n => n.ToString()).Where(p => !used.Contains(p)).ToList();
        var max = used.Select(int.Parse).DefaultIfEmpty(9).Max();
        var prefix = string.IsNullOrWhiteSpace(cmd.CodePrefix)
            ? free.FirstOrDefault(p => int.Parse(p) > max) ?? free.FirstOrDefault()
            : cmd.CodePrefix.Trim();
        if (prefix is not null && used.Contains(prefix)) throw new DomainException($"Đầu mã {prefix} đã thuộc nhóm hàng khác.");
        var c = Category.Create(cmd.Name.Trim(), prefix);
        categories.Add(c);
        return c.Id;
    }
}

public sealed record AddBrandCommand(string Name) : ICommand<Guid>, IRequirePermission
{
    public Permission RequiredPermission => Permission.ManageProducts;
}

internal sealed class AddBrandHandler(IRepository<Brand> brands) : ICommandHandler<AddBrandCommand, Guid>
{
    public Task<Guid> HandleAsync(AddBrandCommand cmd, CancellationToken ct)
    {
        var b = Brand.Create(cmd.Name.Trim());
        brands.Add(b);
        return Task.FromResult(b.Id);
    }
}

/// <param name="Id">Null = đơn vị mới.</param>
public sealed record UnitEdit(Guid? Id, string Name, decimal Factor);

/// <summary>Sửa thông tin hàng. Mã hàng và đơn vị gốc cố định sau khi tạo (tồn kho tính theo đơn vị gốc).</summary>
public sealed record UpdateProductCommand(
    Guid Id, string Name, string? Aliases, string? Specification, Guid? CategoryId, Guid? BrandId,
    decimal MinStock, string? Location, bool SoldByWeight, bool AllowCutting, bool IsDiscontinued,
    IReadOnlyList<UnitEdit> Units, IReadOnlyList<string> NewBarcodes) : ICommand<Unit>, IRequirePermission, IValidatable
{
    public Permission RequiredPermission => Permission.ManageProducts;

    public IEnumerable<string> Validate()
    {
        if (string.IsNullOrWhiteSpace(Name)) yield return "Chưa nhập tên hàng.";
        if (Units.Any(u => u.Factor <= 0)) yield return "Hệ số quy đổi phải lớn hơn 0.";
        if (Units.Any(u => string.IsNullOrWhiteSpace(u.Name))) yield return "Đơn vị tính chưa có tên.";
    }
}

internal sealed class UpdateProductHandler(IProductRepository products) : ICommandHandler<UpdateProductCommand, Unit>
{
    public async Task<Unit> HandleAsync(UpdateProductCommand cmd, CancellationToken ct)
    {
        var p = await products.FindAsync(cmd.Id, ct) ?? throw new NotFoundException("mặt hàng", cmd.Id);
        p.UpdateInfo(cmd.Name, cmd.Aliases, cmd.Specification, cmd.CategoryId, cmd.BrandId, cmd.Location);
        p.SetFlags(cmd.SoldByWeight, cmd.AllowCutting);
        p.SetMinStock(cmd.MinStock);
        if (cmd.IsDiscontinued) p.Discontinue(); else p.Reactivate();

        foreach (var u in cmd.Units)
        {
            if (u.Id is { } id)
            {
                var unit = p.GetUnit(id);
                if (!unit.IsBase && unit.Factor != u.Factor) p.ChangeUnitFactor(id, u.Factor);
            }
            else p.AddUnit(u.Name, u.Factor);
        }
        foreach (var code in cmd.NewBarcodes.Where(c => !string.IsNullOrWhiteSpace(c))) p.AddBarcode(code);
        return Unit.Value;
    }
}

public sealed record PriceChange(Guid ProductUnitId, PriceTier Tier, long Price);

/// <summary>Đặt giá theo nhóm; chỉ ghi bản ghi giá mới cho ô thật sự thay đổi, nên lịch sử giá gọn.</summary>
public sealed record SetProductPricesCommand(Guid ProductId, IReadOnlyList<PriceChange> Prices, string? Reason = null)
    : ICommand<int>, IRequirePermission, IValidatable
{
    public Permission RequiredPermission => Permission.ChangePrices;

    public IEnumerable<string> Validate()
    {
        if (Prices.Any(p => p.Price < 0)) yield return "Giá không được âm.";
    }
}

internal sealed class SetProductPricesHandler(IProductRepository products, IProductAdminReadService reader, IRepository<PriceEntry> prices,
    ICurrentUser user, IClock clock) : ICommandHandler<SetProductPricesCommand, int>
{
    public async Task<int> HandleAsync(SetProductPricesCommand cmd, CancellationToken ct)
    {
        var now = clock.Now;
        var product = await products.FindAsync(cmd.ProductId, ct) ?? throw new NotFoundException("mặt hàng", cmd.ProductId);
        var current = (await reader.GetCurrentTierPricesAsync([product.Id], now, ct)).ToDictionary(p => (p.ProductUnitId, p.Tier), p => p.Price);
        var count = 0;
        foreach (var change in cmd.Prices)
        {
            product.GetUnit(change.ProductUnitId);
            if (current.TryGetValue((change.ProductUnitId, change.Tier), out var old) && old == change.Price) continue;
            prices.Add(PriceEntry.ForTier(product.Id, change.ProductUnitId, change.Tier, new Money(change.Price), now, user.UserId, cmd.Reason));
            count++;
        }
        return count;
    }
}

/// <summary>Đổi giá hàng loạt: theo nhóm hàng/thương hiệu/từ khóa, cộng số tiền trên mỗi đơn vị gốc hoặc theo %.</summary>
public sealed record BulkPriceChangeQuery(Guid? CategoryId, Guid? BrandId, string? Text, IReadOnlyList<PriceTier> Tiers,
    long? AmountPerBaseUnit, decimal? Percent, long RoundTo = 100) : IQuery<IReadOnlyList<PriceChangePreview>>;

internal sealed class BulkPriceChangeHandler(IProductAdminReadService reader, IProductRepository products, IClock clock)
    : IQueryHandler<BulkPriceChangeQuery, IReadOnlyList<PriceChangePreview>>
{
    public async Task<IReadOnlyList<PriceChangePreview>> HandleAsync(BulkPriceChangeQuery q, CancellationToken ct)
    {
        if (q.AmountPerBaseUnit is null == q.Percent is null) throw new ValidationException(["Chọn một cách đổi giá: theo số tiền hoặc theo %."]);
        if (q.CategoryId is null && q.BrandId is null && string.IsNullOrWhiteSpace(q.Text))
            throw new ValidationException(["Chọn nhóm hàng, thương hiệu hoặc nhập từ khóa để giới hạn hàng cần đổi giá."]);
        var adj = q.AmountPerBaseUnit is { } a ? PriceAdjustment.ByAmount(new Money(a), q.RoundTo) : PriceAdjustment.ByPercent(q.Percent!.Value, q.RoundTo);

        var ids = await reader.FindProductIdsAsync(q.CategoryId, q.BrandId, SearchTerms.Split(q.Text), ct);
        var byUnit = (await products.GetManyAsync(ids, ct)).SelectMany(p => p.Units.Select(u => (Product: p, Unit: u)))
            .ToDictionary(x => x.Unit.Id);
        var current = await reader.GetCurrentTierPricesAsync(ids.ToList(), clock.Now, ct);

        return current.Where(c => q.Tiers.Contains(c.Tier))
            .Select(c =>
            {
                var (p, unit) = byUnit[c.ProductUnitId];
                return new PriceChangePreview(p.Id, p.Code, p.Name, unit.Id, unit.Name, unit.Factor, c.Tier, c.Price,
                    adj.Apply(new Money(c.Price), unit.Factor).Amount);
            })
            .OrderBy(x => x.ProductCode).ThenBy(x => x.Factor).ThenBy(x => x.Tier).ToList();
    }
}

public sealed record ApplyBulkPriceChangeCommand(IReadOnlyList<PriceChangePreview> Rows, string Reason) : ICommand<int>, IRequirePermission, IValidatable
{
    public Permission RequiredPermission => Permission.ChangePrices;

    public IEnumerable<string> Validate()
    {
        if (string.IsNullOrWhiteSpace(Reason)) yield return "Ghi lý do đổi giá (vd: nhà máy tăng 200đ/kg).";
        if (Rows.Any(r => r.NewPrice < 0)) yield return "Giá mới không được âm.";
    }
}

internal sealed class ApplyBulkPriceChangeHandler(IRepository<PriceEntry> prices, IProductAdminReadService reader, ICurrentUser user, IClock clock)
    : ICommandHandler<ApplyBulkPriceChangeCommand, int>
{
    public async Task<int> HandleAsync(ApplyBulkPriceChangeCommand cmd, CancellationToken ct)
    {
        var now = clock.Now;
        var rows = cmd.Rows.Where(r => r.NewPrice != r.OldPrice).ToList();
        // Giá có thể đã đổi từ lúc xem trước (ở máy khác, hoặc bấm áp dụng hai lần): áp dụng tiếp sẽ tăng giá chồng lên nhau
        var current = (await reader.GetCurrentTierPricesAsync(rows.Select(r => r.ProductId).Distinct().ToList(), now, ct))
            .ToDictionary(p => (p.ProductUnitId, p.Tier), p => p.Price);
        if (rows.Any(r => !current.TryGetValue((r.ProductUnitId, r.Tier), out var price) || price != r.OldPrice))
            throw new DomainException("Giá đã thay đổi sau khi xem trước. Hãy xem trước lại rồi áp dụng.");
        foreach (var r in rows)
            prices.Add(PriceEntry.ForTier(r.ProductId, r.ProductUnitId, r.Tier, new Money(r.NewPrice), now, user.UserId, cmd.Reason.Trim()));
        return rows.Count;
    }
}
