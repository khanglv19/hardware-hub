using HardwareHub.Application.Abstractions;
using HardwareHub.Application.Abstractions.Messaging;
using HardwareHub.Application.Abstractions.Persistence;
using HardwareHub.Application.Abstractions.Services;
using HardwareHub.Application.Behaviors;
using HardwareHub.Domain.Common;
using HardwareHub.Domain.Identity;
using HardwareHub.Domain.Sales;

namespace HardwareHub.Application.Sales;

public sealed record CheckoutPayment(PaymentMethod Method, long Amount);

/// <summary>
/// Thanh toán giỏ hàng đang mở của thu ngân: tính giá lần cuối, chốt hóa đơn, ghi tiền vào ca và phần thiếu vào công nợ.
/// </summary>
/// <param name="ExpectedTotal">Tổng tiền thu ngân đang thấy. Giá vừa đổi thì từ chối để thu ngân xem lại, không thu sai tiền.</param>
/// <param name="Approval">Tài khoản quản trị duyệt khi khách vượt hạn mức nợ.</param>
/// <param name="IdempotencyKey">Khóa chống ghi trùng: gửi lại cùng khóa thì nhận lại đúng hóa đơn đã lưu.</param>
public sealed record CheckoutOrderCommand(
    long ExpectedTotal,
    IReadOnlyList<CheckoutPayment> Payments,
    ApprovalCredentials? Approval = null,
    string? IdempotencyKey = null) : ICommand<CheckoutResult>, IRequirePermission, IValidatable, IIdempotentCommand
{
    public Permission RequiredPermission => Permission.SellAtCounter;

    public IEnumerable<string> Validate()
    {
        if (Payments.Any(p => p.Amount < 0)) yield return "Số tiền thanh toán không được âm.";
    }
}

public sealed record CheckoutResult(Guid InvoiceId, string Number, long Total, long Paid, long Debt);

internal sealed class CheckoutOrderHandler(
    ICounterOrderRepository orders,
    OrderPricer pricer,
    IRepository<SalesInvoice> invoices,
    IApprovalService approvals,
    IShiftRepository shifts,
    ICreditReadService credit,
    IDocumentNumberGenerator numbers,
    ICurrentUser user,
    IClock clock) : ICommandHandler<CheckoutOrderCommand, CheckoutResult>
{
    public async Task<CheckoutResult> HandleAsync(CheckoutOrderCommand cmd, CancellationToken ct)
    {
        var now = clock.Now;
        var order = await orders.GetActiveAsync(user.UserId, ct);
        if (order is null || order.Lines.Count == 0) throw new DomainException("Đơn chưa có hàng.");

        var shift = await shifts.GetOpenShiftAsync(user.UserId, ct)
                    ?? throw new DomainException("Chưa mở ca. Hãy mở ca trước khi bán hàng.");

        var (customer, lines, invoice) = await pricer.PriceAsync(order, ct);
        if (lines.FirstOrDefault(l => l.Product.IsDiscontinued) is { } stopped)
            throw new DomainException($"{stopped.Product.Name} đã ngưng kinh doanh, hãy xóa khỏi giỏ.");
        if (lines.FirstOrDefault(l => l.Price is null) is { } unpriced)
            throw new DomainException($"{unpriced.Product.Name} ({unpriced.Unit.Name}) chưa có giá bán. Báo quản trị nhập giá.");
        if (invoice.Total.Amount != cmd.ExpectedTotal)
            throw new DomainException($"Giá bán vừa thay đổi, tổng tiền mới là {invoice.Total}. Hãy xem lại đơn rồi thanh toán.");

        var approver = cmd.Approval is { } approval ? await approvals.VerifyAsync(approval, ct) : null;
        var creditApprover = approver?.Can(Permission.ApproveOverCreditLimit) == true ? approver.Id : (Guid?)null;
        if (creditApprover is null && user.Can(Permission.ApproveOverCreditLimit)) creditApprover = user.UserId;
        var creditCheck = customer.IsWalkIn
            ? CreditCheck.WalkIn
            : await credit.GetCreditCheckAsync(customer, DateOnly.FromDateTime(now), creditApprover, ct);

        var payments = cmd.Payments.Where(p => p.Amount > 0).Select(p => new PaymentInput(p.Method, new Money(p.Amount))).ToList();
        var paid = new Money(Math.Min(payments.Sum(p => p.Amount.Amount), invoice.Total.Amount));
        if (!customer.IsWalkIn && paid < invoice.Total && !user.Can(Permission.SellOnCredit))
            throw new ForbiddenException("Bạn không có quyền bán nợ.");
        var (violation, message) = creditCheck.Evaluate(invoice.Total - paid);
        if (violation is CreditViolation.OverLimit or CreditViolation.OverdueDebt && creditCheck.ApprovedBy is null)
            throw new ApprovalRequiredException(message);

        var number = await numbers.NextAsync(DocumentType.SalesInvoice, now, ct);
        invoice.Complete(number, payments, creditCheck, shift.Id, now);
        invoices.Add(invoice);
        order.MarkPaid(invoice.Id, now);

        return new CheckoutResult(invoice.Id, number, invoice.Total.Amount, invoice.PaidAmount.Amount, invoice.DebtAmount.Amount);
    }
}
