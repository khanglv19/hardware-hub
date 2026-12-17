using HardwareHub.Application.Abstractions;
using HardwareHub.Application.Abstractions.Messaging;
using HardwareHub.Application.Abstractions.Persistence;
using HardwareHub.Application.Abstractions.Services;
using HardwareHub.Application.Behaviors;
using HardwareHub.Domain.Cash;
using HardwareHub.Domain.Common;
using HardwareHub.Domain.Identity;
using HardwareHub.Domain.Sales;

namespace HardwareHub.Application.Sales;

/// <summary>
/// Hủy hóa đơn đã chốt: hoàn kho, hủy khoản nợ, hoàn tiền ra khỏi quỹ ca.
/// Thu ngân chỉ hủy được hóa đơn của mình khi ca còn mở; sau khi chốt ca cần quyền chủ (hoặc chủ duyệt).
/// </summary>
public sealed record CancelInvoiceCommand(Guid InvoiceId, string Reason, ApprovalCredentials? Approval = null)
    : ICommand<Unit>, IRequirePermission, IValidatable
{
    public Permission RequiredPermission => Permission.SellAtCounter;

    public IEnumerable<string> Validate()
    {
        if (string.IsNullOrWhiteSpace(Reason)) yield return "Cần ghi lý do hủy hóa đơn.";
    }
}

internal sealed class CancelInvoiceHandler(
    IRepository<SalesInvoice> invoices,
    IShiftRepository shifts,
    IApprovalService approvals,
    ICurrentUser user,
    IClock clock) : ICommandHandler<CancelInvoiceCommand, Unit>
{
    public async Task<Unit> HandleAsync(CancelInvoiceCommand cmd, CancellationToken ct)
    {
        var invoice = await invoices.FindAsync(cmd.InvoiceId, ct) ?? throw new NotFoundException("hóa đơn", cmd.InvoiceId);

        var shift = invoice.ShiftId is { } sid ? await shifts.FindAsync(sid, ct) : null;
        var ownOpenShift = shift is { Status: ShiftStatus.Open } && invoice.CashierId == user.UserId;

        var by = user.UserId;
        if (!ownOpenShift && !user.Can(Permission.CancelCompletedInvoice))
        {
            if (cmd.Approval is null) throw new ApprovalRequiredException("Hóa đơn đã qua ca hoặc của người khác, cần chủ cửa hàng duyệt hủy.");
            var approver = await approvals.VerifyAsync(cmd.Approval, ct);
            if (!approver.Can(Permission.CancelCompletedInvoice)) throw new ForbiddenException("Tài khoản duyệt không có quyền hủy hóa đơn.");
            by = approver.Id;
        }

        invoice.Cancel(by, cmd.Reason, clock.Now);
        return Unit.Value;
    }
}
