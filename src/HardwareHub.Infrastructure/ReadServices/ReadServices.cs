using Microsoft.EntityFrameworkCore;
using HardwareHub.Application.Catalog;
using HardwareHub.Application.Sales;
using HardwareHub.Domain.Common;
using HardwareHub.Domain.Debts;
using HardwareHub.Domain.Partners;
using HardwareHub.Domain.Pricing;
using HardwareHub.Domain.Sales;
using HardwareHub.Infrastructure.Persistence;

namespace HardwareHub.Infrastructure.ReadServices;

/// <summary>Phía đọc: truy vấn AsNoTracking, chỉ lấy cột cần thiết.</summary>
internal sealed class ProductReadService(HardwareHubDbContext db, IClock clock) : IProductReadService
{
    public async Task<IReadOnlyList<ProductSearchItem>> GetByIdsAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct) =>
        await ToItemsAsync(await db.Products.AsNoTracking().Where(p => ids.Contains(p.Id)).ToListAsync(ct), ct);

    public async Task<ScanMatch?> FindByScanAsync(string code, CancellationToken ct)
    {
        var active = db.Products.AsNoTracking().Where(p => !p.IsDiscontinued);
        var byBarcode = await active.Where(p => p.Barcodes.Any(b => b.Code == code)).FirstOrDefaultAsync(ct);
        var product = byBarcode ?? await active.Where(p => p.Code == code.ToUpperInvariant()).FirstOrDefaultAsync(ct);
        if (product is null) return null;
        var unitId = byBarcode?.Barcodes.First(b => b.Code == code).ProductUnitId;
        return new ScanMatch((await ToItemsAsync([product], ct))[0], unitId);
    }

    public async Task<ProductInfoDto?> GetInfoAsync(Guid id, CancellationToken ct)
    {
        var p = await db.Products.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        if (p is null) return null;
        var category = await db.Categories.AsNoTracking().Where(c => c.Id == p.CategoryId)
            .Select(c => c.CodePrefix == null ? c.Name : c.CodePrefix + " · " + c.Name).FirstOrDefaultAsync(ct);
        var brand = await db.Brands.AsNoTracking().Where(b => b.Id == p.BrandId).Select(b => b.Name).FirstOrDefaultAsync(ct);
        var stock = await db.StockItems.AsNoTracking().FirstOrDefaultAsync(s => s.ProductId == id, ct);
        return new ProductInfoDto(p.Id, p.Code, p.Name, p.Aliases, p.Specification, category, brand, p.Location,
            p.SoldByWeight, p.AllowCutting, p.IsDiscontinued, p.BaseUnit.Name, stock?.OnHand.Value ?? 0, p.MinStock.Value,
            p.Units.OrderBy(u => u.Factor).Select(u => new ProductInfoUnit(u.Id, u.Name, u.Factor, u.IsBase, null)).ToList(),
            p.Barcodes.Select(b => b.Code).ToList());
    }

    public async Task<IReadOnlyList<ProductSearchItem>> SearchAsync(string[] terms, SearchProductsQuery q, CancellationToken ct)
    {
        var query = db.Products.AsNoTracking();
        if (!q.IncludeDiscontinued) query = query.Where(p => !p.IsDiscontinued);

        // Quét mã vạch: khớp tuyệt đối thì trả ngay.
        var byBarcode = q.Text.Length > 0
            ? await query.Where(p => p.Barcodes.Any(b => b.Code == q.Text)).OrderBy(p => p.Code).Skip(q.Skip).Take(q.Take).ToListAsync(ct)
            : [];

        var products = byBarcode;
        if (products.Count == 0)
        {
            if (q.CategoryId is { } category) query = query.Where(p => p.CategoryId == category);
            foreach (var term in terms)
                query = query.Where(p => p.SearchKey.Contains(term));
            // Đúng mã lên đầu, rồi tới hàng có đủ các chữ nằm ở đầu từ trong tên. SearchKey bắt đầu bằng mã hàng nên " " + chữ
            // không khớp vào mã: gõ "ong 21" thì ống 21 đứng trên món có mã 210008
            var code = q.Text.ToUpperInvariant();
            products = await query.OrderByDescending(p => p.Code == code)
                .ThenByDescending(p => terms.All(t => p.SearchKey.Contains(" " + t))).ThenBy(p => p.Code)
                .Skip(q.Skip).Take(q.Take).ToListAsync(ct);
        }
        return await ToItemsAsync(products, ct);
    }

    private async Task<IReadOnlyList<ProductSearchItem>> ToItemsAsync(List<Domain.Catalog.Product> products, CancellationToken ct)
    {
        var productIds = products.Select(p => p.Id).ToList();
        var unitIds = products.SelectMany(p => p.Units.Select(u => u.Id)).ToList();
        var now = clock.Now;

        var stock = await db.StockItems.AsNoTracking()
            .Where(s => productIds.Contains(s.ProductId))
            .ToDictionaryAsync(s => s.ProductId, s => s.OnHand.Value, ct);

        var retail = (await db.PriceEntries.AsNoTracking()
                .Where(e => unitIds.Contains(e.ProductUnitId) && e.CustomerId == null && e.Tier == PriceTier.Retail && e.EffectiveFrom <= now)
                .ToListAsync(ct))
            .GroupBy(e => e.ProductUnitId)
            .ToDictionary(g => g.Key, g => g.MaxBy(e => e.EffectiveFrom)!.Price.Amount);

        var categoryIds = products.Select(p => p.CategoryId).Distinct().ToList();
        var categories = await db.Categories.AsNoTracking().Where(c => categoryIds.Contains(c.Id))
            .ToDictionaryAsync(c => c.Id, c => c.CodePrefix == null ? c.Name : c.CodePrefix + " · " + c.Name, ct);

        return products.Select(p => new ProductSearchItem(
            p.Id, p.Code, p.Name, p.Units.Single(u => u.IsBase).Name, stock.GetValueOrDefault(p.Id), p.IsDiscontinued,
            p.Units.OrderBy(u => u.Factor)
                .Select(u => new ProductUnitDto(u.Id, u.Name, u.Factor, u.IsBase, retail.TryGetValue(u.Id, out var price) ? price : null))
                .ToList(),
            p.CategoryId is { } category ? categories.GetValueOrDefault(category) : null)).ToList();
    }
}

