using HardwareHub.Api.Security;
using HardwareHub.Application.Abstractions.Messaging;
using HardwareHub.Application.Sales;
using HardwareHub.Contracts;
using HardwareHub.Domain.Identity;

namespace HardwareHub.Api.Endpoints;

/// <summary>Giỏ hàng và đơn treo của người đang đăng nhập. Mỗi thao tác trả về cả giỏ đã tính tiền.</summary>
internal static class CartEndpoints
{
    public static void MapCart(this IEndpointRouteBuilder api)
    {
        var cart = api.MapGroup("/cart").Require(Permission.SellAtCounter).AtShopOnly();
        cart.MapGet("/", (IDispatcher app, CancellationToken ct) => app.QueryAsync(new GetCartQuery(), ct));
        cart.MapDelete("/", (IDispatcher app, CancellationToken ct) => app.SendAsync(new ClearCartCommand(), ct));
        cart.MapPost("/items", (AddCartItemRequest r, IDispatcher app, CancellationToken ct) =>
            app.SendAsync(new AddCartItemCommand(r.ProductId, r.ProductUnitId, r.Quantity), ct));
        cart.MapPatch("/items/{lineId:guid}", (Guid lineId, ChangeCartLineRequest r, IDispatcher app, CancellationToken ct) =>
            app.SendAsync(new ChangeCartLineCommand(lineId, r.Quantity, r.ProductUnitId), ct));
        cart.MapDelete("/items/{lineId:guid}", (Guid lineId, IDispatcher app, CancellationToken ct) => app.SendAsync(new RemoveCartLineCommand(lineId), ct));
        cart.MapPut("/customer", (ChangeCartCustomerRequest r, IDispatcher app, CancellationToken ct) =>
            app.SendAsync(new ChangeCartCustomerCommand(r.CustomerId), ct));
        cart.MapPut("/delivery", (SetCartDeliveryRequest r, IDispatcher app, CancellationToken ct) =>
            app.SendAsync(new SetCartDeliveryCommand(r.CustomerProjectId, r.ReceiverName), ct));
        cart.MapPost("/hold", (IDispatcher app, CancellationToken ct) => app.SendAsync(new HoldCartCommand(), ct));
        cart.MapPost("/checkout", (CheckoutRequest r, IdempotencyKey key, IDispatcher app, CancellationToken ct) =>
            app.SendAsync(new CheckoutOrderCommand(r.ExpectedTotal, r.Payments, r.Approval, key.Value), ct));

        var held = api.MapGroup("/held-orders").Require(Permission.SellAtCounter).AtShopOnly();
        held.MapGet("/", (IDispatcher app, CancellationToken ct) => app.QueryAsync(new GetHeldOrdersQuery(), ct));
        held.MapPost("/{orderId:guid}/resume", (Guid orderId, IDispatcher app, CancellationToken ct) => app.SendAsync(new ResumeHeldOrderCommand(orderId), ct));
        held.MapDelete("/{orderId:guid}", async (Guid orderId, IDispatcher app, CancellationToken ct) =>
        {
            await app.SendAsync(new DiscardHeldOrderCommand(orderId), ct);
            return Results.NoContent();
        });
    }
}
