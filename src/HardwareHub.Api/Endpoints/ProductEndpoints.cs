using HardwareHub.Api.Security;
using HardwareHub.Application.Abstractions.Messaging;
using HardwareHub.Application.Abstractions;
using HardwareHub.Application.Catalog;
using HardwareHub.Application.Sales;
using HardwareHub.Contracts;
using HardwareHub.Domain.Identity;

namespace HardwareHub.Api.Endpoints;

/// <summary>Tìm hàng và xem giá. Tra cứu giá đi qua đây nên không ghi gì vào giỏ hàng.</summary>
internal static class ProductEndpoints
{
    public static void MapProducts(this IEndpointRouteBuilder api)
    {
        var products = api.MapGroup("/products");
        products.MapGet("/", (string search, int? take, IDispatcher app, CancellationToken ct) => app.QueryAsync(new SearchProductsQuery(search, take ?? 15), ct));
        products.MapGet("/scan", async (string code, Guid? customerId, IDispatcher app, CancellationToken ct) =>
        {
            var match = await app.QueryAsync(new FindProductByScanQuery(code), ct) ?? throw new NotFoundException("hàng có mã", code);
            var prices = await app.QueryAsync(new GetSalePricesQuery(customerId, match.Product.Units.Select(u => u.Id).ToList()), ct);
            return new ProductPrices(match.Product, match.UnitId, prices);
        });
    }
}
