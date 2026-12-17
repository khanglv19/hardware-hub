using HardwareHub.Application.Abstractions;
using HardwareHub.Application.Abstractions.Messaging;
using HardwareHub.Application.Abstractions.Persistence;
using HardwareHub.Application.Abstractions.Services;
using HardwareHub.Application.Behaviors;
using HardwareHub.Domain.Common;
using HardwareHub.Domain.Identity;
using HardwareHub.Domain.Partners;
using HardwareHub.Domain.Pricing;
using HardwareHub.Domain.Sales;

namespace HardwareHub.Application.Sales;

public sealed record CheckoutLine(Guid ProductId, Guid ProductUnitId, decimal Quantity, long? UnitPriceOverride = null, long LineDiscount = 0);

public sealed record CheckoutPayment(PaymentMethod Method, long Amount);

/// <summary>
/// Bán tại quầy: lập và chốt hóa đơn trong một bước (bán lẻ trả ngay hoặc bán nợ).
/// <paramref name="Approval"/> là tài khoản chủ cửa hàng nhập tại quầy để duyệt (giảm giá vượt ngưỡng, vượt hạn mức nợ).
/// </summary>
public sealed record CheckoutSaleCommand(
    Guid? CustomerId,
    IReadOnlyList<CheckoutLine> Lines,
    IReadOnlyList<CheckoutPayment> Payments,
    long OrderDiscount = 0,
    bool RoundDown = false,
    Guid? CustomerProjectId = null,
    string? ReceiverName = null,
    ApprovalCredentials? Approval = null,
    string? Note = null,
    Guid? QuotationId = null,
    DeliveryRequest? Delivery = null) : ICommand<CheckoutResult>, IRequirePermission, IValidatable
{
    public Permission RequiredPermission => Permission.SellAtCounter;

    public IEnumerable<string> Validate()
    {
        if (Lines.Count == 0) yield return "Đơn chưa có hàng.";
        if (Lines.Any(l => l.Quantity <= 0)) yield return "Số lượng phải lớn hơn 0.";
        if (Payments.Any(p => p.Amount < 0)) yield return "Số tiền thanh toán không được âm.";
        if (OrderDiscount < 0) yield return "Giảm giá không được âm.";
        if (Delivery is { } d && string.IsNullOrWhiteSpace(d.Details.Address)) yield return "Nhập địa chỉ giao hàng.";
        if (Delivery is { Fee: < 0 }) yield return "Phí giao không được âm.";
    }
}

/// <summary>
/// Đơn giao tận nơi. <paramref name="PlanAllNow"/>: lập luôn một phiếu giao cho toàn bộ hàng
/// (muốn giao nhiều đợt thì hủy phiếu này và lập từng đợt ở màn hình Giao hàng, hoặc để false).
/// Khách lẻ: phần chưa trả thành tiền tài xế thu hộ.
/// </summary>
public sealed record DeliveryRequest(DeliveryDetails Details, long Fee = 0, bool PlanAllNow = true);

public sealed record CheckoutResult(Guid InvoiceId, string Number, long Total, long Paid, long Debt);

