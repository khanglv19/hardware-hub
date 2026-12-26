using HardwareHub.Api.Security;
using HardwareHub.Application.Abstractions.Messaging;
using HardwareHub.Application.Pricing;
using HardwareHub.Contracts;
using HardwareHub.Domain.Identity;

namespace HardwareHub.Api.Endpoints;

/// <summary>Khuyến mãi do quản trị đặt; quầy tự áp dụng khi tính tiền.</summary>
internal static class PromotionEndpoints
{
    public static void MapPromotions(this IEndpointRouteBuilder api)
    {
        var promotions = api.MapGroup("/promotions").Require(Permission.ChangePrices);
        promotions.MapGet("/", (IDispatcher app, CancellationToken ct) => app.QueryAsync(new ListPromotionsQuery(), ct));
        promotions.MapPost("/", (PromotionRequest r, IDispatcher app, CancellationToken ct) => SaveAsync(null, r, app, ct));
        promotions.MapPut("/{id:guid}", (Guid id, PromotionRequest r, IDispatcher app, CancellationToken ct) => SaveAsync(id, r, app, ct));
    }

    private static async Task<object> SaveAsync(Guid? id, PromotionRequest r, IDispatcher app, CancellationToken ct) =>
        new { id = await app.SendAsync(new SavePromotionCommand(id, r.Name, r.StartDate, r.EndDate, r.Kind, r.Value, r.IsActive, r.ProductIds ?? []), ct) };
}
