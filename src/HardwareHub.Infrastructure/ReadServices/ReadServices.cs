using Microsoft.EntityFrameworkCore;
using HardwareHub.Application.Catalog;
using HardwareHub.Application.Sales;
using HardwareHub.Domain.Catalog;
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
    public async Task<ScanMatch?> FindByScanAsync(string code, CancellationToken ct)
    {
        var active = db.Products.AsNoTracking().Where(p => !p.IsDiscontinued);
        var barcode = await active.SelectMany(p => p.Barcodes.Where(b => b.Code == code).Select(b => new { p.Id, b.ProductUnitId })).FirstOrDefaultAsync(ct);
        var found = await ToItemsAsync(barcode is null ? active.Where(p => p.Code == code.ToUpperInvariant()) : active.Where(p => p.Id == barcode.Id), ct);
        return found.Count == 0 ? null : new ScanMatch(found[0], barcode?.ProductUnitId);
    }

    public async Task<ProductInfoDto?> GetInfoAsync(Guid id, CancellationToken ct)
    {
        var p = await db.Products.AsNoTracking().Where(x => x.Id == id).Select(x => new
        {
            x.Id, x.Code, x.Name, x.Aliases, x.Specification, x.Location, x.SoldByWeight, x.AllowCutting, x.IsDiscontinued, x.MinStock,
            Category = db.Categories.Where(c => c.Id == x.CategoryId).Select(c => c.CodePrefix == null ? c.Name : c.CodePrefix + " · " + c.Name).FirstOrDefault(),
            Brand = db.Brands.Where(b => b.Id == x.BrandId).Select(b => b.Name).FirstOrDefault(),
            OnHand = db.StockItems.Where(s => s.ProductId == x.Id).Select(s => (Quantity?)s.OnHand).FirstOrDefault(),
            Units = x.Units.OrderBy(u => u.Factor).Select(u => new { u.Id, u.Name, u.Factor, u.IsBase }).ToList(),
        }).AsSingleQuery().FirstOrDefaultAsync(ct);
        if (p is null) return null;
        var barcodes = await db.Products.Where(x => x.Id == id).SelectMany(x => x.Barcodes.Select(b => b.Code)).ToListAsync(ct);
        return new ProductInfoDto(p.Id, p.Code, p.Name, p.Aliases, p.Specification, p.Category, p.Brand, p.Location,
            p.SoldByWeight, p.AllowCutting, p.IsDiscontinued, p.Units.Single(u => u.IsBase).Name, p.OnHand?.Value ?? 0, p.MinStock.Value,
            p.Units.Select(u => new ProductInfoUnit(u.Id, u.Name, u.Factor, u.IsBase, null)).ToList(), barcodes);
    }

    public async Task<IReadOnlyList<ProductSearchItem>> SearchAsync(string[] terms, SearchProductsQuery q, CancellationToken ct)
    {
        var query = db.Products.AsNoTracking();
        if (!q.IncludeDiscontinued) query = query.Where(p => !p.IsDiscontinued);

        // Quét mã vạch: khớp tuyệt đối thì trả ngay.
        if (q.Text.Length > 0)
        {
            var byBarcode = await ToItemsAsync(query.Where(p => p.Barcodes.Any(b => b.Code == q.Text)).OrderBy(p => p.Code).Skip(q.Skip).Take(q.Take), ct);
            if (byBarcode.Count > 0) return byBarcode;
        }

        if (q.CategoryId is { } category) query = query.Where(p => p.CategoryId == category);
        foreach (var term in terms)
            query = query.Where(p => p.SearchKey.Contains(term));
        if (q.Text.Length == 0) return await ToItemsAsync(query.OrderBy(p => p.Code).Skip(q.Skip).Take(q.Take), ct);

        // Đúng mã lên đầu, rồi tới hàng có đủ các chữ nằm ở đầu từ trong tên. SearchKey bắt đầu bằng mã hàng nên " " + chữ
        // không khớp vào mã: gõ "ong 21" thì ống 21 đứng trên món có mã 210008
        var code = q.Text.ToUpperInvariant();
        return await ToItemsAsync(query.OrderByDescending(p => p.Code == code)
            .ThenByDescending(p => terms.All(t => p.SearchKey.Contains(" " + t))).ThenBy(p => p.Code).Skip(q.Skip).Take(q.Take), ct);
    }

    /// <summary>Lấy tồn kho, nhóm hàng, đơn vị và giá lẻ hiện hành của trang hàng này trong một câu lệnh.</summary>
    private async Task<IReadOnlyList<ProductSearchItem>> ToItemsAsync(IQueryable<Product> page, CancellationToken ct)
    {
        var now = clock.Now;
        var rows = await page.Select(p => new
        {
            p.Id, p.Code, p.Name, p.IsDiscontinued,
            OnHand = db.StockItems.Where(s => s.ProductId == p.Id).Select(s => (Quantity?)s.OnHand).FirstOrDefault(),
            Category = db.Categories.Where(c => c.Id == p.CategoryId).Select(c => c.CodePrefix == null ? c.Name : c.CodePrefix + " · " + c.Name).FirstOrDefault(),
            Units = p.Units.OrderBy(u => u.Factor).Select(u => new
            {
                u.Id, u.Name, u.Factor, u.IsBase,
                Retail = db.PriceEntries.Where(e => e.ProductUnitId == u.Id && e.Tier == PriceTier.Retail && e.CustomerId == null && e.EffectiveFrom <= now)
                    .OrderByDescending(e => e.EffectiveFrom).Select(e => (Money?)e.Price).FirstOrDefault(),
            }).ToList(),
        }).AsSingleQuery().ToListAsync(ct);

        return rows.Select(p => new ProductSearchItem(p.Id, p.Code, p.Name, p.Units.Single(u => u.IsBase).Name, p.OnHand?.Value ?? 0, p.IsDiscontinued,
            p.Units.Select(u => new ProductUnitDto(u.Id, u.Name, u.Factor, u.IsBase, u.Retail?.Amount)).ToList(), p.Category)).ToList();
    }
}