internal sealed class PricingReadService(HardwareHubDbContext db) : IPricingReadService
{
    public async Task<IReadOnlyDictionary<Guid, EffectivePrices>> GetEffectivePricesAsync(
        Customer customer, IReadOnlyCollection<Guid> productUnitIds, DateTime at, CancellationToken ct)
    {
        var ids = productUnitIds.ToList();
        var entries = await db.PriceEntries.AsNoTracking()
            .Where(e => ids.Contains(e.ProductUnitId) && e.EffectiveFrom <= at)
            .Where(e => e.CustomerId == customer.Id || (e.CustomerId == null && (e.Tier == customer.Tier || e.Tier == PriceTier.Retail)))
            .ToListAsync(ct);

        // Khuyến mãi đang chạy hôm nay cho các mặt hàng có đơn vị trong danh sách
        var units = entries.Select(e => new { e.ProductUnitId, e.ProductId }).Distinct().ToList();
        var productIds = units.Select(u => u.ProductId).Distinct().ToList();
        var day = DateOnly.FromDateTime(at);
        var promos = await db.Promotions.AsNoTracking()
            .Where(p => p.IsActive && p.StartDate <= day && p.EndDate >= day && p.Items.Any(i => productIds.Contains(i.ProductId)))
            .ToListAsync(ct);
        var factors = await db.Products.AsNoTracking().Where(p => productIds.Contains(p.Id))
            .SelectMany(p => p.Units.Select(u => new { u.Id, u.Factor })).ToDictionaryAsync(x => x.Id, x => x.Factor, ct);

        return entries.GroupBy(e => e.ProductUnitId).ToDictionary(g => g.Key, g => new EffectivePrices(
            Latest(g.Where(e => e.CustomerId == customer.Id)),
            customer.Tier == PriceTier.Retail ? null : Latest(g.Where(e => e.CustomerId == null && e.Tier == customer.Tier)),
            Latest(g.Where(e => e.CustomerId == null && e.Tier == PriceTier.Retail)))
        {
            Factor = factors.GetValueOrDefault(g.Key, 1),
            Promotions = promos.Where(p => p.Items.Any(i => i.ProductId == g.First().ProductId)).ToList(),
        });
    }

    private static long? Latest(IEnumerable<PriceEntry> entries) => entries.MaxBy(e => e.EffectiveFrom)?.Price.Amount;
}

internal sealed class CreditReadService(HardwareHubDbContext db) : ICreditReadService
{
    public async Task<CreditCheck> GetCreditCheckAsync(Customer customer, DateOnly today, Guid? approvedBy, CancellationToken ct)
    {
        var open = await db.DebtItems.AsNoTracking()
            .Where(d => d.PartyType == PartyType.Customer && d.PartyId == customer.Id && !d.IsVoided && d.OriginalAmount != d.SettledAmount)
            .ToListAsync(ct);

        var debt = open.Aggregate(Money.Zero, (s, d) => s + d.Outstanding);
        return new CreditCheck(customer.CanBuyOnCredit, customer.CreditLimit, debt, open.Any(d => d.IsOverdue(today)), approvedBy);
    }

    public async Task<DateTime?> GetOldestOpenDebtDateAsync(Guid customerId, CancellationToken ct) =>
        await db.DebtItems.AsNoTracking()
            .Where(d => d.PartyType == PartyType.Customer && d.PartyId == customerId && !d.IsVoided && d.OriginalAmount != d.SettledAmount)
            .OrderBy(d => d.IncurredAt).Select(d => (DateTime?)d.IncurredAt).FirstOrDefaultAsync(ct);
}

