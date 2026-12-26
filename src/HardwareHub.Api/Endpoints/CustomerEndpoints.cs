using HardwareHub.Api.Security;
using HardwareHub.Application.Abstractions.Messaging;
using HardwareHub.Application.Abstractions;
using HardwareHub.Application.Partners;
using HardwareHub.Application.Sales;
using HardwareHub.Contracts;
using HardwareHub.Domain.Identity;

namespace HardwareHub.Api.Endpoints;

/// <summary>Khách hàng ở quầy: tìm, xem nợ và hạn mức, thêm nhanh. Đặt hạn mức là việc của quản trị.</summary>
internal static class CustomerEndpoints
{
    public static void MapCustomers(this IEndpointRouteBuilder api)
    {
        var customers = api.MapGroup("/customers").Require(Permission.SellAtCounter, Permission.ProcessReturns, Permission.CollectDebt, Permission.ManageCustomers);
        customers.MapGet("/", (string? search, int? take, IDispatcher app, CancellationToken ct) =>
            app.QueryAsync(new SearchCustomersQuery(search ?? "", Take: take ?? 15), ct));
        customers.MapGet("/{id:guid}", async (Guid id, IDispatcher app, CancellationToken ct) =>
            await app.QueryAsync(new GetCustomerQuery(id), ct) ?? throw new NotFoundException("khách hàng", id));
        customers.MapGet("/{id:guid}/credit", (Guid id, IDispatcher app, CancellationToken ct) => app.QueryAsync(new GetCustomerCreditQuery(id), ct));
        customers.MapGet("/{id:guid}/projects", (Guid id, IDispatcher app, CancellationToken ct) => app.QueryAsync(new GetCustomerProjectsQuery(id), ct));
        customers.MapPost("/", async (QuickAddCustomerRequest r, IDispatcher app, CancellationToken ct) =>
        {
            var id = await app.SendAsync(new QuickAddCustomerCommand(r.Name, r.Phone), ct);
            return Results.Created($"{ApiProtocol.BasePath}/customers/{id}", await app.QueryAsync(new GetCustomerQuery(id), ct));
        });
    }
}
