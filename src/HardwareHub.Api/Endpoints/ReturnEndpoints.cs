using HardwareHub.Api.Security;
using HardwareHub.Application.Abstractions.Messaging;
using HardwareHub.Application.Sales;
using HardwareHub.Contracts;
using HardwareHub.Domain.Identity;

namespace HardwareHub.Api.Endpoints;

internal static class ReturnEndpoints
{
    public static void MapReturns(this IEndpointRouteBuilder api) =>
        api.MapPost("/returns", (CustomerReturnRequest r, IdempotencyKey key, IDispatcher app, CancellationToken ct) =>
                app.SendAsync(new CreateSalesReturnCommand(r.InvoiceId, r.CustomerId, r.Lines ?? [], r.FreeLines, r.Fee, r.Method, r.Reason, r.Approval, key.Value), ct))
            .Require(Permission.ProcessReturns);
}