internal sealed class ProductAdminReadService(HardwareHubDbContext db, IClock clock) : IProductAdminReadService
{
    public async Task<ProductDetailDto?> GetAsync(Guid id, CancellationToken ct)
    {
        var p = await db.Products.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        if (p is null) return null;
        var stock = await db.StockItems.AsNoTracking().FirstOrDefaultAsync(s => s.ProductId == id, ct);
        var prices = await GetCurrentTierPricesAsync([id], clock.Now, ct);
        return new ProductDetailDto(p.Id, p.Code, p.Name, p.Aliases, p.Specification, p.CategoryId, p.BrandId,
            p.MinStock.Value, p.Location, p.SoldByWeight, p.AllowCutting, p.IsDiscontinued,
            p.Units.OrderBy(u => u.Factor).Select(u => new ProductUnitEditDto(u.Id, u.Name, u.Factor, u.IsBase)).ToList(),
            p.Barcodes.Select(b => b.Code).ToList(), prices, stock?.OnHand.Value ?? 0, stock?.AverageCost ?? 0);
    }

    public async Task<IReadOnlyList<TierPriceDto>> GetCurrentTierPricesAsync(IReadOnlyCollection<Guid> productIds, DateTime at, CancellationToken ct)
    {
        var entries = await db.PriceEntries.AsNoTracking()
            .Where(e => productIds.Contains(e.ProductId) && e.CustomerId == null && e.EffectiveFrom <= at)
            .ToListAsync(ct);
        return entries.GroupBy(e => (e.ProductUnitId, e.Tier))
            .Select(g => g.MaxBy(e => e.EffectiveFrom)!)
            .Select(e => new TierPriceDto(e.ProductUnitId, e.Tier, e.Price.Amount, e.EffectiveFrom))
            .ToList();
    }

    public async Task<IReadOnlyList<PriceHistoryDto>> GetPriceHistoryAsync(Guid productId, CancellationToken ct)
    {
        var p = await db.Products.AsNoTracking().FirstAsync(x => x.Id == productId, ct);
        var units = p.Units.ToDictionary(u => u.Id, u => u.Name);
        var entries = await db.PriceEntries.AsNoTracking().Where(e => e.ProductId == productId)
            .OrderByDescending(e => e.EffectiveFrom).Take(300).ToListAsync(ct);
        var userIds = entries.Select(e => e.ChangedBy).Distinct().ToList();
        var customerIds = entries.Where(e => e.CustomerId != null).Select(e => e.CustomerId!.Value).Distinct().ToList();
        var users = await db.Users.AsNoTracking().Where(u => userIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.DisplayName, ct);
        var customers = await db.Customers.AsNoTracking().IgnoreAutoIncludes().Where(c => customerIds.Contains(c.Id)).ToDictionaryAsync(c => c.Id, c => c.Name, ct);
        return entries.Select(e => new PriceHistoryDto(e.EffectiveFrom, units.GetValueOrDefault(e.ProductUnitId, "?"), e.Tier,
            e.CustomerId is { } cid ? customers.GetValueOrDefault(cid) : null, e.Price.Amount, e.Reason, users.GetValueOrDefault(e.ChangedBy, ""))).ToList();
    }

    public async Task<IReadOnlyList<Guid>> FindProductIdsAsync(Guid? categoryId, Guid? brandId, string[] terms, CancellationToken ct)
    {
        var q = db.Products.AsNoTracking().IgnoreAutoIncludes().Where(p => !p.IsDiscontinued);
        if (categoryId is { } c) q = q.Where(p => p.CategoryId == c);
        if (brandId is { } b) q = q.Where(p => p.BrandId == b);
        foreach (var t in terms) q = q.Where(p => p.SearchKey.Contains(t));
        return await q.Select(p => p.Id).ToListAsync(ct);
    }

    public async Task<IReadOnlyList<NamedItem>> GetCategoriesAsync(CancellationToken ct) =>
        (await db.Categories.AsNoTracking().Select(c => new { c.Id, c.Name, c.CodePrefix }).ToListAsync(ct))
            .OrderBy(c => c.CodePrefix ?? "zz").ThenBy(c => c.Name)
            .Select(c => new NamedItem(c.Id, c.CodePrefix is null ? c.Name : $"{c.CodePrefix} · {c.Name}")).ToList();

    public async Task<IReadOnlyList<string>> GetCategoryPrefixesAsync(CancellationToken ct) =>
        await db.Categories.AsNoTracking().Where(c => c.CodePrefix != null).Select(c => c.CodePrefix!).ToListAsync(ct);

    public async Task<IReadOnlyList<NamedItem>> GetBrandsAsync(CancellationToken ct) =>
        await db.Brands.AsNoTracking().OrderBy(c => c.Name).Select(c => new NamedItem(c.Id, c.Name)).ToListAsync(ct);
}

internal sealed class UserReadService(HardwareHubDbContext db) : Application.Identity.IUserReadService
{
    public async Task<IReadOnlyList<Application.Identity.UserDto>> ListAsync(CancellationToken ct) =>
        await db.Users.AsNoTracking().OrderBy(u => u.Username)
            .Select(u => new Application.Identity.UserDto(u.Id, u.Username, u.DisplayName, u.Roles, u.IsActive, u.GrantedPermissions)).ToListAsync(ct);
}
