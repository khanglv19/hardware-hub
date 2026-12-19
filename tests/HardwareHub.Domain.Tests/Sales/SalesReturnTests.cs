using HardwareHub.Domain.Common;
using HardwareHub.Domain.Pricing;
using HardwareHub.Domain.Sales;

namespace HardwareHub.Domain.Tests.Sales;

public class SalesReturnTests
{
    private static readonly DateTime Now = new(2026, 12, 17, 9, 0, 0);

    /// <summary>10 cây thép × 108.000đ, giảm cả đơn 80.000đ → mỗi cây hoàn 100.000đ.</summary>
    private static (SalesInvoice Invoice, Guid LineId) CompletedInvoice()
    {
        var invoice = SalesInvoice.Start(Guid.NewGuid(), Guid.NewGuid(), Now);
        var line = invoice.AddLine(new SaleLineItem(Guid.NewGuid(), Guid.NewGuid(), "Thép cây phi 10", "cây", 7.21m, 10, new Money(108_000), PriceSource.Retail));
        invoice.ApplyOrderDiscount(new Money(80_000));
        invoice.Complete("HD-2026-0001", [], new CreditCheck(true, new Money(10_000_000), Money.Zero, false), null, Now);
        return (invoice, line.Id);
    }

    private static readonly Dictionary<Guid, Quantity> Nothing = [];

    [Fact]
    public void Refund_uses_invoice_price_after_order_discount_minus_fee()
    {
        var (invoice, lineId) = CompletedInvoice();
        var ret = SalesReturn.ForInvoice("TH-2026-0001", invoice, [new ReturnRequestLine(lineId, 3, true)], Nothing,
            new Money(15_000), RefundMethod.Cash, Guid.NewGuid(), null, Now, null);

        ret.GoodsAmount.ShouldBe(new Money(300_000));
        ret.RefundAmount.ShouldBe(new Money(285_000));
        ret.Lines[0].BaseQuantity.Value.ShouldBe(21.63m);
        var e = ret.DomainEvents.OfType<GoodsReturnedByCustomer>().ShouldHaveSingleItem();
        e.Items.ShouldHaveSingleItem().Restock.ShouldBeTrue();
    }

    [Fact]
    public void Cannot_return_more_than_bought_counting_earlier_returns_and_split_lines()
    {
        var (invoice, lineId) = CompletedInvoice();
        var earlier = new Dictionary<Guid, Quantity> { [lineId] = 6 };

        Should.Throw<DomainException>(() => SalesReturn.ForInvoice("TH-1", invoice,
            [new ReturnRequestLine(lineId, 3, true), new ReturnRequestLine(lineId, 2, false)], earlier,
            Money.Zero, RefundMethod.Cash, Guid.NewGuid(), null, Now, null)).Message.ShouldContain("chỉ còn trả được 1");

        SalesReturn.ForInvoice("TH-2", invoice, [new ReturnRequestLine(lineId, 3, true), new ReturnRequestLine(lineId, 1, false)], earlier,
            Money.Zero, RefundMethod.Cash, Guid.NewGuid(), null, Now, null).Lines.Count.ShouldBe(2);
    }

    [Fact]
    public void Delivery_order_returns_are_capped_by_quantity_actually_delivered()
    {
        var invoice = SalesInvoice.Start(Guid.NewGuid(), Guid.NewGuid(), Now);
        var line = invoice.AddLine(new SaleLineItem(Guid.NewGuid(), Guid.NewGuid(), "Ống PVC 21", "cây", 1, 50, new Money(20_000), PriceSource.Retail));
        invoice.SetDelivery(true, Money.Zero);
        invoice.Complete("HD-2026-0002", [], new CreditCheck(true, new Money(10_000_000), Money.Zero, false), null, Now);
        var delivered = new Dictionary<Guid, Quantity> { [line.Id] = 30 };

        Should.Throw<DomainException>(() => SalesReturn.ForInvoice("TH-1", invoice, [new ReturnRequestLine(line.Id, 31, true)], Nothing,
            Money.Zero, RefundMethod.Cash, Guid.NewGuid(), null, Now, null, delivered)).Message.ShouldContain("đã giao 30");
        SalesReturn.ForInvoice("TH-2", invoice, [new ReturnRequestLine(line.Id, 30, true)], Nothing,
            Money.Zero, RefundMethod.Cash, Guid.NewGuid(), null, Now, null, delivered).Lines.ShouldHaveSingleItem();
        // Chưa giao gì thì không trả được
        Should.Throw<DomainException>(() => SalesReturn.ForInvoice("TH-3", invoice, [new ReturnRequestLine(line.Id, 1, true)], Nothing,
            Money.Zero, RefundMethod.Cash, Guid.NewGuid(), null, Now, null, Nothing));
    }

    [Fact]
    public void Fee_cannot_exceed_goods_and_cancelled_invoice_cannot_be_returned()
    {
        var (invoice, lineId) = CompletedInvoice();
        Should.Throw<DomainException>(() => SalesReturn.ForInvoice("TH-1", invoice, [new ReturnRequestLine(lineId, 1, true)], Nothing,
            new Money(200_000), RefundMethod.Cash, Guid.NewGuid(), null, Now, null));

        invoice.Cancel(Guid.NewGuid(), "Sai", Now);
        Should.Throw<DomainException>(() => SalesReturn.ForInvoice("TH-1", invoice, [new ReturnRequestLine(lineId, 1, true)], Nothing,
            Money.Zero, RefundMethod.Cash, Guid.NewGuid(), null, Now, null));
    }
}
