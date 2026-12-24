using HardwareHub.Domain.Common;
using HardwareHub.Domain.Sales;

namespace HardwareHub.Domain.Tests.Sales;

public class CounterOrderTests
{
    private static readonly DateTime Now = new(2026, 12, 24, 9, 0, 0);
    private static readonly Guid Rebar = Guid.NewGuid();
    private static readonly CounterItem Bar = new(Rebar, Guid.NewGuid(), "Thép cây phi 10", "cây");
    private static readonly CounterItem Kilogram = Bar with { ProductUnitId = Guid.NewGuid(), UnitName = "kg" };
    private static readonly CounterItem Bulb = new(Guid.NewGuid(), Guid.NewGuid(), "Bóng đèn LED 9W", "cái");

    private static CounterOrder NewOrder() => CounterOrder.Start("DQ20261224.0001", Guid.NewGuid(), Now);

    private static List<CounterOrderChanged> TakeLog(CounterOrder order)
    {
        var log = order.DomainEvents.OfType<CounterOrderChanged>().ToList();
        order.ClearDomainEvents();
        return log;
    }

    [Fact]
    public void Scanning_the_same_item_twice_adds_up_and_logs_each_scan()
    {
        var order = NewOrder();
        order.AddItem(Bar, 1);
        order.AddItem(Bar, 2);

        order.Lines.ShouldHaveSingleItem().Quantity.Value.ShouldBe(3);
        var log = TakeLog(order);
        log.Select(e => e.Kind).ShouldBe([CounterActionKind.AddItem, CounterActionKind.AddItem]);
        log[1].QuantityBefore!.Value.Value.ShouldBe(1);
        log[1].QuantityAfter!.Value.Value.ShouldBe(3);
    }

    [Fact]
    public void Quantity_changes_and_line_removal_are_logged_with_old_and_new_quantity()
    {
        var order = NewOrder();
        var line = order.AddItem(Bar, 5);
        TakeLog(order);

        order.ChangeQuantity(line.Id, 2);
        order.ChangeQuantity(line.Id, 2); // không đổi thì không ghi
        order.ChangeQuantity(line.Id, 4);
        order.RemoveLine(line.Id);

        TakeLog(order).Select(e => (e.Kind, e.QuantityBefore!.Value.Value, e.QuantityAfter!.Value.Value)).ShouldBe(
        [
            (CounterActionKind.DecreaseQuantity, 5m, 2m),
            (CounterActionKind.IncreaseQuantity, 2m, 4m),
            (CounterActionKind.RemoveLine, 4m, 0m),
        ]);
    }

    [Fact]
    public void Quantity_must_stay_positive()
    {
        var order = NewOrder();
        var line = order.AddItem(Bar, 1);
        Should.Throw<DomainException>(() => order.ChangeQuantity(line.Id, 0));
        Should.Throw<DomainException>(() => order.AddItem(Bulb, -1));
    }

    [Fact]
    public void Changing_unit_merges_into_an_existing_line_of_that_unit()
    {
        var order = NewOrder();
        order.AddItem(Bar, 1);
        var kilograms = order.AddItem(Kilogram, 2);

        order.ChangeUnit(kilograms.Id, Bar);

        order.Lines.ShouldHaveSingleItem().Quantity.Value.ShouldBe(3);
        Should.Throw<DomainException>(() => order.ChangeUnit(order.Lines[0].Id, Bulb)); // đơn vị của hàng khác
    }

    [Fact]
    public void Clearing_the_cart_or_dropping_a_held_order_logs_all_goods()
    {
        var cart = NewOrder();
        cart.AddItem(Bar, 2);
        cart.AddItem(Bulb, 3);
        TakeLog(cart);
        cart.Discard(Now);
        var cleared = TakeLog(cart).ShouldHaveSingleItem();
        cleared.Kind.ShouldBe(CounterActionKind.ClearOrder);
        cleared.Details.ShouldBe("Thép cây phi 10 2 cây; Bóng đèn LED 9W 3 cái");

        var held = NewOrder();
        held.AddItem(Bulb, 1);
        held.Hold(Now);
        TakeLog(held);
        held.Discard(Now);
        TakeLog(held).ShouldHaveSingleItem().Kind.ShouldBe(CounterActionKind.DiscardHeldOrder);
    }

    [Fact]
    public void A_held_order_must_be_resumed_before_editing_and_a_closed_order_is_final()
    {
        var order = NewOrder();
        Should.Throw<DomainException>(() => order.Hold(Now)); // chưa có hàng
        var line = order.AddItem(Bar, 1);
        order.Hold(Now);
        Should.Throw<DomainException>(() => order.RemoveLine(line.Id));

        order.Resume();
        order.MarkPaid(Guid.NewGuid(), Now);
        Should.Throw<DomainException>(() => order.AddItem(Bar, 1));
        Should.Throw<DomainException>(() => order.Discard(Now));
    }
}
