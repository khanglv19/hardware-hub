using HardwareHub.Api.Security;
using HardwareHub.Application.Abstractions;
using HardwareHub.Application.Abstractions.Messaging;
using HardwareHub.Application.Documents;
using HardwareHub.Application.Purchasing;
using HardwareHub.Application.Sales;
using HardwareHub.Contracts;
using HardwareHub.Domain.Identity;

namespace HardwareHub.Api.Endpoints;

/// <summary>Nhập hàng và trả hàng nhà cung cấp. Tiền mặt trả hoặc nhận phải nói rõ có qua két của ca nào không.</summary>
internal static class PurchaseEndpoints
{
    public static void MapPurchases(this IEndpointRouteBuilder api)
    {
        var purchases = api.MapGroup("/purchases").Require(Permission.ReceiveGoods);
        purchases.MapGet("/", (DateOnly from, DateOnly to, Guid? supplierId, IDispatcher app, CancellationToken ct) =>
            app.QueryAsync(new SearchPurchasesQuery(from, to, supplierId), ct));
        purchases.MapGet("/{id:guid}", (Guid id, IDispatcher app, CancellationToken ct) => GetAsync(id, app, ct));
        purchases.MapGet("/{id:guid}/pdf", async (Guid id, IDispatcher app, IDocumentRenderer renderer, CancellationToken ct) =>
        {
            var receipt = await GetAsync(id, app, ct);
            return await renderer.PdfAsync(app, new PurchasePrint(receipt), PaperSize.A4, $"phieu-nhap-{receipt.Number}", ct);
        });
        purchases.MapPost("/", (ReceiveGoodsRequest r, IdempotencyKey key, IDispatcher app, CancellationToken ct) =>
            app.SendAsync(new ReceiveGoodsCommand(r.SupplierId, r.Lines ?? [], r.FreightCost, r.PaidAmount, r.PaidAmount > 0 ? r.Method : null,
                r.SupplierReference, null, r.PaidFrom, r.ShiftId, key.Value), ct));
        // Giá nhập gần nhất của một đơn vị hàng, để điền sẵn khi lập phiếu
        api.MapGet("/product-units/{id:guid}/last-cost", async (Guid id, IDispatcher app, CancellationToken ct) =>
            new { cost = await app.QueryAsync(new GetLastPurchaseCostQuery(id), ct) }).Require(Permission.ReceiveGoods);

        var returns = api.MapGroup("/supplier-returns").Require(Permission.ReceiveGoods);
        returns.MapGet("/", async (DateOnly from, DateOnly to, IDispatcher app, CancellationToken ct) =>
            (await app.QueryAsync(new SearchReturnsQuery(from, to), ct)).Where(r => r.IsSupplier));
        returns.MapPost("/", (SupplierReturnRequest r, IdempotencyKey key, IDispatcher app, CancellationToken ct) =>
            app.SendAsync(new CreatePurchaseReturnCommand(r.SupplierId, null, r.Lines ?? [], r.Method, r.Reason, r.ReceivedInto, r.ShiftId, key.Value), ct));
    }

    private static async Task<PurchaseDetailDto> GetAsync(Guid id, IDispatcher app, CancellationToken ct) =>
        await app.QueryAsync(new GetPurchaseQuery(id), ct) ?? throw new NotFoundException("phiếu nhập", id);
}
