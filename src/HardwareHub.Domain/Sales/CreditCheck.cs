using HardwareHub.Domain.Common;

namespace HardwareHub.Domain.Sales;

public enum CreditViolation
{
    None,
    NotAllowed,   // Khách lẻ / khách không có hạn mức: không duyệt được
    OverdueDebt,  // Có nợ quá hạn: chủ duyệt được
    OverLimit,    // Vượt hạn mức: chủ duyệt được
}

/// <summary>
/// Tình trạng công nợ của khách tại thời điểm chốt đơn, do module Công nợ cung cấp.
/// ApprovedBy có giá trị khi chủ cửa hàng đã duyệt vượt hạn mức.
/// </summary>
public sealed record CreditCheck(
    bool CustomerCanBuyOnCredit,
    Money CreditLimit,
    Money CurrentDebt,
    bool HasOverdueDebt,
    Guid? ApprovedBy = null)
{
    public static readonly CreditCheck WalkIn = new(false, Money.Zero, Money.Zero, false);

    public Money Remaining => Money.Max(Money.Zero, CreditLimit - CurrentDebt);

    /// <summary>Kiểm tra trước, không tính người duyệt, để giao diện biết có cần hỏi chủ duyệt không.</summary>
    public (CreditViolation Violation, string Message) Evaluate(Money newDebt)
    {
        if (!newDebt.IsPositive) return (CreditViolation.None, "");
        if (!CustomerCanBuyOnCredit)
            return (CreditViolation.NotAllowed, "Khách này không được ghi nợ. Hãy chọn khách có hồ sơ và hạn mức nợ.");
        if (HasOverdueDebt)
            return (CreditViolation.OverdueDebt, "Khách đang có khoản nợ quá hạn, cần chủ cửa hàng duyệt.");
        if (CurrentDebt + newDebt > CreditLimit)
            return (CreditViolation.OverLimit,
                $"Vượt hạn mức nợ ({CreditLimit}). Nợ hiện tại {CurrentDebt}, ghi thêm {newDebt}. Cần chủ cửa hàng duyệt.");
        return (CreditViolation.None, "");
    }

    public void EnsureAllowed(Money newDebt)
    {
        var (violation, message) = Evaluate(newDebt);
        if (violation == CreditViolation.None) return;
        if (violation != CreditViolation.NotAllowed && ApprovedBy is not null) return;
        throw new DomainException(message);
    }
}
