using HardwareHub.Application.Abstractions;
using HardwareHub.Application.Abstractions.Messaging;
using HardwareHub.Application.Abstractions.Persistence;
using HardwareHub.Application.Abstractions.Services;
using HardwareHub.Application.Behaviors;
using HardwareHub.Domain.Common;
using HardwareHub.Domain.Identity;
using HardwareHub.Domain.Pricing;
using HardwareHub.Domain.Sales;

namespace HardwareHub.Application.Sales;

// ---------- Dữ liệu trả về ----------

public sealed record CartUnitDto(Guid Id, string Name, decimal Factor, bool IsBase);

/// <param name="Problem">Lý do dòng này chưa bán được (chưa có giá, ngưng kinh doanh); null = bán được.</param>
public sealed record CartLineDto(Guid Id, Guid ProductId, string ProductCode, string ProductName, string BaseUnit,
    IReadOnlyList<CartUnitDto> Units, Guid ProductUnitId, decimal Quantity,
    long UnitPrice, long RegularPrice, PriceSource Source, string? PromotionName, long Amount, string? Problem);

/// <param name="Rounding">Phần làm tròn đã cộng vào tổng: âm là khách trả ít hơn, dương là trả nhiều hơn.</param>
public sealed record CartDto(Guid? OrderId, string? Number, DateTime? HeldAt,
    Guid? CustomerId, string CustomerName, Guid? CustomerProjectId, string? ReceiverName,
    IReadOnlyList<CartLineDto> Lines, long Subtotal, long Rounding, long Total)
{
    public static readonly CartDto Empty = new(null, null, null, null, "Khách lẻ", null, null, [], 0, 0, 0);
}

internal static class CartMapping
{
    public static async Task<CartDto> ToCartAsync(this OrderPricer pricer, CounterOrder? order, CancellationToken ct)
    {
        if (order is null) return CartDto.Empty;
        var (customer, lines, draft) = await pricer.PriceAsync(order, ct);
        return new CartDto(order.Id, order.Number, order.HeldAt, customer.IsWalkIn ? null : customer.Id, customer.Name,
            order.CustomerProjectId, order.ReceiverName, lines.Select(Map).ToList(),
            draft.Subtotal.Amount, -draft.RoundingDiscount.Amount, draft.Total.Amount);
    }

    private static CartLineDto Map(PricedLine l)
    {
        var price = l.CanSell ? l.Price : null;
        return new CartLineDto(l.Line.Id, l.Product.Id, l.Product.Code, l.Product.Name, l.Product.Units.Single(u => u.IsBase).Name,
            l.Product.Units.Select(u => new CartUnitDto(u.Id, u.Name, u.Factor, u.IsBase)).ToList(), l.Unit.Id, l.Line.Quantity.Value,
            price?.Price ?? 0, price?.RegularPrice ?? 0, price?.Source ?? PriceSource.Retail, price?.PromotionName,
            Money.FromDecimal((price?.Price ?? 0) * l.Line.Quantity.Value).Amount,
            l.Product.IsDiscontinued ? "đã ngưng kinh doanh" : l.Price is null ? "chưa có giá bán" : null);
    }
}

// ---------- Đọc ----------

/// <summary>Giỏ hàng đang mở của người đang đăng nhập (trống nếu chưa có).</summary>
public sealed record GetCartQuery : IQuery<CartDto>;

internal sealed class GetCartHandler(ICounterOrderRepository orders, OrderPricer pricer, ICurrentUser user) : IQueryHandler<GetCartQuery, CartDto>
{
    public async Task<CartDto> HandleAsync(GetCartQuery query, CancellationToken ct) =>
        await pricer.ToCartAsync((await orders.GetOpenAsync(user.UserId, ct)).FirstOrDefault(o => o.Status == CounterOrderStatus.Active), ct);
}

public sealed record GetHeldOrdersQuery : IQuery<IReadOnlyList<CartDto>>;

internal sealed class GetHeldOrdersHandler(ICounterOrderRepository orders, OrderPricer pricer, ICurrentUser user)
    : IQueryHandler<GetHeldOrdersQuery, IReadOnlyList<CartDto>>
{
    public async Task<IReadOnlyList<CartDto>> HandleAsync(GetHeldOrdersQuery query, CancellationToken ct)
    {
        var result = new List<CartDto>();
        foreach (var order in (await orders.GetOpenAsync(user.UserId, ct)).Where(o => o.Status == CounterOrderStatus.Held).OrderBy(o => o.HeldAt))
            result.Add(await pricer.ToCartAsync(order, ct));
        return result;
    }
}

// ---------- Thao tác trên giỏ ----------