/// <param name="Age">1 là giá đang áp dụng, 2 là giá trước đó...</param>
internal sealed record PriceAge(Guid ProductUnitId, Guid ProductId, PriceTier Tier, Guid? CustomerId, long Price, DateTime EffectiveFrom, long Age);

internal static class PriceSql
{
    /// <summary>
    /// Bảng giá giữ mọi lần đổi giá; chỉ lấy giá đang áp dụng của từng đơn vị, nhóm khách và khách riêng.
    /// Lọc tiếp theo <c>ProductUnitId</c> thì SQL Server chỉ đọc giá của những đơn vị đó.
    /// </summary>
    public static IQueryable<PriceAge> CurrentPrices(this HardwareHubDbContext db, DateTime at) => db.Database.SqlQuery<PriceAge>($"""
        SELECT ProductUnitId, ProductId, Tier, CustomerId, Price, EffectiveFrom,
            ROW_NUMBER() OVER (PARTITION BY ProductUnitId, Tier, CustomerId ORDER BY EffectiveFrom DESC) AS Age
        FROM pricing.PriceEntries WHERE EffectiveFrom <= {at}
        """).Where(p => p.Age == 1);
}

internal sealed class PricingReadService(HardwareHubDbContext db) : IPricingReadService
{
    public async Task<IReadOnlyDictionary<Guid, EffectivePrices>> GetEffectivePricesAsync(
        Customer customer, IReadOnlyCollection<Guid> productUnitIds, DateTime at, CancellationToken ct)
    {
        var ids = productUnitIds.ToList();
        var entries = await db.CurrentPrices(at)
            .Where(e => ids.Contains(e.ProductUnitId))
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

    private static long? Latest(IEnumerable<PriceAge> entries) => entries.MaxBy(e => e.EffectiveFrom)?.Price;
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
        var products = productIds.ToList();
        var units = await db.Products.Where(p => EF.Parameter(products).Contains(p.Id)).SelectMany(p => p.Units.Select(u => u.Id)).ToListAsync(ct);
        return await db.CurrentPrices(at).Where(e => units.Contains(e.ProductUnitId) && e.CustomerId == null).OrderBy(e => e.Tier)
            .Select(e => new TierPriceDto(e.ProductUnitId, e.Tier, e.Price, e.EffectiveFrom)).ToListAsync(ct);
    }

    public async Task<ILookup<Guid, ProductUnitEditDto>> GetUnitsAsync(CancellationToken ct) =>
        (await db.Products.AsNoTracking().SelectMany(p => p.Units.Select(u => new { ProductId = p.Id, u.Id, u.Name, u.Factor, u.IsBase })).ToListAsync(ct))
            .OrderBy(u => u.Factor).ToLookup(u => u.ProductId, u => new ProductUnitEditDto(u.Id, u.Name, u.Factor, u.IsBase));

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
