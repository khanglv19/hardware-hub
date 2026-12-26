using HardwareHub.Api.Security;
using HardwareHub.Application.Abstractions.Messaging;
using HardwareHub.Application.Partners;
using HardwareHub.Contracts;
using HardwareHub.Domain.Identity;

namespace HardwareHub.Api.Endpoints;

internal static class SupplierEndpoints
{
    public static void MapSuppliers(this IEndpointRouteBuilder api)
    {
        var suppliers = api.MapGroup("/suppliers").Require(Permission.ManageSuppliers, Permission.ReceiveGoods);
        suppliers.MapGet("/", (string? search, bool? includeInactive, int? take, IDispatcher app, CancellationToken ct) =>
            app.QueryAsync(new SearchSuppliersQuery(search ?? "", includeInactive ?? false, take ?? 100), ct));
        suppliers.MapPost("/", (SupplierRequest r, IDispatcher app, CancellationToken ct) => SaveAsync(null, r, app, ct));
        suppliers.MapPut("/{id:guid}", (Guid id, SupplierRequest r, IDispatcher app, CancellationToken ct) => SaveAsync(id, r, app, ct));
    }

    private static async Task<object> SaveAsync(Guid? id, SupplierRequest r, IDispatcher app, CancellationToken ct) =>
        new { id = await app.SendAsync(new SaveSupplierCommand(id, r.Code, r.Name, r.Phone, r.Address, r.Note, r.IsActive), ct) };
}
