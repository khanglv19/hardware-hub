using HardwareHub.Application.Abstractions.Messaging;
using HardwareHub.Application.Abstractions.Persistence;
using HardwareHub.Application.Abstractions.Services;
using HardwareHub.Domain.Cash;
using HardwareHub.Domain.Debts;
using HardwareHub.Domain.Purchasing;
using HardwareHub.Domain.Sales;

namespace HardwareHub.Application.Cash;

/// <summary>Module Quỹ: mọi khoản tiền khách trả khi mua đều vào ca đang mở.</summary>
internal sealed class RecordSalePaymentsInShift(IShiftRepository shifts) : IDomainEventHandler<SaleCompleted>
{
    public async Task HandleAsync(SaleCompleted e, CancellationToken ct)
    {
        if (e.ShiftId is not { } shiftId || e.Payments.Count == 0) return;
        var shift = await shifts.FindAsync(shiftId, ct) ?? throw new InvalidOperationException("Không tìm thấy ca.");

        foreach (var p in e.Payments)
            shift.Record(CashDirection.In, CashCategory.Sale, p.Method, p.Amount, e.OccurredAt, null, e.InvoiceNumber);
    }
}

internal sealed class RecordDebtPaymentInShift(IShiftRepository shifts) : IDomainEventHandler<DebtPaymentRecorded>
{
    public async Task HandleAsync(DebtPaymentRecorded e, CancellationToken ct)
    {
        if (e.ShiftId is not { } shiftId) return;
        var shift = await shifts.FindAsync(shiftId, ct) ?? throw new InvalidOperationException("Không tìm thấy ca.");

        var (direction, category) = e.PartyType == PartyType.Customer
            ? (CashDirection.In, CashCategory.DebtCollection)
            : (CashDirection.Out, CashCategory.SupplierPayment);
        shift.Record(direction, category, e.Method, e.Amount, e.OccurredAt, null, e.Number);
    }
}

/// <summary>Trả tiền NCC ngay khi nhập: nếu người nhập đang mở ca thì ghi khoản chi vào ca.</summary>
internal sealed class RecordPurchasePaymentInShift(IShiftRepository shifts, ICurrentUser user) : IDomainEventHandler<GoodsReceived>
{
    public async Task HandleAsync(GoodsReceived e, CancellationToken ct)
    {
        if (!e.PaidAmount.IsPositive || e.PaymentMethod is not { } method) return;
        var shift = await shifts.GetOpenShiftAsync(user.UserId, ct);
        shift?.Record(CashDirection.Out, CashCategory.SupplierPayment, method, e.PaidAmount, e.OccurredAt, null, e.ReceiptNumber);
    }
}

/// <summary>Hủy hóa đơn: hoàn lại tiền khách đã trả, ghi khoản chi vào ca của hóa đơn (nếu còn mở) hoặc ca đang mở của người hủy.</summary>
internal sealed class RefundPaymentsOnSaleCancelled(IShiftRepository shifts, ICurrentUser user) : IDomainEventHandler<SaleCancelled>
{
    public async Task HandleAsync(SaleCancelled e, CancellationToken ct)
    {
        if (e.Payments.Count == 0) return;
        var shift = e.ShiftId is { } id ? await shifts.FindAsync(id, ct) : null;
        if (shift is not { Status: ShiftStatus.Open }) shift = await shifts.GetOpenShiftAsync(user.UserId, ct);
        if (shift is null) throw new Domain.Common.DomainException("Cần mở ca để ghi khoản hoàn tiền khi hủy hóa đơn.");

        foreach (var p in e.Payments)
            shift.Record(CashDirection.Out, CashCategory.SaleRefund, p.Method, p.Amount, e.OccurredAt, "Hoàn tiền hủy hóa đơn", e.InvoiceNumber);
    }
}
