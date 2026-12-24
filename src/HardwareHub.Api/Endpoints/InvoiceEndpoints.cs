using HardwareHub.Api.Security;
using HardwareHub.Application.Abstractions.Messaging;
using HardwareHub.Application.Abstractions;
using HardwareHub.Application.Sales;
using HardwareHub.Contracts;
using HardwareHub.Domain.Identity;

namespace HardwareHub.Api.Endpoints;

internal static class InvoiceEndpoints
{
    public static void MapInvoices(this IEndpointRouteBuilder api)
    {
        var invoices = api.MapGroup("/invoices");
        invoices.MapGet("/", (DateOnly from, DateOnly to, string? number, Guid? customerId, int? take, IDispatcher app, CancellationToken ct) =>
                app.QueryAsync(new SearchInvoicesQuery(from, to, customerId, number, Math.Clamp(take ?? 50, 1, 500)), ct))
            .Require(Permission.ViewInvoices, Permission.ProcessReturns);
        invoices.MapGet("/{id:guid}", async (Guid id, IDispatcher app, CancellationToken ct) =>
                await app.QueryAsync(new GetInvoiceQuery(id), ct) ?? throw new NotFoundException("hóa đơn", id))
            .Require(Permission.ViewInvoices, Permission.ProcessReturns);
        invoices.MapGet("/{id:guid}/returnable", (Guid id, IDispatcher app, CancellationToken ct) => app.QueryAsync(new GetReturnableInvoiceQuery(id), ct))
            .Require(Permission.ProcessReturns);
        // Mỗi lần gọi là một lần in, từ lần thứ hai là "Bản in lại" và có trong nhật ký
        invoices.MapPost("/{id:guid}/print", (Guid id, IDispatcher app, CancellationToken ct) => app.SendAsync(new PrintInvoiceCommand(id), ct));
    }
}
