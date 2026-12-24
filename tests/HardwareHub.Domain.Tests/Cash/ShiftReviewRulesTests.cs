using HardwareHub.Domain.Cash;

namespace HardwareHub.Domain.Tests.Cash;

public class ShiftReviewRulesTests
{
    [Theory]
    [InlineData(49_999, 4, 0, ShiftFlags.None)]
    [InlineData(null, 0, 0, ShiftFlags.None)]          // chưa kết toán
    [InlineData(50_000, 0, 0, ShiftFlags.CashVariance)]
    [InlineData(-50_000, 0, 0, ShiftFlags.CashVariance)] // thiếu cũng như thừa
    [InlineData(0, 5, 0, ShiftFlags.ManyRemovals)]
    [InlineData(0, 0, 1, ShiftFlags.QuickReturn)]
    [InlineData(-80_000, 6, 2, ShiftFlags.CashVariance | ShiftFlags.ManyRemovals | ShiftFlags.QuickReturn)]
    public void Flags_a_shift_that_needs_a_second_look(int? variance, int removals, int quickReturns, ShiftFlags expected) =>
        new ShiftReviewRules().Evaluate(variance, removals, quickReturns).ShouldBe(expected);
}
