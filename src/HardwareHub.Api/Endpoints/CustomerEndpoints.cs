using HardwareHub.Api.Security;
using HardwareHub.Application.Abstractions.Messaging;
using HardwareHub.Application.Abstractions;
using HardwareHub.Application.Partners;
using HardwareHub.Application.Sales;
using HardwareHub.Contracts;
using HardwareHub.Domain.Identity;

namespace HardwareHub.Api.Endpoints;

/// <summary>Quầy: tìm khách, xem nợ và hạn mức, thêm nhanh. Web: thêm, sửa, đặt nhóm giá và hạn mức nợ.</summary>
internal static class CustomerEndpoints
{
    public static void MapCustomers(this IEndpointRouteBuilder api)
    {
        var customers = api.MapGroup("/customers").Require(Permission.SellAtCounter, Permission.ProcessReturns, Permission.CollectDebt, Permission.ManageCustomers);
        customers.MapGet("/", (string? search, bool? includeInactive, int? take, IDispatcher app, CancellationToken ct) =>
            app.QueryAsync(new SearchCustomersQuery(search ?? "", includeInactive ?? false, take ?? 15), ct));
        customers.MapGet("/{id:guid}", async (Guid id, IDispatcher app, CancellationToken ct) =>
            await app.QueryAsync(new GetCustomerQuery(id), ct) ?? throw new NotFoundException("khách hàng", id));
        customers.MapGet("/{id:guid}/credit", (Guid id, IDispatcher app, CancellationToken ct) => app.QueryAsync(new GetCustomerCreditQuery(id), ct));
        customers.MapGet("/{id:guid}/projects", (Guid id, IDispatcher app, CancellationToken ct) => app.QueryAsync(new GetCustomerProjectsQuery(id), ct));
        customers.MapPost("/quick", async (QuickAddCustomerRequest r, IDispatcher app, CancellationToken ct) =>
        {
            var id = await app.SendAsync(new QuickAddCustomerCommand(r.Name, r.Phone), ct);
            return Results.Created($"{ApiProtocol.BasePath}/customers/{id}", await app.QueryAsync(new GetCustomerQuery(id), ct));
        }).AtShopOnly();

        customers.MapPost("/", (CustomerRequest r, IDispatcher app, CancellationToken ct) => SaveAsync(null, r, app, ct)).Require(Permission.ManageCustomers);
        customers.MapPut("/{id:guid}", (Guid id, CustomerRequest r, IDispatcher app, CancellationToken ct) => SaveAsync(id, r, app, ct)).Require(Permission.ManageCustomers);
        customers.MapPost("/{id:guid}/projects", async (Guid id, CustomerProjectRequest r, IDispatcher app, CancellationToken ct) =>
            new { id = await app.SendAsync(new AddCustomerProjectCommand(id, r.Name, r.Address), ct) }).Require(Permission.ManageCustomers);
    }

    private static async Task<object> SaveAsync(Guid? id, CustomerRequest r, IDispatcher app, CancellationToken ct) =>
        new { id = await app.SendAsync(new SaveCustomerCommand(id, r.Code, r.Name, r.Phone, r.Address, r.Tier, r.CreditLimit, r.MaxDebtDays, r.Note, r.IsActive), ct) };
}
