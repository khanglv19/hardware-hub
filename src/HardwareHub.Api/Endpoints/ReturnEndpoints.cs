using HardwareHub.Api.Security;
using HardwareHub.Application.Abstractions.Messaging;
using HardwareHub.Application.Sales;
using HardwareHub.Contracts;
using HardwareHub.Domain.Identity;

namespace HardwareHub.Api.Endpoints;

internal static class ReturnEndpoints
{
    public static void MapReturns(this IEndpointRouteBuilder api)
    {
        api.MapGet("/returns", async (DateOnly from, DateOnly to, IDispatcher app, CancellationToken ct) =>
                (await app.QueryAsync(new SearchReturnsQuery(from, to), ct)).Where(r => !r.IsSupplier))
            .Require(Permission.ViewInvoices, Permission.ProcessReturns);
        api.MapPost("/returns", (CustomerReturnRequest r, IdempotencyKey key, IDispatcher app, CancellationToken ct) =>
                app.SendAsync(new CreateSalesReturnCommand(r.InvoiceId, r.CustomerId, r.Lines ?? [], r.FreeLines, r.Fee, r.Method, r.Reason, r.Approval, key.Value), ct))
            .Require(Permission.ProcessReturns).AtShopOnly();
    }
}
