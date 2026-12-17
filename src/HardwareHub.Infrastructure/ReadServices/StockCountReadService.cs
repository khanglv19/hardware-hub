using Microsoft.EntityFrameworkCore;
using HardwareHub.Application.Inventory;
using HardwareHub.Domain.Common;
using HardwareHub.Domain.Inventory;
using HardwareHub.Infrastructure.Persistence;

namespace HardwareHub.Infrastructure.ReadServices;

internal sealed class StockCountReadService(HardwareHubDbContext db) : IStockCountReadService
{
    public async Task<IReadOnlyList<StockSnapshot>> GetSnapshotAsync(Guid? categoryId, string[] terms, bool onlyInStock, CancellationToken ct)
    {
        var q = db.Products.AsNoTracking().Where(p => !p.IsDiscontinued);
        if (categoryId is { } c) q = q.Where(p => p.CategoryId == c);
        foreach (var t in terms) q = q.Where(p => p.SearchKey.Contains(t));
        var products = await q.OrderBy(p => p.Code).ToListAsync(ct);
        var ids = products.Select(p => p.Id).ToList();
        var stock = await db.StockItems.AsNoTracking().Where(s => ids.Contains(s.ProductId)).ToDictionaryAsync(s => s.ProductId, ct);
        return products
            .Select(p => (p, s: stock.GetValueOrDefault(p.Id)))
            .Where(x => !onlyInStock || x.s is { OnHand.IsZero: false })
            .Select(x => new StockSnapshot(x.p.Id, x.p.Code, x.p.Name, x.p.Units.Single(u => u.IsBase).Name,
                x.s?.OnHand ?? Quantity.Zero, x.s?.AverageCost ?? 0))
            .ToList();
    }

    public async Task<IReadOnlyList<StockCountListItem>> ListAsync(int take, CancellationToken ct)
    {
        var counts = await db.StockCounts.AsNoTracking().OrderByDescending(c => c.StartedAt).Take(take).ToListAsync(ct);
        return counts.Select(c => new StockCountListItem(c.Id, c.Number, c.Scope, c.StartedAt, c.Status, c.Lines.Count, c.CountedLines,
            c.VarianceLines, c.ApprovedAt)).ToList();
    }

    public async Task<StockCountDto?> GetAsync(Guid id, CancellationToken ct)
    {
        var c = await db.StockCounts.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct);
        if (c is null) return null;
        var userIds = new[] { c.CreatedBy, c.ApprovedBy ?? Guid.Empty };
        var names = await db.Users.AsNoTracking().Where(u => userIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.DisplayName, ct);
        var lines = c.Lines.OrderBy(l => l.ProductCode).Select(l => new StockCountLineDto(l.Id, l.ProductId, l.ProductCode, l.ProductName, l.BaseUnit,
            l.SnapshotQuantity.Value, l.Counted?.Value, l.Variance?.Value,
            l.Variance is { } v ? (long)Math.Round(v.Value * l.SnapshotCost) : 0, l.Note)).ToList();
        return new StockCountDto(c.Id, c.Number, c.Scope, c.StartedAt, c.Status, names.GetValueOrDefault(c.CreatedBy, "?"), c.ApprovedAt,
            c.ApprovedBy is { } a ? names.GetValueOrDefault(a) : null, c.Note, lines, true);
    }
}
