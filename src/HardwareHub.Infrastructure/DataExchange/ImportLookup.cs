using Microsoft.EntityFrameworkCore;
using HardwareHub.Application.DataExchange;
using HardwareHub.Domain.Common;
using HardwareHub.Infrastructure.Persistence;

namespace HardwareHub.Infrastructure.DataExchange;

internal sealed class ImportLookup(HardwareHubDbContext db) : IImportLookup
{
    public async Task<HashSet<string>> ProductCodesAsync(CancellationToken ct) =>
        (await db.Products.AsNoTracking().IgnoreAutoIncludes().Select(p => p.Code).ToListAsync(ct)).ToHashSet(StringComparer.OrdinalIgnoreCase);

    public async Task<Dictionary<string, (Guid Id, IReadOnlyDictionary<string, (Guid UnitId, decimal Factor)> Units)>> ProductsByCodeAsync(CancellationToken ct)
    {
        var list = await db.Products.AsNoTracking().ToListAsync(ct);
        return list.ToDictionary(p => p.Code, p => (p.Id,
            (IReadOnlyDictionary<string, (Guid, decimal)>)p.Units.ToDictionary(u => u.Name, u => (u.Id, u.Factor), StringComparer.OrdinalIgnoreCase)),
            StringComparer.OrdinalIgnoreCase);
    }

    public async Task<HashSet<Guid>> ProductsWithStockAsync(CancellationToken ct) =>
        (await db.StockMovements.AsNoTracking().Select(m => m.ProductId).Distinct().ToListAsync(ct)).ToHashSet();

    public async Task<HashSet<string>> BarcodesAsync(CancellationToken ct) =>
        (await db.Products.AsNoTracking().SelectMany(p => p.Barcodes.Select(b => b.Code)).ToListAsync(ct)).ToHashSet();

    public async Task<(HashSet<string> Codes, HashSet<string> Phones, HashSet<string> Names)> CustomersAsync(CancellationToken ct)
    {
        var list = await db.Customers.AsNoTracking().IgnoreAutoIncludes().Select(c => new { c.Code, c.Phone, c.Name }).ToListAsync(ct);
        return (list.Select(c => c.Code).ToHashSet(StringComparer.OrdinalIgnoreCase),
            list.Where(c => c.Phone != null).Select(c => new string(c.Phone!.Where(char.IsDigit).ToArray())).ToHashSet(),
            list.Select(c => TextNormalizer.ToSearchKey(c.Name)).ToHashSet());
    }

    public async Task<(HashSet<string> Codes, HashSet<string> Names)> SuppliersAsync(CancellationToken ct)
    {
        var list = await db.Suppliers.AsNoTracking().Select(s => new { s.Code, s.Name }).ToListAsync(ct);
        return (list.Select(s => s.Code).ToHashSet(StringComparer.OrdinalIgnoreCase), list.Select(s => TextNormalizer.ToSearchKey(s.Name)).ToHashSet());
    }

    public async Task<Dictionary<string, Guid>> CategoriesAsync(CancellationToken ct) =>
        (await db.Categories.AsNoTracking().ToListAsync(ct)).GroupBy(c => TextNormalizer.ToSearchKey(c.Name)).ToDictionary(g => g.Key, g => g.First().Id);

    public async Task<Dictionary<string, Guid>> BrandsAsync(CancellationToken ct) =>
        (await db.Brands.AsNoTracking().ToListAsync(ct)).GroupBy(c => TextNormalizer.ToSearchKey(c.Name)).ToDictionary(g => g.Key, g => g.First().Id);
}
