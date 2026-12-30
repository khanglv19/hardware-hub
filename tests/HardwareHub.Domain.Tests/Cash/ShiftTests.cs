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

    [Fact]
    public void Cancelling_an_expense_puts_the_money_back_and_keeps_both_entries()
    {
        var shift = Shift.Open(Guid.NewGuid(), new Money(500_000), Now);
        shift.RecordExpense(new Money(500_000), " Tiền xăng ", "CV-2026-0001", Now);
        shift.RecordExpense(new Money(30_000), "Ăn uống", "CV-2026-0002", Now.AddMinutes(1));

        shift.CancelExpense("CV-2026-0001", "Gõ dư một số 0", Now.AddMinutes(2));

        shift.ExpectedCash.ShouldBe(new Money(470_000));
        shift.Transactions.Count.ShouldBe(3);
        shift.Expenses.ShouldBe([
            new ShiftExpense("CV-2026-0001", Now, new Money(500_000), "Tiền xăng", "Gõ dư một số 0"),
            new ShiftExpense("CV-2026-0002", Now.AddMinutes(1), new Money(30_000), "Ăn uống", null)]);
        shift.ExpenseTotal.ShouldBe(new Money(30_000));
    }

    [Fact]
    public void An_expense_is_cancelled_once_with_a_reason_and_only_while_the_shift_is_open()
    {
        var shift = Shift.Open(Guid.NewGuid(), new Money(500_000), Now);
        shift.RecordExpense(new Money(20_000), "Ăn uống", "CV-2026-0001", Now);
        shift.RecordExpense(new Money(10_000), "Gửi xe", "CV-2026-0002", Now);

        Should.Throw<DomainException>(() => shift.CancelExpense("CV-2026-0001", " ", Now)).Message.ShouldContain("lý do");
        Should.Throw<DomainException>(() => shift.CancelExpense("CV-2026-0009", "Ghi nhầm", Now)).Message.ShouldContain("Không tìm thấy");
        shift.CancelExpense("CV-2026-0001", "Ghi nhầm", Now);
        Should.Throw<DomainException>(() => shift.CancelExpense("CV-2026-0001", "Ghi nhầm", Now)).Message.ShouldContain("đã hủy");
        shift.ExpectedCash.ShouldBe(new Money(490_000));

        shift.Close(new Money(490_000), null, Now);
        Should.Throw<DomainException>(() => shift.CancelExpense("CV-2026-0002", "Ghi nhầm", Now));
    }
}
