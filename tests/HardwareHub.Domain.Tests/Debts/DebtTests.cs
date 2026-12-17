using HardwareHub.Domain.Common;
using HardwareHub.Domain.Debts;

namespace HardwareHub.Domain.Tests.Debts;

public class DebtTests
{
    private static readonly Guid Customer = Guid.NewGuid();

    private static DebtItem Item(string number, int day, long amount, int? termDays = null) =>
        DebtItem.Open(PartyType.Customer, Customer, DebtSource.SalesInvoice, new DocumentInfo(Guid.NewGuid(), number),
            new DateTime(2026, 12, day), new Money(amount), termDays);

    [Fact]
    public void Payment_settles_oldest_invoice_first()
    {
        var older = Item("HD-0001", 1, 500_000);
        var newer = Item("HD-0002", 5, 800_000);

        var payment = DebtPayment.Record("PT-0001", PartyType.Customer, Customer, new Money(700_000), PaymentMethod.Cash,
            [newer, older], Guid.NewGuid(), new DateTime(2026, 12, 17));

        older.IsSettled.ShouldBeTrue();
        newer.Outstanding.ShouldBe(new Money(600_000));
        payment.Allocations.Select(a => a.DebtDocumentNumber).ShouldBe(["HD-0001", "HD-0002"]);
        payment.DomainEvents.OfType<DebtPaymentRecorded>().ShouldHaveSingleItem();
    }

    [Fact]
    public void Chosen_invoice_is_paid_instead_of_oldest()
    {
        var older = Item("HD-0001", 1, 500_000);
        var newer = Item("HD-0002", 5, 800_000);

        DebtPayment.Record("PT-0001", PartyType.Customer, Customer, new Money(300_000), PaymentMethod.Cash,
            [older, newer], Guid.NewGuid(), DateTime.Now, chosenItemIds: [newer.Id]);

        older.Outstanding.ShouldBe(new Money(500_000));
        newer.Outstanding.ShouldBe(new Money(500_000));
    }

    [Fact]
    public void Overpayment_is_kept_as_unallocated_credit()
    {
        var item = Item("HD-0001", 1, 500_000);
        var payment = DebtPayment.Record("PT-0001", PartyType.Customer, Customer, new Money(600_000), PaymentMethod.Cash,
            [item], Guid.NewGuid(), DateTime.Now);

        payment.UnallocatedAmount.ShouldBe(new Money(100_000));
    }

    [Fact]
    public void Write_off_requires_reason_and_cannot_exceed_debt()
    {
        var item = Item("HD-0001", 1, 35_000);
        Should.Throw<DomainException>(() =>
            DebtPayment.WriteOff("PT-1", PartyType.Customer, Customer, new Money(35_000), [item], Guid.NewGuid(), DateTime.Now, " "));
        Should.Throw<DomainException>(() =>
            DebtPayment.WriteOff("PT-1", PartyType.Customer, Customer, new Money(50_000), [item], Guid.NewGuid(), DateTime.Now, "Bớt lẻ"));
    }

    [Fact]
    public void Overdue_after_term_days()
    {
        var item = Item("HD-0001", 1, 500_000, termDays: 7);
        item.IsOverdue(new DateOnly(2026, 12, 8)).ShouldBeFalse();
        item.IsOverdue(new DateOnly(2026, 12, 9)).ShouldBeTrue();
    }

    [Fact]
    public void Cannot_void_partially_paid_debt()
    {
        var item = Item("HD-0001", 1, 500_000);
        DebtPayment.Record("PT-1", PartyType.Customer, Customer, new Money(100_000), PaymentMethod.Cash, [item], Guid.NewGuid(), DateTime.Now);
        Should.Throw<DomainException>(item.Void);
    }
}
