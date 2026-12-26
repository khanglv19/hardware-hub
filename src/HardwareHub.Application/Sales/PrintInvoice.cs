using HardwareHub.Application.Abstractions;
using HardwareHub.Application.Abstractions.Messaging;
using HardwareHub.Application.Abstractions.Persistence;
using HardwareHub.Application.Abstractions.Services;
using HardwareHub.Domain.Common;
using HardwareHub.Domain.Identity;
using HardwareHub.Domain.Sales;

namespace HardwareHub.Application.Sales;

/// <param name="Copy">Lần in thứ mấy; từ 2 trở đi bản in có chữ "Bản in lại".</param>
public sealed record PrintableInvoice(InvoiceDetailDto Invoice, int Copy);

/// <summary>Lấy hóa đơn để in hoặc xuất PDF. Mỗi lần gọi tính là một lần in; in lại thì ghi nhật ký.</summary>
public sealed record PrintInvoiceCommand(Guid InvoiceId) : ICommand<PrintableInvoice>;

internal sealed class PrintInvoiceHandler(
    IRepository<SalesInvoice> invoices,
    ISalesReadService reader,
    ICounterOrderRepository log,
    IShiftRepository shifts,
    ICurrentUser user,
    IClock clock) : ICommandHandler<PrintInvoiceCommand, PrintableInvoice>
{
    public async Task<PrintableInvoice> HandleAsync(PrintInvoiceCommand cmd, CancellationToken ct)
    {
        if (!user.Can(Permission.SellAtCounter) && !user.Can(Permission.ViewInvoices))
            throw new ForbiddenException("Bạn không có quyền in hóa đơn.");
        var invoice = await invoices.FindAsync(cmd.InvoiceId, ct) ?? throw new NotFoundException("hóa đơn", cmd.InvoiceId);
        var copy = invoice.RecordPrint();
        if (copy > 1)
            log.AddAction(CounterAction.Reprint(invoice.Number!, copy, user.UserId, user.DisplayName,
                await shifts.GetOpenShiftIdAsync(user.UserId, ct), clock.Now));
        var detail = await reader.GetInvoiceAsync(invoice.Id, ct) ?? throw new NotFoundException("hóa đơn", cmd.InvoiceId);
        return new PrintableInvoice(detail, copy);
    }
}
