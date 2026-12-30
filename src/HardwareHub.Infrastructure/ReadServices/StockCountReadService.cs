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
        var products = await q.OrderBy(p => p.Code).LeftJoin(db.StockItems, p => p.Id, s => s.ProductId, (p, s) => new
        {
            p.Id, p.Code, p.Name, BaseUnit = p.Units.Where(u => u.IsBase).Select(u => u.Name).First(), OnHand = (Quantity?)s!.OnHand, AverageCost = (decimal?)s.AverageCost,
        }).ToListAsync(ct);
        return products.Where(p => !onlyInStock || p.OnHand is { IsZero: false })
            .Select(p => new StockSnapshot(p.Id, p.Code, p.Name, p.BaseUnit, p.OnHand ?? Quantity.Zero, p.AverageCost ?? 0)).ToList();
    }

    public async Task<IReadOnlyList<StockCountListItem>> ListAsync(int take, CancellationToken ct)
    {
        var counts = db.StockCounts.AsNoTracking().OrderByDescending(c => c.StartedAt).Take(take);
        // Mỗi phiếu có thể vài nghìn dòng nên để SQL Server đếm
        var totals = db.Set<StockCountLine>().GroupBy(l => EF.Property<Guid>(l, "StockCountId")).Select(g => new
        {
            CountId = g.Key, Lines = g.Count(), Counted = g.Count(l => l.Counted != null), Different = g.Count(l => l.Counted != null && l.Counted != l.SnapshotQuantity),
        });
        return await counts.Join(totals, c => c.Id, t => t.CountId, (c, t) => new { c, t }).OrderByDescending(x => x.c.StartedAt)
            .Select(x => new StockCountListItem(x.c.Id, x.c.Number, x.c.Scope, x.c.StartedAt, x.c.Status, x.t.Lines, x.t.Counted, x.t.Different, x.c.ApprovedAt))
            .ToListAsync(ct);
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