internal sealed class CheckoutSaleHandler(
    ICustomerRepository customers,
    SaleLineResolver lineResolver,
    IRepository<Quotation> quotations,
    IRepository<DeliveryNote> deliveries,
    IRepository<SalesInvoice> invoices,
    IApprovalService approvals,
    IShiftRepository shifts,
    ICreditReadService credit,
    IDocumentNumberGenerator numbers,
    ICurrentUser user,
    StoreOptions options,
    IClock clock) : ICommandHandler<CheckoutSaleCommand, CheckoutResult>
{
    public async Task<CheckoutResult> HandleAsync(CheckoutSaleCommand cmd, CancellationToken ct)
    {
        var now = clock.Now;
        var customer = cmd.CustomerId is { } id
            ? await customers.FindAsync(id, ct) ?? throw new NotFoundException("khách hàng", id)
            : await customers.GetWalkInAsync(ct);

        var shift = await shifts.GetOpenShiftAsync(user.UserId, ct)
                    ?? throw new DomainException("Chưa mở ca. Hãy mở ca trước khi bán hàng.");

        var approver = cmd.Approval is { } approval ? await approvals.VerifyAsync(approval, ct) : null;

        var invoice = SalesInvoice.Start(customer.Id, user.UserId, now);
        invoice.ChangeCustomer(customer.Id, cmd.CustomerProjectId, cmd.ReceiverName);
        await AddLinesAsync(invoice, customer, cmd.Lines, now, ct);

        if (cmd.Delivery is { } delivery) invoice.SetDelivery(true, new Money(delivery.Fee));
        if (cmd.OrderDiscount > 0) invoice.ApplyOrderDiscount(new Money(cmd.OrderDiscount));
        if (cmd.RoundDown) invoice.RoundTotalDown(options.RoundingUnit);
        invoice.SetNote(cmd.Note);

        EnsureDiscountAllowed(invoice, approver);

        var payments = cmd.Payments.Select(p => new PaymentInput(p.Method, new Money(p.Amount))).ToList();
        var creditApprover = approver?.Can(Permission.ApproveOverCreditLimit) == true ? approver.Id : (Guid?)null;
        if (creditApprover is null && user.Can(Permission.ApproveOverCreditLimit)) creditApprover = user.UserId;
        var creditCheck = customer.IsWalkIn
            ? cmd.Delivery is null ? CreditCheck.WalkIn : new CreditCheck(true, invoice.Total, Money.Zero, false) // khách lẻ trả khi nhận hàng
            : await credit.GetCreditCheckAsync(customer, DateOnly.FromDateTime(now), creditApprover, ct);

        var paidTotal = new Money(Math.Min(payments.Sum(p => p.Amount.Amount), invoice.Total.Amount));
        var (violation, message) = creditCheck.Evaluate(invoice.Total - paidTotal);
        if (violation is CreditViolation.OverLimit or CreditViolation.OverdueDebt && creditCheck.ApprovedBy is null)
            throw new ApprovalRequiredException(message);

        if (!customer.IsWalkIn && !user.Can(Permission.SellOnCredit) && payments.Sum(p => p.Amount.Amount) < invoice.Total.Amount)
            throw new ForbiddenException("Bạn không có quyền bán nợ.");

        var number = await numbers.NextAsync(DocumentType.SalesInvoice, now, ct);
        invoice.Complete(number, payments, creditCheck, shift.Id, now);
        invoices.Add(invoice);

        if (cmd.Delivery is { PlanAllNow: true } plan)
        {
            var cod = customer.IsWalkIn ? invoice.DebtAmount.Amount : 0;
            deliveries.Add(await DeliveryPlanning.PlanAsync(invoice, invoice.Lines.ToDictionary(l => l.Id, l => l.Quantity.Value),
                invoice.Lines.Select(l => new DeliveryLineInput(l.Id, l.Quantity.Value)).ToList(), plan.Details, cod, numbers, user.UserId, now, ct));
        }

        if (cmd.QuotationId is { } quotationId)
        {
            var quotation = await quotations.FindAsync(quotationId, ct) ?? throw new NotFoundException("báo giá", quotationId);
            if (quotation.CustomerId != customer.Id) throw new DomainException("Khách trên đơn khác khách trên báo giá.");
            quotation.MarkConverted(invoice.Id, number, now);
        }

        return new CheckoutResult(invoice.Id, number, invoice.Total.Amount, invoice.PaidAmount.Amount, invoice.DebtAmount.Amount);
    }

    private async Task AddLinesAsync(SalesInvoice invoice, Customer customer, IReadOnlyList<CheckoutLine> lines, DateTime now, CancellationToken ct)
    {
        foreach (var (item, discount) in await lineResolver.ResolveAsync(customer, lines, now, ct))
        {
            var added = invoice.AddLine(item);
            if (discount.IsPositive) invoice.ApplyLineDiscount(added.Id, discount);
        }
    }

    private void EnsureDiscountAllowed(SalesInvoice invoice, User? approver)
    {
        var percent = invoice.TotalDiscountPercent();
        if (percent <= 0) return;
        if (user.Can(Permission.ApproveOverLimitDiscount) || percent <= user.MaxDiscountPercent) return;
        if (approver?.Can(Permission.ApproveOverLimitDiscount) == true) return;
        throw new ApprovalRequiredException($"Giảm {percent:0.#}% vượt ngưỡng {user.MaxDiscountPercent:0.#}% của bạn, cần chủ cửa hàng duyệt.");
    }

}

/// <summary>Tra tên, đơn vị, giá bán hiệu lực cho các dòng hàng (dùng chung cho bán hàng và báo giá).</summary>
internal sealed class SaleLineResolver(IProductRepository products, IPricingReadService pricing)
{
    public async Task<IReadOnlyList<(SaleLineItem Item, Money Discount)>> ResolveAsync(Customer customer, IReadOnlyList<CheckoutLine> lines,
        DateTime now, CancellationToken ct)
    {
        var productMap = (await products.GetManyAsync(lines.Select(l => l.ProductId).Distinct(), ct)).ToDictionary(p => p.Id);
        var priceMap = await pricing.GetEffectivePricesAsync(customer, lines.Select(l => l.ProductUnitId).Distinct().ToList(), now, ct);
        var result = new List<(SaleLineItem, Money)>(lines.Count);
        foreach (var line in lines)
        {
            if (!productMap.TryGetValue(line.ProductId, out var product)) throw new NotFoundException("mặt hàng", line.ProductId);
            if (product.IsDiscontinued) throw new DomainException($"{product.Name} đã ngưng kinh doanh.");
            var unit = product.GetUnit(line.ProductUnitId);

            priceMap.TryGetValue(unit.Id, out var p);
            var resolved = PriceResolver.Resolve(ToMoney(p?.CustomerPrice), ToMoney(p?.TierPrice), ToMoney(p?.RetailPrice));
            ResolvedPrice price = line.UnitPriceOverride is { } manual
                ? new(new Money(manual), PriceSource.Manual)
                : resolved ?? throw new DomainException($"{product.Name} ({unit.Name}) chưa có giá bán. Hãy nhập giá.");

            result.Add((new SaleLineItem(product.Id, unit.Id, product.Name, unit.Name, unit.Factor, line.Quantity, price.Price, price.Source),
                new Money(line.LineDiscount)));
        }
        return result;
    }

    private static Money? ToMoney(long? amount) => amount is { } a ? new Money(a) : null;
}
