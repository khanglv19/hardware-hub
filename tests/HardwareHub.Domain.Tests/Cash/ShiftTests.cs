using HardwareHub.Domain.Cash;
using HardwareHub.Domain.Common;

namespace HardwareHub.Domain.Tests.Cash;

public class ShiftTests
{
    private static readonly DateTime Now = new(2026, 12, 17, 7, 0, 0);

    [Fact]
    public void Expected_cash_counts_only_cash_movements()
    {
        var shift = Shift.Open(Guid.NewGuid(), new Money(500_000), Now);
        shift.Record(CashDirection.In, CashCategory.Sale, PaymentMethod.Cash, new Money(1_200_000), Now);
        shift.Record(CashDirection.In, CashCategory.Sale, PaymentMethod.BankTransfer, new Money(3_000_000), Now);
        shift.Record(CashDirection.Out, CashCategory.Expense, PaymentMethod.Cash, new Money(50_000), Now, "Tiền xăng");

        shift.ExpectedCash.ShouldBe(new Money(1_650_000));
        shift.TotalBankTransfer.ShouldBe(new Money(3_000_000));
    }

    [Fact]
    public void Close_out_records_counted_cash_and_variance_without_requiring_a_reason()
    {
        var shift = Shift.Open(Guid.NewGuid(), new Money(500_000), Now);
        shift.Close(new Money(480_000), null, Now, "10000x48");

        shift.Variance.ShouldBe(new Money(-20_000));
        shift.CashCount.ShouldBe("10000x48");
        shift.VarianceNote.ShouldBeNull();
        Should.Throw<DomainException>(() => shift.Close(new Money(480_000), null, Now));
    }

    [Fact]
    public void Closed_shift_rejects_new_transactions()
    {
        var shift = Shift.Open(Guid.NewGuid(), Money.Zero, Now);
        shift.Close(Money.Zero, null, Now);
        Should.Throw<DomainException>(() =>
            shift.Record(CashDirection.In, CashCategory.Sale, PaymentMethod.Cash, new Money(1), Now));
    }

    [Fact]
    public void Expense_needs_a_note()
    {
        var shift = Shift.Open(Guid.NewGuid(), Money.Zero, Now);
        Should.Throw<DomainException>(() =>
            shift.Record(CashDirection.Out, CashCategory.Expense, PaymentMethod.Cash, new Money(20_000), Now));
    }
}
