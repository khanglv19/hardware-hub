using HardwareHub.Api.Security;
using HardwareHub.Application.Abstractions.Messaging;
using HardwareHub.Application.Abstractions;
using HardwareHub.Application.Debts;
using HardwareHub.Contracts;
using HardwareHub.Domain.Identity;

namespace HardwareHub.Api.Endpoints;

/// <summary>Thu nợ khách tại quầy (phiếu thu). Nợ nhà cung cấp không đi qua đây.</summary>
internal static class DebtEndpoints
{
    public static void MapDebts(this IEndpointRouteBuilder api)
    {
        var debts = api.MapGroup("/customer-debts").Require(Permission.CollectDebt);
        debts.MapGet("/", (string? search, bool? onlyWithDebt, IDispatcher app, CancellationToken ct) =>
            app.QueryAsync(new GetDebtorsQuery(Domain.Debts.PartyType.Customer, search, onlyWithDebt ?? true), ct));
        debts.MapGet("/{customerId:guid}/items", (Guid customerId, IDispatcher app, CancellationToken ct) =>
            app.QueryAsync(new GetOpenDebtItemsQuery(Domain.Debts.PartyType.Customer, customerId), ct));

        var receipts = api.MapGroup("/debt-receipts").Require(Permission.CollectDebt);
        receipts.MapPost("/", (CollectDebtRequest r, IdempotencyKey key, IDispatcher app, CancellationToken ct) =>
            app.SendAsync(new CollectCustomerDebtCommand(r.CustomerId, r.Amount, r.Method, null, r.Note, key.Value), ct));
        receipts.MapGet("/{id:guid}", async (Guid id, IDispatcher app, CancellationToken ct) =>
            await app.QueryAsync(new GetDebtPaymentQuery(id), ct) is { PartyType: Domain.Debts.PartyType.Customer } receipt
                ? receipt : throw new NotFoundException("phiếu thu", id));
    }
}
