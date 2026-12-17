using QLCH.Application.Abstractions.Messaging;
using QLCH.Application.Abstractions.Persistence;
using QLCH.Application.Abstractions.Services;
using QLCH.Domain.Cash;
using QLCH.Domain.Debts;
using QLCH.Domain.Purchasing;
using QLCH.Domain.Sales;

namespace QLCH.Application.Cash;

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
