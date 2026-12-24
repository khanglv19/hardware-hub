namespace HardwareHub.Domain.Cash;

/// <summary>Mức để đánh dấu một ca cần quản trị xem lại.</summary>
/// <param name="VarianceAmount">Kết toán lệch (thừa hoặc thiếu) từ số tiền này.</param>
/// <param name="RemovalCount">Số lần xóa dòng, xóa giỏ hoặc bỏ đơn treo trong ca.</param>
/// <param name="QuickReturnMinutes">Khách trả hàng trong vòng số phút này sau khi mua.</param>
public sealed record ShiftReviewRules(long VarianceAmount = 50_000, int RemovalCount = 5, int QuickReturnMinutes = 30)
{
    public ShiftFlags Evaluate(long? variance, int removals, int quickReturns)
    {
        var flags = ShiftFlags.None;
        if (variance is { } v && Math.Abs(v) >= VarianceAmount) flags |= ShiftFlags.CashVariance;
        if (removals >= RemovalCount) flags |= ShiftFlags.ManyRemovals;
        if (quickReturns > 0) flags |= ShiftFlags.QuickReturn;
        return flags;
    }
}

[Flags]
public enum ShiftFlags
{
    None = 0,
    CashVariance = 1, // Lệch tiền
    ManyRemovals = 2, // Xóa đơn nhiều
    QuickReturn = 4,  // Trả hàng ngay sau khi bán
}
