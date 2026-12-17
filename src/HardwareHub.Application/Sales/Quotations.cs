using HardwareHub.Application.Abstractions;
using HardwareHub.Application.Abstractions.Messaging;
using HardwareHub.Application.Abstractions.Persistence;
using HardwareHub.Application.Abstractions.Services;
using HardwareHub.Application.Behaviors;
using HardwareHub.Domain.Common;
using HardwareHub.Domain.Identity;
using HardwareHub.Domain.Sales;

namespace HardwareHub.Application.Sales;

public enum QuotationState { Open, Expired, Converted, Cancelled }

public sealed record QuotationListItem(Guid Id, string Number, DateTime CreatedAt, DateOnly ValidUntil, string CustomerName, string? ContactName,
    long Total, QuotationState State, string? InvoiceNumber);

public sealed record QuotationLineDto(Guid ProductId, Guid ProductUnitId, string ProductName, string UnitName, decimal Quantity,
    long UnitPrice, long Discount, long Amount);

public sealed record QuotationDetailDto(Guid Id, string Number, DateTime CreatedAt, DateOnly ValidUntil, QuotationState State,
    Guid CustomerId, string CustomerName, string? CustomerPhone, string? CustomerAddress, bool IsWalkIn, string? ContactName,
    Guid? ProjectId, string? ProjectName, string CreatedByName, IReadOnlyList<QuotationLineDto> Lines,
    long Subtotal, long OrderDiscount, long ShippingFee, long Total, string? Note, string? InvoiceNumber);

public interface IQuotationReadService
{
    Task<IReadOnlyList<QuotationListItem>> SearchAsync(DateTime from, DateTime to, string[] terms, DateOnly today, CancellationToken ct);
    Task<QuotationDetailDto?> GetAsync(Guid id, DateOnly today, CancellationToken ct);
}

public sealed record SearchQuotationsQuery(DateOnly From, DateOnly To, string? Text = null) : IQuery<IReadOnlyList<QuotationListItem>>;

internal sealed class SearchQuotationsHandler(IQuotationReadService reader, IClock clock) : IQueryHandler<SearchQuotationsQuery, IReadOnlyList<QuotationListItem>>
{
    public Task<IReadOnlyList<QuotationListItem>> HandleAsync(SearchQuotationsQuery q, CancellationToken ct) =>
        reader.SearchAsync(q.From.ToDateTime(TimeOnly.MinValue), q.To.AddDays(1).ToDateTime(TimeOnly.MinValue), SearchTerms.Split(q.Text),
            DateOnly.FromDateTime(clock.Now), ct);
}

public sealed record GetQuotationQuery(Guid Id) : IQuery<QuotationDetailDto>;

internal sealed class GetQuotationHandler(IQuotationReadService reader, IClock clock) : IQueryHandler<GetQuotationQuery, QuotationDetailDto>
{
    public async Task<QuotationDetailDto> HandleAsync(GetQuotationQuery q, CancellationToken ct) =>
        await reader.GetAsync(q.Id, DateOnly.FromDateTime(clock.Now), ct) ?? throw new NotFoundException("báo giá", q.Id);
}

/// <summary>
/// Lập hoặc sửa báo giá. <paramref name="ValidDays"/> bỏ trống: thép/sắt 3 ngày (giá biến động), hàng khác 15 ngày.
/// </summary>
public sealed record SaveQuotationCommand(
    Guid? Id,
    Guid? CustomerId,
    IReadOnlyList<CheckoutLine> Lines,
    long OrderDiscount = 0,
    long ShippingFee = 0,
    int? ValidDays = null,
    Guid? CustomerProjectId = null,
    string? ContactName = null,
    string? Note = null) : ICommand<QuotationSaved>, IRequirePermission, IValidatable
{
    public Permission RequiredPermission => Permission.SellAtCounter;

    public IEnumerable<string> Validate()
    {
        if (Lines.Count == 0) yield return "Báo giá chưa có hàng.";
        if (Lines.Any(l => l.Quantity <= 0)) yield return "Số lượng phải lớn hơn 0.";
        if (OrderDiscount < 0 || ShippingFee < 0) yield return "Giảm giá và phí vận chuyển không được âm.";
        if (ValidDays is < 0 or > 365) yield return "Số ngày hiệu lực từ 0 đến 365.";
    }
}

public sealed record QuotationSaved(Guid Id, string Number, long Total, DateOnly ValidUntil);

internal sealed class SaveQuotationHandler(
    IRepository<Quotation> quotations,
    ICustomerRepository customers,
    IProductRepository products,
    SaleLineResolver lineResolver,
    IDocumentNumberGenerator numbers,
    ICurrentUser user,
    IClock clock) : ICommandHandler<SaveQuotationCommand, QuotationSaved>
{
    public const int SteelDays = 3;
    public const int DefaultDays = 15;

    public async Task<QuotationSaved> HandleAsync(SaveQuotationCommand cmd, CancellationToken ct)
    {
        var now = clock.Now;
        var today = DateOnly.FromDateTime(now);
        var customer = cmd.CustomerId is { } cid
            ? await customers.FindAsync(cid, ct) ?? throw new NotFoundException("khách hàng", cid)
            : await customers.GetWalkInAsync(ct);
        var items = (await lineResolver.ResolveAsync(customer, cmd.Lines, now, ct)).Select(x => new QuotedItem(x.Item, x.Discount)).ToList();

        var days = cmd.ValidDays;
        if (days is null)
        {
            var list = await products.GetManyAsync(cmd.Lines.Select(l => l.ProductId).Distinct(), ct);
            days = list.Any(p => p.SearchKey.Contains("thep") || p.SearchKey.Contains("sat ")) ? SteelDays : DefaultDays;
        }
        var validUntil = today.AddDays(days.Value);

        Quotation q;
        if (cmd.Id is { } id)
        {
            q = await quotations.FindAsync(id, ct) ?? throw new NotFoundException("báo giá", id);
            if (q.CustomerId != customer.Id) throw new DomainException("Không đổi khách của báo giá; hãy lập báo giá mới.");
            q.Revise(cmd.CustomerProjectId, cmd.ContactName, items, new Money(cmd.OrderDiscount), new Money(cmd.ShippingFee), validUntil, cmd.Note, today);
        }
        else
        {
            var number = await numbers.NextAsync(DocumentType.Quotation, now, ct);
            q = Quotation.Create(number, customer.Id, cmd.CustomerProjectId, cmd.ContactName, items, new Money(cmd.OrderDiscount),
                new Money(cmd.ShippingFee), validUntil, user.UserId, now, cmd.Note);
            quotations.Add(q);
        }
        return new QuotationSaved(q.Id, q.Number, q.Total.Amount, q.ValidUntil);
    }
}

public sealed record CancelQuotationCommand(Guid Id) : ICommand<Unit>, IRequirePermission
{
    public Permission RequiredPermission => Permission.SellAtCounter;
}

internal sealed class CancelQuotationHandler(IRepository<Quotation> quotations) : ICommandHandler<CancelQuotationCommand, Unit>
{
    public async Task<Unit> HandleAsync(CancelQuotationCommand cmd, CancellationToken ct)
    {
        var q = await quotations.FindAsync(cmd.Id, ct) ?? throw new NotFoundException("báo giá", cmd.Id);
        q.Cancel();
        return Unit.Value;
    }
}
