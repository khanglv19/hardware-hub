using HardwareHub.Application.Abstractions;
using HardwareHub.Application.Abstractions.Messaging;
using HardwareHub.Application.Abstractions.Persistence;
using HardwareHub.Application.Settings;
using HardwareHub.Domain.Common;
using HardwareHub.Domain.Pricing;
using HardwareHub.Domain.Sales;

namespace HardwareHub.Application.Sales;

/// <param name="Price">Giá thu ngân bán: đã áp khuyến mãi và làm tròn.</param>
/// <param name="RegularPrice">Giá khi không có khuyến mãi, cũng đã làm tròn.</param>
public sealed record SalePrice(long Price, PriceSource Source, long RegularPrice = 0, string? PromotionName = null, DateOnly? PromotionEnds = null);

/// <summary>Giá gợi ý cho từng đơn vị hàng theo khách đang chọn (giá riêng → giá nhóm → giá lẻ).</summary>
public sealed record GetSalePricesQuery(Guid? CustomerId, IReadOnlyList<Guid> ProductUnitIds) : IQuery<IReadOnlyDictionary<Guid, SalePrice>>;

internal sealed class GetSalePricesHandler(ICustomerRepository customers, IPricingReadService pricing, IStoreSettings settings, IClock clock)
    : IQueryHandler<GetSalePricesQuery, IReadOnlyDictionary<Guid, SalePrice>>
{
    public async Task<IReadOnlyDictionary<Guid, SalePrice>> HandleAsync(GetSalePricesQuery q, CancellationToken ct)
    {
        var customer = q.CustomerId is { } id
            ? await customers.FindAsync(id, ct) ?? throw new NotFoundException("khách hàng", id)
            : await customers.GetWalkInAsync(ct);
        var prices = await pricing.GetEffectivePricesAsync(customer, q.ProductUnitIds, clock.Now, ct);

        var rounding = (await settings.GetStoreAsync(ct)).Rounding();

        var result = new Dictionary<Guid, SalePrice>();
        foreach (var (unitId, p) in prices)
        {
            if (p.Resolve(rounding) is { } price) result[unitId] = price;
        }
        return result;
    }
}

public sealed record CustomerCreditDto(bool CanBuyOnCredit, long CreditLimit, long CurrentDebt, long Remaining, bool HasOverdue, int? OldestDebtDays);

public sealed record GetCustomerCreditQuery(Guid CustomerId) : IQuery<CustomerCreditDto>;

internal sealed class GetCustomerCreditHandler(ICustomerRepository customers, ICreditReadService credit, IClock clock)
    : IQueryHandler<GetCustomerCreditQuery, CustomerCreditDto>
{
    public async Task<CustomerCreditDto> HandleAsync(GetCustomerCreditQuery q, CancellationToken ct)
    {
        var customer = await customers.FindAsync(q.CustomerId, ct) ?? throw new NotFoundException("khách hàng", q.CustomerId);
        var check = await credit.GetCreditCheckAsync(customer, clock.Today, null, ct);
        var oldest = await credit.GetOldestOpenDebtDateAsync(customer.Id, ct);
        return new CustomerCreditDto(check.CustomerCanBuyOnCredit, check.CreditLimit.Amount, check.CurrentDebt.Amount,
            check.Remaining.Amount, check.HasOverdueDebt, oldest is { } d ? (clock.Today.DayNumber - DateOnly.FromDateTime(d).DayNumber) : null);
    }
}

public sealed record InvoiceLineDto(string ProductName, string UnitName, decimal Quantity, decimal BaseQuantity, long UnitPrice, long Discount, long Amount);

public sealed record InvoicePaymentDto(PaymentMethod Method, long Amount);

public sealed record InvoiceDetailDto(
    Guid Id, string? Number, DateTime CreatedAt, DateTime? CompletedAt, SalesInvoiceStatus Status,
    Guid CustomerId, string CustomerName, string? CustomerPhone, string? CustomerAddress, bool IsWalkIn,
    string? ProjectName, string? ReceiverName, string CashierName,
    IReadOnlyList<InvoiceLineDto> Lines, IReadOnlyList<InvoicePaymentDto> Payments,
    long Subtotal, long LineDiscounts, long OrderDiscount, long RoundingDiscount, long Total, long Paid, long Debt,
    long PreviousDebt, long TotalDebtAfter, string? CancelReason,
    DateTime? CancelledAt = null, string? CancelledBy = null, RefundSource? RefundedFrom = null, int PrintCount = 0);

public sealed record InvoiceListItem(Guid Id, string? Number, DateTime? CompletedAt, string CustomerName, long Total, long Paid, long Debt, SalesInvoiceStatus Status, string CashierName);

public interface ISalesReadService
{
    Task<InvoiceDetailDto?> GetInvoiceAsync(Guid id, CancellationToken ct);
    Task<IReadOnlyList<InvoiceListItem>> SearchInvoicesAsync(DateOnly from, DateOnly to, Guid? customerId, string? number, int take, CancellationToken ct);
}

public sealed record GetInvoiceQuery(Guid Id) : IQuery<InvoiceDetailDto?>;

internal sealed class GetInvoiceHandler(ISalesReadService reader) : IQueryHandler<GetInvoiceQuery, InvoiceDetailDto?>
{
    public Task<InvoiceDetailDto?> HandleAsync(GetInvoiceQuery q, CancellationToken ct) => reader.GetInvoiceAsync(q.Id, ct);
}

public sealed record SearchInvoicesQuery(DateOnly From, DateOnly To, Guid? CustomerId = null, string? Number = null, int Take = 500)
    : IQuery<IReadOnlyList<InvoiceListItem>>;

internal sealed class SearchInvoicesHandler(ISalesReadService reader) : IQueryHandler<SearchInvoicesQuery, IReadOnlyList<InvoiceListItem>>
{
    public Task<IReadOnlyList<InvoiceListItem>> HandleAsync(SearchInvoicesQuery q, CancellationToken ct) =>
        reader.SearchInvoicesAsync(q.From, q.To, q.CustomerId, q.Number?.Trim(), q.Take, ct);
}
