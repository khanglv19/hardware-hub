using HardwareHub.Application.Abstractions;
using HardwareHub.Application.Abstractions.Messaging;
using HardwareHub.Application.Abstractions.Persistence;
using HardwareHub.Application.Abstractions.Services;
using HardwareHub.Domain.Debts;
using HardwareHub.Domain.Purchasing;
using HardwareHub.Domain.Sales;

namespace HardwareHub.Application.Debts;

/// <summary>Module Công nợ: phần khách chưa trả của hóa đơn trở thành một khoản nợ mở.</summary>
internal sealed class OpenReceivableOnSaleCompleted(IDebtRepository debts, ICustomerRepository customers, StoreOptions options)
    : IDomainEventHandler<SaleCompleted>
{
    public async Task HandleAsync(SaleCompleted e, CancellationToken ct)
    {
        if (!e.DebtAmount.IsPositive) return;
        var customer = await customers.FindAsync(e.CustomerId, ct) ?? throw new NotFoundException("khách hàng", e.CustomerId);

        debts.Add(DebtItem.Open(PartyType.Customer, e.CustomerId, DebtSource.SalesInvoice,
            new DocumentInfo(e.InvoiceId, e.InvoiceNumber), e.OccurredAt, e.DebtAmount,
            customer.MaxDebtDays ?? options.DefaultCustomerDebtDays, e.CustomerProjectId));
    }
}

internal sealed class VoidReceivableOnSaleCancelled(IDebtRepository debts) : IDomainEventHandler<SaleCancelled>
{
    public async Task HandleAsync(SaleCancelled e, CancellationToken ct)
    {
        var item = await debts.FindBySourceAsync(e.InvoiceId, ct);
        item?.Void();
    }
}

/// <summary>Phần chưa trả NCC trở thành nợ phải trả.</summary>
internal sealed class OpenPayableOnGoodsReceived(IDebtRepository debts) : IDomainEventHandler<GoodsReceived>
{
    public Task HandleAsync(GoodsReceived e, CancellationToken ct)
    {
        if (e.PayableAmount.IsPositive)
            debts.Add(DebtItem.Open(PartyType.Supplier, e.SupplierId, DebtSource.PurchaseReceipt,
                new DocumentInfo(e.ReceiptId, e.ReceiptNumber), e.OccurredAt, e.PayableAmount));
        return Task.CompletedTask;
    }
}
