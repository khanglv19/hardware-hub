using HardwareHub.Api.Security;
using HardwareHub.Application.Abstractions.Messaging;
using HardwareHub.Application.Abstractions;
using HardwareHub.Application.Documents;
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

        // Web không gửi thẳng ra máy in được: mở PDF rồi in từ trình duyệt. Cũng tính là một lần in
        invoices.MapPost("/{id:guid}/pdf", async (Guid id, PaperSize? paper, IDispatcher app, IDocumentRenderer renderer, CancellationToken ct) =>
        {
            var (invoice, copy) = await app.SendAsync(new PrintInvoiceCommand(id), ct);
            return await renderer.PdfAsync(app, new InvoicePrint(invoice, copy), paper ?? PaperSize.A5, $"hoa-don-{invoice.Number}", ct);
        }).Require(Permission.ViewInvoices);
        invoices.MapPost("/{id:guid}/cancel", async (Guid id, CancelInvoiceRequest r, IdempotencyKey key, IDispatcher app, CancellationToken ct) =>
        {
            var invoice = await app.QueryAsync(new GetInvoiceQuery(id), ct) ?? throw new NotFoundException("hóa đơn", id);
            if (invoice.Paid > 0 && r.RefundFrom is null) throw new ValidationException(["Chọn tiền hoàn cho khách lấy từ két của ca nào hay từ nguồn khác."]);
            await app.SendAsync(new CancelInvoiceCommand(id, r.Reason, null, r.RefundFrom, r.RefundShiftId, key.Value), ct);
            return await app.QueryAsync(new GetInvoiceQuery(id), ct);
        }).Require(Permission.CancelCompletedInvoice);
        api.MapGet("/shifts/open", (IDispatcher app, CancellationToken ct) => app.QueryAsync(new ListOpenShiftsQuery(), ct))
            .Require(Permission.CancelCompletedInvoice, Permission.ReceiveGoods);
    }
}
