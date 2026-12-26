using HardwareHub.Api.Security;
using HardwareHub.Application.Abstractions.Messaging;
using HardwareHub.Application.Abstractions;
using HardwareHub.Application.Debts;
using HardwareHub.Application.Documents;
using HardwareHub.Contracts;
using HardwareHub.Domain.Debts;
using HardwareHub.Domain.Identity;

namespace HardwareHub.Api.Endpoints;

/// <summary>Quầy thu nợ khách (phiếu thu). Web xem công nợ hai chiều, in đối chiếu, xóa nợ lẻ và trả nợ nhà cung cấp (phiếu chi).</summary>
internal static class DebtEndpoints
{
    public static void MapDebts(this IEndpointRouteBuilder api)
    {
        var customers = api.MapGroup("/customer-debts").Require(Permission.CollectDebt);
        MapReads(customers, PartyType.Customer);
        customers.MapPost("/{id:guid}/write-offs", async (Guid id, WriteOffRequest r, IdempotencyKey key, IDispatcher app, CancellationToken ct) =>
            new { number = await app.SendAsync(new WriteOffCustomerDebtCommand(id, r.Amount, r.Reason, key.Value), ct) });

        var receipts = api.MapGroup("/debt-receipts").Require(Permission.CollectDebt).AtShopOnly(); // tiền vào két
        receipts.MapPost("/", (CollectDebtRequest r, IdempotencyKey key, IDispatcher app, CancellationToken ct) =>
            app.SendAsync(new CollectCustomerDebtCommand(r.CustomerId, r.Amount, r.Method, null, r.Note, key.Value), ct));
        receipts.MapGet("/{id:guid}", (Guid id, IDispatcher app, CancellationToken ct) => GetPaymentAsync(id, PartyType.Customer, app, ct));

        var suppliers = api.MapGroup("/supplier-debts").Require(Permission.ReceiveGoods);
        MapReads(suppliers, PartyType.Supplier);
        suppliers.MapPost("/{id:guid}/payments", (Guid id, PaySupplierRequest r, IdempotencyKey key, IDispatcher app, CancellationToken ct) =>
            app.SendAsync(new PaySupplierCommand(id, r.Amount, r.Method, null, r.Note, r.PaidFrom, r.ShiftId, key.Value), ct));
        api.MapGet("/supplier-payments/{id:guid}/pdf", async (Guid id, IDispatcher app, IDocumentRenderer renderer, CancellationToken ct) =>
        {
            var payment = await GetPaymentAsync(id, PartyType.Supplier, app, ct);
            return await renderer.PdfAsync(app, new DebtPaymentPrint(payment), PaperSize.A5, $"phieu-chi-{payment.Number}", ct);
        }).Require(Permission.ReceiveGoods);
    }

    private static void MapReads(IEndpointRouteBuilder debts, PartyType party)
    {
        debts.MapGet("/", (string? search, bool? onlyWithDebt, IDispatcher app, CancellationToken ct) =>
            app.QueryAsync(new GetDebtorsQuery(party, search, onlyWithDebt ?? true), ct));
        debts.MapGet("/{id:guid}/items", (Guid id, IDispatcher app, CancellationToken ct) => app.QueryAsync(new GetOpenDebtItemsQuery(party, id), ct));
        debts.MapGet("/{id:guid}/statement", (Guid id, DateOnly from, DateOnly to, IDispatcher app, CancellationToken ct) =>
            app.QueryAsync(new GetDebtStatementQuery(party, id, from, to), ct));
        debts.MapGet("/{id:guid}/statement/pdf", async (Guid id, DateOnly from, DateOnly to, IDispatcher app, IDocumentRenderer renderer, CancellationToken ct) =>
        {
            var statement = await app.QueryAsync(new GetDebtStatementQuery(party, id, from, to), ct);
            return await renderer.PdfAsync(app, new DebtStatementPrint(statement), PaperSize.A4, $"doi-chieu-{statement.PartyCode}-{to:yyyyMMdd}", ct);
        });
    }

    private static async Task<DebtPaymentDto> GetPaymentAsync(Guid id, PartyType party, IDispatcher app, CancellationToken ct) =>
        await app.QueryAsync(new GetDebtPaymentQuery(id), ct) is { } payment && payment.PartyType == party
            ? payment : throw new NotFoundException(party == PartyType.Customer ? "phiếu thu" : "phiếu chi", id);
}
