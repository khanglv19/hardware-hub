using HardwareHub.Domain.Common;
using HardwareHub.Domain.Purchasing;

namespace HardwareHub.Domain.Tests.Purchasing;

public class PurchaseReceiptTests
{
    private static readonly DateTime Now = new(2026, 12, 17);

    [Fact]
    public void Freight_is_allocated_by_value_into_base_unit_cost()
    {
        var receipt = PurchaseReceipt.Start(Guid.NewGuid(), Guid.NewGuid(), Now);
        // 1 tấn thép (1000 kg) giá 14.000.000/tấn; 10 thùng đinh (25 kg/thùng) 6.000.000 tổng
        var steel = Guid.NewGuid();
        var nails = Guid.NewGuid();
        receipt.AddLine(steel, Guid.NewGuid(), "Thép phi 10", "tấn", 1000, 1, new Money(14_000_000));
        receipt.AddLine(nails, Guid.NewGuid(), "Đinh 5 phân", "thùng", 25, 10, new Money(600_000));
        receipt.SetFreightCost(new Money(400_000));

        var items = receipt.AllocateLandedCosts();

        items.Single(i => i.ProductId == steel).UnitCost.ShouldBe(14_280m);          // (14.000.000 + 280.000) / 1000
        items.Single(i => i.ProductId == nails).UnitCost.ShouldBe(24_480m);          // (6.000.000 + 120.000) / 250
    }

    [Fact]
    public void Actual_weight_overrides_theoretical_and_tracks_variance()
    {
        var receipt = PurchaseReceipt.Start(Guid.NewGuid(), Guid.NewGuid(), Now);
        var line = receipt.AddLine(Guid.NewGuid(), Guid.NewGuid(), "Thép phi 12", "cây", 10.66m, 10, new Money(160_000), new Quantity(104));

        line.BaseQuantity.Value.ShouldBe(104m);
        line.WeightVariance.Value.ShouldBe(-2.6m);
    }

    [Fact]
    public void Completing_raises_goods_received_with_payable()
    {
        var receipt = PurchaseReceipt.Start(Guid.NewGuid(), Guid.NewGuid(), Now);
        receipt.AddLine(Guid.NewGuid(), Guid.NewGuid(), "Ống PVC 21", "cây", 4, 100, new Money(30_000));

        receipt.Complete("PN-2026-0001", new Money(1_000_000), PaymentMethod.Cash, Now);

        var e = receipt.DomainEvents.OfType<GoodsReceived>().Single();
        e.PayableAmount.ShouldBe(new Money(2_000_000));
        e.Items.Single().BaseQuantity.Value.ShouldBe(400m);
        e.Items.Single().UnitCost.ShouldBe(7_500m);
    }
}
