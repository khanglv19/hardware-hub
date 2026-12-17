using HardwareHub.Domain.Common;

namespace HardwareHub.Domain.Sales;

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

    public void EnsureAllowed(Money newDebt)
    {
        if (!newDebt.IsPositive) return;
        if (!CustomerCanBuyOnCredit) throw new DomainException("Khách này không được ghi nợ. Hãy chọn khách có hồ sơ và hạn mức.");
        if (ApprovedBy is not null) return;
        if (HasOverdueDebt) throw new DomainException("Khách đang có khoản nợ quá hạn, cần chủ cửa hàng duyệt.");
        if (CurrentDebt + newDebt > CreditLimit)
            throw new DomainException($"Vượt hạn mức nợ ({CreditLimit}). Nợ hiện tại {CurrentDebt}, ghi thêm {newDebt}. Cần chủ cửa hàng duyệt.");
    }
}