/// <summary>
/// Thao tác trên giỏ hàng. Không ghi vào nhật ký thao tác chung vì đã có nhật ký tại quầy chi tiết hơn
/// (<see cref="CounterAction"/>), ghi trong cùng transaction qua sự kiện <see cref="CounterOrderChanged"/>.
/// </summary>
public abstract record CartCommand<TResult> : ICommand<TResult>, IRequirePermission, ISkipAudit
{
    public Permission RequiredPermission => Permission.SellAtCounter;
}

/// <summary>Quét hoặc chọn hàng: vào giỏ và ghi nhật ký ngay, kể cả khi sau đó không thanh toán.</summary>
public sealed record AddCartItemCommand(Guid ProductId, Guid ProductUnitId, decimal Quantity) : CartCommand<CartDto>;

/// <summary>Đổi số lượng và/hoặc đơn vị của một dòng.</summary>
public sealed record ChangeCartLineCommand(Guid LineId, decimal? Quantity, Guid? ProductUnitId) : CartCommand<CartDto>;

public sealed record RemoveCartLineCommand(Guid LineId) : CartCommand<CartDto>;

/// <param name="CustomerId">null = khách lẻ.</param>
public sealed record ChangeCartCustomerCommand(Guid? CustomerId) : CartCommand<CartDto>;

public sealed record SetCartDeliveryCommand(Guid? CustomerProjectId, string? ReceiverName) : CartCommand<CartDto>;

/// <summary>Xóa cả giỏ.</summary>
public sealed record ClearCartCommand : CartCommand<CartDto>;

public sealed record HoldCartCommand : CartCommand<CartDto>;

/// <summary>Mở lại đơn treo; giỏ đang có hàng thì tự treo giỏ đó trước.</summary>
public sealed record ResumeHeldOrderCommand(Guid OrderId) : CartCommand<CartDto>;

/// <summary>Bỏ hẳn một đơn treo.</summary>
public sealed record DiscardHeldOrderCommand(Guid OrderId) : CartCommand<Unit>;

/// <summary>Lấy giỏ của thu ngân (mở đơn mới khi cần) và tra hàng cho các thao tác trên giỏ.</summary>
internal sealed class CartSession(
    ICounterOrderRepository orders,
    IProductRepository products,
    IDocumentNumberGenerator numbers,
    ICurrentUser user,
    IClock clock)
{
    public Task<CounterOrder?> FindAsync(CancellationToken ct) => orders.GetActiveAsync(user.UserId, ct);

    public async Task<CounterOrder> GetAsync(CancellationToken ct) =>
        await FindAsync(ct) ?? throw new DomainException("Giỏ hàng đang trống.");

    public async Task<CounterOrder> GetOrStartAsync(CancellationToken ct)
    {
        if (await FindAsync(ct) is { } open) return open;
        var order = CounterOrder.Start(await numbers.NextAsync(DocumentType.CounterOrder, clock.Now, ct), user.UserId, clock.Now);
        orders.Add(order);
        return order;
    }

    public async Task<CounterItem> GetItemAsync(Guid productId, Guid unitId, CancellationToken ct)
    {
        var product = (await products.GetManyAsync([productId], ct)).SingleOrDefault() ?? throw new NotFoundException("mặt hàng", productId);
        if (product.IsDiscontinued) throw new DomainException($"{product.Name} đã ngưng kinh doanh.");
        var unit = product.GetUnit(unitId);
        return new CounterItem(product.Id, unit.Id, product.Name, unit.Name);
    }

    public async Task<CounterOrder> GetHeldAsync(Guid orderId, CancellationToken ct)
    {
        var order = await orders.FindAsync(orderId, ct);
        if (order is null || order.CashierId != user.UserId) throw new NotFoundException("đơn treo", orderId);
        return order;
    }
}

internal sealed class AddCartItemHandler(CartSession cart, OrderPricer pricer) : ICommandHandler<AddCartItemCommand, CartDto>
{
    public async Task<CartDto> HandleAsync(AddCartItemCommand cmd, CancellationToken ct)
    {
        var item = await cart.GetItemAsync(cmd.ProductId, cmd.ProductUnitId, ct);
        var order = await cart.GetOrStartAsync(ct);
        order.AddItem(item, cmd.Quantity);
        return await pricer.ToCartAsync(order, ct);
    }
}

internal sealed class ChangeCartLineHandler(CartSession cart, OrderPricer pricer) : ICommandHandler<ChangeCartLineCommand, CartDto>
{
    public async Task<CartDto> HandleAsync(ChangeCartLineCommand cmd, CancellationToken ct)
    {
        var order = await cart.GetAsync(ct);
        if (cmd.Quantity is { } quantity) order.ChangeQuantity(cmd.LineId, quantity);
        if (cmd.ProductUnitId is { } unitId)
        {
            var line = order.Lines.SingleOrDefault(l => l.Id == cmd.LineId) ?? throw new DomainException("Dòng hàng không còn trong giỏ.");
            order.ChangeUnit(line.Id, await cart.GetItemAsync(line.ProductId, unitId, ct));
        }
        return await pricer.ToCartAsync(order, ct);
    }
}

