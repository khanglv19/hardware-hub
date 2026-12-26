using HardwareHub.Domain.Common;
using HardwareHub.Domain.Pricing;
using HardwareHub.Domain.Sales;

namespace HardwareHub.Domain.Tests.Sales;

public class SalesInvoiceTests
{
    private static readonly DateTime Now = new(2026, 12, 17, 9, 0, 0);

    private static SalesInvoice NewInvoice() => SalesInvoice.Start(Guid.NewGuid(), Guid.NewGuid(), Now);

    private static SaleLineItem Rebar(decimal bars, long pricePerBar = 108_000) =>
        new(Guid.NewGuid(), Guid.NewGuid(), "Thép cây phi 10", "cây", 7.21m, bars, new Money(pricePerBar), PriceSource.Retail);

    private static CreditCheck Credit(long limit, long current, bool overdue = false) =>
        new(true, new Money(limit), new Money(current), overdue);

    [Fact]
    public void Line_converts_to_base_unit()
    {
        var invoice = NewInvoice();
        var line = invoice.AddLine(Rebar(10));

        line.BaseQuantity.Value.ShouldBe(72.1m);
        invoice.Total.ShouldBe(new Money(1_080_000));
    }

    [Theory]
    [InlineData(129_780, 130_000, -220)] // lẻ từ 500đ trở lên: làm tròn lên
    [InlineData(129_500, 130_000, -500)]
    [InlineData(129_499, 129_000, 499)]  // dưới 500đ: làm tròn xuống
    [InlineData(129_300, 129_000, 300)]
    [InlineData(130_000, 130_000, 0)]
    [InlineData(700, 700, 0)]            // hóa đơn dưới 1.000đ giữ nguyên
    public void Total_rounds_to_nearest_thousand_and_keeps_the_difference(long amount, long total, long difference)
    {
        var invoice = NewInvoice();
        invoice.AddLine(Rebar(1, amount));
        invoice.RoundTotal(PriceRounding.Default);

        invoice.Total.ShouldBe(new Money(total));
        invoice.RoundingDiscount.ShouldBe(new Money(difference));
    }

    [Fact]
    public void Invoice_rounded_up_can_be_paid_in_full()
    {
        var invoice = NewInvoice();
        invoice.AddLine(Rebar(1, 129_780));
        invoice.RoundTotal(PriceRounding.Default);
        invoice.Complete("20261217.0001", [new PaymentInput(PaymentMethod.Cash, new Money(130_000))], CreditCheck.WalkIn, null, Now);

        invoice.DebtAmount.ShouldBe(Money.Zero);
    }

    [Fact]
    public void Only_a_finished_invoice_can_be_printed_and_copies_are_counted()
    {
        var invoice = NewInvoice();
        invoice.AddLine(Rebar(1));
        Should.Throw<DomainException>(() => invoice.RecordPrint());

        invoice.Complete("20261217.0001", [new PaymentInput(PaymentMethod.Cash, new Money(108_000))], CreditCheck.WalkIn, null, Now);
        invoice.RecordPrint().ShouldBe(1);
        invoice.RecordPrint().ShouldBe(2);
    }

    [Fact]
    public void Completing_a_paid_invoice_raises_event_with_base_quantities()
    {
        var invoice = NewInvoice();
        invoice.AddLine(Rebar(10));

        invoice.Complete("HD-2026-0001", [new PaymentInput(PaymentMethod.Cash, new Money(1_080_000))], CreditCheck.WalkIn, Guid.NewGuid(), Now);

        invoice.Status.ShouldBe(SalesInvoiceStatus.Completed);
        var e = invoice.DomainEvents.OfType<SaleCompleted>().Single();
        e.DebtAmount.ShouldBe(Money.Zero);
        e.Items.Single().BaseQuantity.Value.ShouldBe(72.1m);
    }

    [Fact]
    public void Walk_in_customer_cannot_take_debt()
    {
        var invoice = NewInvoice();
        invoice.AddLine(Rebar(10));

        Should.Throw<DomainException>(() =>
            invoice.Complete("HD-2026-0001", [new PaymentInput(PaymentMethod.Cash, new Money(500_000))], CreditCheck.WalkIn, null, Now));
    }

    [Fact]
    public void Partial_payment_within_limit_becomes_debt()
    {
        var invoice = NewInvoice();
        invoice.AddLine(Rebar(10));

        invoice.Complete("HD-2026-0001", [new PaymentInput(PaymentMethod.Cash, new Money(80_000))], Credit(5_000_000, 1_000_000), null, Now);

        invoice.DebtAmount.ShouldBe(new Money(1_000_000));
    }

    [Fact]
    public void Exceeding_credit_limit_needs_owner_approval()
    {
        var invoice = NewInvoice();
        invoice.AddLine(Rebar(10));

        Should.Throw<DomainException>(() => invoice.Complete("HD-1", [], Credit(1_500_000, 1_000_000), null, Now))
            .Message.ShouldContain("hạn mức");

        invoice.Complete("HD-1", [], Credit(1_500_000, 1_000_000) with { ApprovedBy = Guid.NewGuid() }, null, Now);
        invoice.DebtAmount.ShouldBe(new Money(1_080_000));
    }

    [Fact]
    public void Overdue_debt_blocks_new_credit()
    {
        var invoice = NewInvoice();
        invoice.AddLine(Rebar(1));
        Should.Throw<DomainException>(() => invoice.Complete("HD-1", [], Credit(10_000_000, 0, overdue: true), null, Now));
    }

    [Fact]
    public void Completed_invoice_cannot_be_edited_only_cancelled()
    {
        var invoice = NewInvoice();
        var line = invoice.AddLine(Rebar(1));
        invoice.Complete("HD-1", [new PaymentInput(PaymentMethod.Cash, new Money(108_000))], CreditCheck.WalkIn, null, Now);

        Should.Throw<DomainException>(() => invoice.ChangeLineQuantity(line.Id, 2));

        invoice.Cancel(Guid.NewGuid(), "Nhập sai số lượng", Now);
        invoice.Status.ShouldBe(SalesInvoiceStatus.Cancelled);
        invoice.DomainEvents.OfType<SaleCancelled>().ShouldHaveSingleItem();
    }

    [Fact]
    public void Held_order_can_be_resumed()
    {
        var invoice = NewInvoice();
        invoice.AddLine(Rebar(1));
        invoice.Hold();
        invoice.Status.ShouldBe(SalesInvoiceStatus.OnHold);
        invoice.Resume();
        invoice.Status.ShouldBe(SalesInvoiceStatus.Draft);
    }
}
