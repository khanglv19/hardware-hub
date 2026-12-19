using Microsoft.EntityFrameworkCore;
using HardwareHub.Application.Pricing;
using HardwareHub.Infrastructure.Persistence;

namespace HardwareHub.Infrastructure.ReadServices;

internal sealed class PromotionReadService(HardwareHubDbContext db) : IPromotionReadService
{
    public async Task<IReadOnlyList<PromotionDto>> ListAsync(CancellationToken ct)
    {
        var promos = await db.Promotions.AsNoTracking().OrderByDescending(p => p.EndDate).ThenBy(p => p.Name).ToListAsync(ct);
        var ids = promos.SelectMany(p => p.Items.Select(i => i.ProductId)).Distinct().ToList();
        var products = await db.Products.AsNoTracking().Where(p => ids.Contains(p.Id))
            .Select(p => new PromotionProductDto(p.Id, p.Code, p.Name)).ToDictionaryAsync(p => p.ProductId, ct);
        return promos.Select(p => new PromotionDto(p.Id, p.Name, p.StartDate, p.EndDate, p.Kind, p.Value, p.IsActive,
            p.Items.Where(i => products.ContainsKey(i.ProductId)).Select(i => products[i.ProductId]).OrderBy(x => x.Code).ToList())).ToList();
    }

    public async Task<IReadOnlyList<PromotionProductDto>> GetCategoryProductsAsync(Guid categoryId, CancellationToken ct) =>
        await db.Products.AsNoTracking().Where(p => p.CategoryId == categoryId && !p.IsDiscontinued).OrderBy(p => p.Code)
            .Select(p => new PromotionProductDto(p.Id, p.Code, p.Name)).ToListAsync(ct);
}
