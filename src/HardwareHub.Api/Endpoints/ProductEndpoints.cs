using HardwareHub.Api.Security;
using HardwareHub.Application.Abstractions.Messaging;
using HardwareHub.Application.Abstractions;
using HardwareHub.Application.Catalog;
using HardwareHub.Application.Pricing;
using HardwareHub.Application.Sales;
using HardwareHub.Contracts;
using HardwareHub.Domain.Identity;

namespace HardwareHub.Api.Endpoints;

/// <summary>Tìm hàng và xem giá (Tra cứu đi qua đây nên không ghi gì vào giỏ hàng), sửa hàng hóa và bảng giá trên web.</summary>
internal static class ProductEndpoints
{
    private static async Task<ProductDetailDto> DetailAsync(Guid id, IDispatcher app, CancellationToken ct) =>
        await app.QueryAsync(new GetProductDetailQuery(id), ct) ?? throw new NotFoundException("mặt hàng", id);

    private static string Name(NameRequest r) => string.IsNullOrWhiteSpace(r.Name) ? throw new ValidationException(["Chưa nhập tên."]) : r.Name;

    public static void MapProducts(this IEndpointRouteBuilder api)
    {
        var products = api.MapGroup("/products");
        products.MapGet("/", (string? search, int? take, bool? includeDiscontinued, IDispatcher app, CancellationToken ct) =>
            app.QueryAsync(new SearchProductsQuery(search ?? "", take ?? 15, includeDiscontinued ?? false), ct));
        products.MapGet("/scan", async (string code, Guid? customerId, IDispatcher app, CancellationToken ct) =>
        {
            var match = await app.QueryAsync(new FindProductByScanQuery(code), ct) ?? throw new NotFoundException("hàng có mã", code);
            var prices = await app.QueryAsync(new GetSalePricesQuery(customerId, match.Product.Units.Select(u => u.Id).ToList()), ct);
            return new ProductPrices(match.Product, match.UnitId, prices);
        });
        // Màn hình Tra cứu ở quầy: ai đăng nhập cũng xem được nên không bao giờ kèm giá vốn hay giá của nhóm khách khác
        products.MapGet("/lookup", async (string? search, Guid? categoryId, int? skip, int? take, IDispatcher app, CancellationToken ct) =>
        {
            var found = await app.QueryAsync(new SearchProductsQuery(search ?? "", take ?? 50, IncludeDiscontinued: true, categoryId, skip ?? 0), ct);
            var prices = await app.QueryAsync(new GetSalePricesQuery(null, found.SelectMany(p => p.Units).Select(u => u.Id).ToList()), ct);
            return found.Select(p => new ProductPrices(p, null, p.Units.Where(u => prices.ContainsKey(u.Id)).ToDictionary(u => u.Id, u => prices[u.Id])));
        });
        products.MapGet("/categories", async (IDispatcher app, CancellationToken ct) => (await app.QueryAsync(new GetCatalogListsQuery(), ct)).Categories);
        products.MapGet("/{id:guid}/info", async (Guid id, IDispatcher app, CancellationToken ct) =>
            await app.QueryAsync(new GetProductInfoQuery(id), ct) ?? throw new NotFoundException("mặt hàng", id));

        products.MapGet("/{id:guid}", (Guid id, IDispatcher app, CancellationToken ct) => DetailAsync(id, app, ct))
            .Require(Permission.ManageProducts, Permission.ChangePrices);
        products.MapGet("/{id:guid}/price-history", (Guid id, IDispatcher app, CancellationToken ct) => app.QueryAsync(new GetPriceHistoryQuery(id), ct))
            .Require(Permission.ManageProducts, Permission.ChangePrices);
        products.MapPost("/", async (CreateProductCommand command, IDispatcher app, CancellationToken ct) =>
        {
            var id = await app.SendAsync(command with { Units = command.Units ?? [], Prices = command.Prices ?? [], Barcodes = command.Barcodes ?? [] }, ct);
            return Results.Created($"{ApiProtocol.BasePath}/products/{id}", await DetailAsync(id, app, ct));
        }).Require(Permission.ManageProducts);
        products.MapPut("/{id:guid}", async (Guid id, ProductUpdateRequest r, IDispatcher app, CancellationToken ct) =>
        {
            await app.SendAsync(new UpdateProductCommand(id, r.Name, r.Aliases, r.Specification, r.CategoryId, r.BrandId, r.MinStock, r.Location,
                r.SoldByWeight, r.AllowCutting, r.IsDiscontinued, r.Units ?? [], r.NewBarcodes ?? []), ct);
            return await DetailAsync(id, app, ct);
        }).Require(Permission.ManageProducts);
        products.MapPut("/{id:guid}/prices", async (Guid id, ProductPricesRequest r, IDispatcher app, CancellationToken ct) =>
            new { changed = await app.SendAsync(new SetProductPricesCommand(id, r.Prices ?? [], r.Reason), ct) }).Require(Permission.ChangePrices);

        var bulk = api.MapGroup("/bulk-price-changes").Require(Permission.ChangePrices);
        bulk.MapPost("/preview", (BulkPriceChangeQuery query, IDispatcher app, CancellationToken ct) => app.QueryAsync(query with { Tiers = query.Tiers ?? [] }, ct));
        bulk.MapPost("/", async (ApplyBulkPriceChangeCommand command, IDispatcher app, CancellationToken ct) =>
            new { changed = await app.SendAsync(command with { Rows = command.Rows ?? [] }, ct) });

        var catalog = api.MapGroup("").Require(Permission.ManageProducts, Permission.ChangePrices, Permission.ViewReports, Permission.AdjustStock);
        catalog.MapGet("/catalog", async (IDispatcher app, CancellationToken ct) =>
        {
            var (categories, brands) = await app.QueryAsync(new GetCatalogListsQuery(), ct);
            return new { categories, brands };
        });
        catalog.MapGet("/categories/{id:guid}/products", (Guid id, IDispatcher app, CancellationToken ct) => app.QueryAsync(new GetCategoryProductsQuery(id), ct));
        catalog.MapPost("/categories", async (NameRequest r, IDispatcher app, CancellationToken ct) => new { id = await app.SendAsync(new AddCategoryCommand(Name(r)), ct) });
        catalog.MapPost("/brands", async (NameRequest r, IDispatcher app, CancellationToken ct) => new { id = await app.SendAsync(new AddBrandCommand(Name(r)), ct) });
    }
}