internal sealed class RemoveCartLineHandler(CartSession cart, OrderPricer pricer) : ICommandHandler<RemoveCartLineCommand, CartDto>
{
    public async Task<CartDto> HandleAsync(RemoveCartLineCommand cmd, CancellationToken ct)
    {
        var order = await cart.GetAsync(ct);
        order.RemoveLine(cmd.LineId);
        return await pricer.ToCartAsync(order, ct);
    }
}

internal sealed class ChangeCartCustomerHandler(CartSession cart, OrderPricer pricer, ICustomerRepository customers)
    : ICommandHandler<ChangeCartCustomerCommand, CartDto>
{
    public async Task<CartDto> HandleAsync(ChangeCartCustomerCommand cmd, CancellationToken ct)
    {
        var walkIn = await customers.GetWalkInAsync(ct);
        var customerId = cmd.CustomerId == walkIn.Id ? null : cmd.CustomerId;
        var order = await cart.FindAsync(ct);
        if (customerId is null && order?.CustomerId is null) return await pricer.ToCartAsync(order, ct);

        order ??= await cart.GetOrStartAsync(ct);
        order.ChangeCustomer(customerId, await NameAsync(order.CustomerId), await NameAsync(customerId));
        return await pricer.ToCartAsync(order, ct);

        async Task<string> NameAsync(Guid? id) => id is { } value
            ? (await customers.FindAsync(value, ct) ?? throw new NotFoundException("khách hàng", value)) is var c ? $"{c.Name} ({c.Code})" : ""
            : walkIn.Name;
    }
}

internal sealed class SetCartDeliveryHandler(CartSession cart, OrderPricer pricer) : ICommandHandler<SetCartDeliveryCommand, CartDto>
{
    public async Task<CartDto> HandleAsync(SetCartDeliveryCommand cmd, CancellationToken ct)
    {
        var order = await cart.GetAsync(ct);
        order.SetDelivery(cmd.CustomerProjectId, cmd.ReceiverName);
        return await pricer.ToCartAsync(order, ct);
    }
}

internal sealed class ClearCartHandler(CartSession cart, IClock clock) : ICommandHandler<ClearCartCommand, CartDto>
{
    public async Task<CartDto> HandleAsync(ClearCartCommand cmd, CancellationToken ct)
    {
        if (await cart.FindAsync(ct) is { } order) order.Discard(clock.Now);
        return CartDto.Empty;
    }
}

internal sealed class HoldCartHandler(CartSession cart, IClock clock) : ICommandHandler<HoldCartCommand, CartDto>
{
    public async Task<CartDto> HandleAsync(HoldCartCommand cmd, CancellationToken ct)
    {
        (await cart.GetAsync(ct)).Hold(clock.Now);
        return CartDto.Empty;
    }
}

internal sealed class ResumeHeldOrderHandler(CartSession cart, OrderPricer pricer, IClock clock) : ICommandHandler<ResumeHeldOrderCommand, CartDto>
{
    public async Task<CartDto> HandleAsync(ResumeHeldOrderCommand cmd, CancellationToken ct)
    {
        if (await cart.FindAsync(ct) is { } current)
        {
            if (current.Lines.Count > 0) current.Hold(clock.Now);
            else current.Discard(clock.Now); // mới chọn khách, chưa có hàng
        }
        var order = await cart.GetHeldAsync(cmd.OrderId, ct);
        order.Resume();
        return await pricer.ToCartAsync(order, ct);
    }
}

internal sealed class DiscardHeldOrderHandler(CartSession cart, IClock clock) : ICommandHandler<DiscardHeldOrderCommand, Unit>
{
    public async Task<Unit> HandleAsync(DiscardHeldOrderCommand cmd, CancellationToken ct)
    {
        var order = await cart.GetHeldAsync(cmd.OrderId, ct);
        if (order.Status != CounterOrderStatus.Held) throw new DomainException("Đơn này không ở trạng thái treo.");
        order.Discard(clock.Now);
        return Unit.Value;
    }
}

/// <summary>Ghi nhật ký tại quầy cho mọi thay đổi trên đơn, cùng transaction với thay đổi đó.</summary>
internal sealed class LogCounterAction(ICounterOrderRepository orders, IShiftRepository shifts, ICurrentUser user, IClock clock)
    : IDomainEventHandler<CounterOrderChanged>
{
    public async Task HandleAsync(CounterOrderChanged e, CancellationToken ct) =>
        orders.AddAction(CounterAction.FromOrder(e, user.UserId, user.DisplayName, await shifts.GetOpenShiftIdAsync(user.UserId, ct), clock.Now));
}
