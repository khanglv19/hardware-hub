using Microsoft.EntityFrameworkCore;
using QLCH.Application.Catalog;
using QLCH.Application.Sales;
using QLCH.Domain.Common;
using QLCH.Domain.Debts;
using QLCH.Domain.Partners;
using QLCH.Domain.Pricing;
using QLCH.Domain.Sales;
using QLCH.Infrastructure.Persistence;

namespace QLCH.Infrastructure.ReadServices;

/// <summary>Phía đọc: truy vấn AsNoTracking, chỉ lấy cột cần thiết.</summary>
internal sealed class ProductReadService(QlchDbContext db, IClock clock) : IProductReadService
{
    public async Task<IReadOnlyList<ProductSearchItem>> SearchAsync(string[] terms, string rawText, int take, bool includeDiscontinued, CancellationToken ct)
    {
        var query = db.Products.AsNoTracking();
        if (!includeDiscontinued) query = query.Where(p => !p.IsDiscontinued);

        // Quét mã vạch: khớp tuyệt đối thì trả ngay.
        var byBarcode = rawText.Length > 0
            ? await query.Where(p => p.Barcodes.Any(b => b.Code == rawText)).Take(take).ToListAsync(ct)
            : [];

        var products = byBarcode;
        if (products.Count == 0)
        {
            foreach (var term in terms)
                query = query.Where(p => p.SearchKey.Contains(term));
            products = await query.OrderBy(p => p.Code).Take(take).ToListAsync(ct);
        }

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

        return products.Select(p => new ProductSearchItem(
            p.Id, p.Code, p.Name, p.Units.Single(u => u.IsBase).Name, stock.GetValueOrDefault(p.Id), p.IsDiscontinued,
            p.Units.OrderBy(u => u.Factor)
                .Select(u => new ProductUnitDto(u.Id, u.Name, u.Factor, u.IsBase, retail.TryGetValue(u.Id, out var price) ? price : null))
                .ToList())).ToList();
    }
}

internal sealed class PricingReadService(QlchDbContext db) : IPricingReadService
{
    public async Task<IReadOnlyDictionary<Guid, EffectivePrices>> GetEffectivePricesAsync(
        Customer customer, IReadOnlyCollection<Guid> productUnitIds, DateTime at, CancellationToken ct)
    {
        var ids = productUnitIds.ToList();
        var entries = await db.PriceEntries.AsNoTracking()
            .Where(e => ids.Contains(e.ProductUnitId) && e.EffectiveFrom <= at)
            .Where(e => e.CustomerId == customer.Id || (e.CustomerId == null && (e.Tier == customer.Tier || e.Tier == PriceTier.Retail)))
            .ToListAsync(ct);

        return entries.GroupBy(e => e.ProductUnitId).ToDictionary(g => g.Key, g => new EffectivePrices(
            Latest(g.Where(e => e.CustomerId == customer.Id)),
            customer.Tier == PriceTier.Retail ? null : Latest(g.Where(e => e.CustomerId == null && e.Tier == customer.Tier)),
            Latest(g.Where(e => e.CustomerId == null && e.Tier == PriceTier.Retail))));
    }

    private static long? Latest(IEnumerable<PriceEntry> entries) => entries.MaxBy(e => e.EffectiveFrom)?.Price.Amount;
}

internal sealed class CreditReadService(QlchDbContext db) : ICreditReadService
{
    public async Task<CreditCheck> GetCreditCheckAsync(Customer customer, DateOnly today, Guid? approvedBy, CancellationToken ct)
    {
        var open = await db.DebtItems.AsNoTracking()
            .Where(d => d.PartyType == PartyType.Customer && d.PartyId == customer.Id && !d.IsVoided && d.OriginalAmount != d.SettledAmount)
            .ToListAsync(ct);

        var debt = open.Aggregate(Money.Zero, (s, d) => s + d.Outstanding);
        return new CreditCheck(customer.CanBuyOnCredit, customer.CreditLimit, debt, open.Any(d => d.IsOverdue(today)), approvedBy);
    }
}
