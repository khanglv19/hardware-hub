using HardwareHub.Api.Security;
using HardwareHub.Application.Abstractions.Messaging;
using HardwareHub.Application.Documents;
using HardwareHub.Application.Inventory;
using HardwareHub.Contracts;
using HardwareHub.Domain.Identity;

namespace HardwareHub.Api.Endpoints;

/// <summary>Kiểm kho: chụp số tồn, nhập số đếm, duyệt chênh lệch.</summary>
internal static class StockCountEndpoints
{
    public static void MapStockCounts(this IEndpointRouteBuilder api)
    {
        var counts = api.MapGroup("/stock-counts").Require(Permission.AdjustStock);
        counts.MapGet("/", (IDispatcher app, CancellationToken ct) => app.QueryAsync(new ListStockCountsQuery(), ct));
        counts.MapGet("/{id:guid}", (Guid id, IDispatcher app, CancellationToken ct) => app.QueryAsync(new GetStockCountQuery(id), ct));
        // blank = phiếu đếm để trống, không in số tồn để người đếm không bị ảnh hưởng
        counts.MapGet("/{id:guid}/pdf", async (Guid id, bool? blank, IDispatcher app, IDocumentRenderer renderer, CancellationToken ct) =>
        {
            var count = await app.QueryAsync(new GetStockCountQuery(id), ct);
            return await renderer.PdfAsync(app, new StockCountPrint(count, !(blank ?? false)), PaperSize.A4, $"kiem-kho-{count.Number}", ct);
        });
        counts.MapPost("/", async (StartStockCountRequest r, IDispatcher app, CancellationToken ct) =>
        {
            var id = await app.SendAsync(new StartStockCountCommand(r.Scope, r.CategoryId, r.Search, r.OnlyInStock), ct);
            return Results.Created($"{ApiProtocol.BasePath}/stock-counts/{id}", await app.QueryAsync(new GetStockCountQuery(id), ct));
        });
        counts.MapPut("/{id:guid}/counts", async (Guid id, StockCountEntriesRequest r, IDispatcher app, CancellationToken ct) =>
        {
            await app.SendAsync(new RecordStockCountsCommand(id, r.Entries ?? []), ct);
            return await app.QueryAsync(new GetStockCountQuery(id), ct);
        });
        counts.MapPost("/{id:guid}/approve", async (Guid id, ApproveStockCountRequest r, IDispatcher app, CancellationToken ct) =>
        {
            await app.SendAsync(new ApproveStockCountCommand(id, r.Note), ct);
            return await app.QueryAsync(new GetStockCountQuery(id), ct);
        }).Require(Permission.ApproveStockCount);
        counts.MapPost("/{id:guid}/cancel", async (Guid id, IDispatcher app, CancellationToken ct) =>
        {
            await app.SendAsync(new CancelStockCountCommand(id), ct);
            return await app.QueryAsync(new GetStockCountQuery(id), ct);
        });
    }
}
