using HardwareHub.Application.Abstractions;
using HardwareHub.Application.Abstractions.Messaging;
using HardwareHub.Application.Abstractions.Persistence;
using HardwareHub.Application.Abstractions.Services;
using HardwareHub.Application.Behaviors;
using HardwareHub.Domain.Common;
using HardwareHub.Domain.Identity;
using HardwareHub.Domain.Sales;

namespace HardwareHub.Application.Sales;

/// <summary>
/// Hủy hóa đơn đã chốt: hoàn kho, hủy khoản nợ, hoàn tiền cho khách. Chỉ làm trên web, cần quyền hủy hóa đơn.
/// </summary>
/// <param name="RefundFrom">Tiền hoàn lấy từ đâu; bỏ trống khi hóa đơn chưa thu đồng nào.</param>
/// <param name="RefundShiftId">Ca có két trả tiền hoàn, bắt buộc khi web chọn lấy từ két.</param>
public sealed record CancelInvoiceCommand(Guid InvoiceId, string Reason,
    MoneySource? RefundFrom = null, Guid? RefundShiftId = null, string? IdempotencyKey = null)
    : ICommand<Unit>, IRequirePermission, IValidatable, IIdempotentCommand
{
    public Permission RequiredPermission => Permission.CancelCompletedInvoice;

    public IEnumerable<string> Validate()
    {
        if (RefundFrom == MoneySource.Drawer && RefundShiftId is null) yield return "Chọn ca có két để trả tiền hoàn.";
        if (string.IsNullOrWhiteSpace(Reason)) yield return "Cần ghi lý do hủy hóa đơn.";
    }
}

internal sealed class CancelInvoiceHandler(
    IRepository<SalesInvoice> invoices,
    IReturnReadService returns,
    ICurrentUser user,
    IClock clock) : ICommandHandler<CancelInvoiceCommand, Unit>
{
    public async Task<Unit> HandleAsync(CancelInvoiceCommand cmd, CancellationToken ct)
    {
        var invoice = await invoices.FindAsync(cmd.InvoiceId, ct) ?? throw new NotFoundException("hóa đơn", cmd.InvoiceId);

        // Hủy cả hóa đơn sẽ hoàn tiền và nhập kho lần nữa cho phần hàng đã trả
        if ((await returns.GetReturnedByInvoiceLineAsync(invoice.Id, ct)).Count > 0)
            throw new DomainException("Hóa đơn này đã có hàng trả lại nên không hủy được. Hãy lập phiếu trả hàng cho phần còn lại.");

        invoice.Cancel(user.UserId, cmd.Reason, clock.Now, cmd.RefundFrom, cmd.RefundShiftId);
        return Unit.Value;
    }
}
