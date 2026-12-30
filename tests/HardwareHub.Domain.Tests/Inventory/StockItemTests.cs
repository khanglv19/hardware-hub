using HardwareHub.Domain.Common;
using HardwareHub.Domain.Inventory;

namespace HardwareHub.Domain.Tests.Inventory;

public class StockItemTests
{
    private static readonly DateTime Now = new(2026, 12, 17);

    [Fact]
    public void Weighted_average_cost_on_receipt()
    {
        var stock = StockItem.For(Guid.NewGuid());
        stock.Receive(1000, 14_000, StockMovementType.Purchase, Now);
        stock.Receive(500, 15_500, StockMovementType.Purchase, Now);

        stock.OnHand.Value.ShouldBe(1500m);
        stock.AverageCost.ShouldBe(14_500m);
    }

    [Fact]
    public void Issue_uses_average_cost_and_writes_negative_movement()
    {
        var stock = StockItem.For(Guid.NewGuid());
        stock.Receive(100, 14_000, StockMovementType.Purchase, Now);

        var movement = stock.Issue(new Quantity(72.1m), StockMovementType.Sale, Now, allowNegative: false);

        movement.Quantity.Value.ShouldBe(-72.1m);
        movement.UnitCost.ShouldBe(14_000m);
        stock.OnHand.Value.ShouldBe(27.9m);
    }

    [Fact]
    public void Negative_stock_is_blocked_unless_allowed()
    {
        var stock = StockItem.For(Guid.NewGuid());
        Should.Throw<DomainException>(() => stock.Issue(5, StockMovementType.Sale, Now, allowNegative: false));

        stock.Issue(5, StockMovementType.Sale, Now, allowNegative: true);
        stock.OnHand.Value.ShouldBe(-5m);
        stock.DomainEvents.OfType<StockWentNegative>().ShouldHaveSingleItem();
    }

    [Fact]
    public void Receipt_after_negative_stock_takes_new_cost()
    {
        var stock = StockItem.For(Guid.NewGuid());
        stock.Issue(5, StockMovementType.Sale, Now, allowNegative: true);
        stock.Receive(20, 12_000, StockMovementType.Purchase, Now);

        stock.OnHand.Value.ShouldBe(15m);
        stock.AverageCost.ShouldBe(12_000m);
    }

    [Fact]
    public void Stock_count_adjusts_by_the_difference_found()
    {
        var stock = StockItem.For(Guid.NewGuid());
        stock.Receive(100, 10_000, StockMovementType.Purchase, Now);

        var movement = stock.AdjustBy(new Quantity(-2.5m), Now, "Hao hụt khi cắt")!;

        movement.Quantity.Value.ShouldBe(-2.5m);
        stock.OnHand.Value.ShouldBe(97.5m);
    }
}
