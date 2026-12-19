using HardwareHub.Application.Abstractions;
using HardwareHub.Application.Abstractions.Messaging;
using HardwareHub.Application.Abstractions.Persistence;
using HardwareHub.Application.Abstractions.Services;
using HardwareHub.Application.Behaviors;
using HardwareHub.Domain.Common;
using HardwareHub.Domain.Identity;
using HardwareHub.Domain.Inventory;
using HardwareHub.Domain.Purchasing;
using HardwareHub.Domain.Sales;

namespace HardwareHub.Application.Sales;

// ---------- Đọc ----------

/// <param name="Delivered">Đơn giao hàng: số khách đã thực nhận; đơn bán tại quầy: null.</param>
public sealed record ReturnableLineDto(Guid InvoiceLineId, Guid ProductId, string ProductName, string UnitName,
    decimal Sold, decimal Returned, decimal Remaining, decimal RefundUnitPrice, decimal? Delivered = null);

public sealed record ReturnableInvoiceDto(Guid InvoiceId, string Number, DateTime CompletedAt, Guid CustomerId, string CustomerName,
    bool IsWalkIn, long CustomerDebt, IReadOnlyList<ReturnableLineDto> Lines);

public sealed record ReturnListItem(Guid Id, string Number, DateTime ReturnedAt, string PartyName, string? SourceNumber,
    long GoodsAmount, long Fee, long Refund, RefundMethod Method, string? Reason, bool IsSupplier);

public interface IReturnReadService
{
    Task<IReadOnlyDictionary<Guid, Quantity>> GetReturnedByInvoiceLineAsync(Guid invoiceId, CancellationToken ct);
    /// <summary>Số khách đã thực nhận theo từng dòng hóa đơn, cộng các phiếu giao đã xác nhận.</summary>
    Task<IReadOnlyDictionary<Guid, Quantity>> GetDeliveredByInvoiceLineAsync(Guid invoiceId, CancellationToken ct);
    Task<ReturnableInvoiceDto?> GetReturnableAsync(Guid invoiceId, CancellationToken ct);
    Task<IReadOnlyList<ReturnListItem>> SearchAsync(DateTime from, DateTime to, CancellationToken ct);
}

public sealed record GetReturnableInvoiceQuery(Guid InvoiceId) : IQuery<ReturnableInvoiceDto>;

internal sealed class GetReturnableInvoiceHandler(IReturnReadService reader) : IQueryHandler<GetReturnableInvoiceQuery, ReturnableInvoiceDto>
{
    public async Task<ReturnableInvoiceDto> HandleAsync(GetReturnableInvoiceQuery q, CancellationToken ct) =>
        await reader.GetReturnableAsync(q.InvoiceId, ct) ?? throw new NotFoundException("hóa đơn đã hoàn tất", q.InvoiceId);
}

public sealed record SearchReturnsQuery(DateOnly From, DateOnly To) : IQuery<IReadOnlyList<ReturnListItem>>;

internal sealed class SearchReturnsHandler(IReturnReadService reader) : IQueryHandler<SearchReturnsQuery, IReadOnlyList<ReturnListItem>>
{
    public Task<IReadOnlyList<ReturnListItem>> HandleAsync(SearchReturnsQuery q, CancellationToken ct) =>
        reader.SearchAsync(q.From.ToDateTime(TimeOnly.MinValue), q.To.AddDays(1).ToDateTime(TimeOnly.MinValue), ct);
}

// ---------- Khách trả hàng ----------

public sealed record ReturnLineRequest(Guid InvoiceLineId, decimal Quantity, bool Restock = true);

/// <summary>Dòng trả khi không có hóa đơn: giá do người lập nhập.</summary>
public sealed record FreeReturnLine(Guid ProductId, Guid ProductUnitId, decimal Quantity, long UnitPrice, bool Restock = true);

public sealed record CreateSalesReturnCommand(
    Guid? InvoiceId,
    Guid? CustomerId,
    IReadOnlyList<ReturnLineRequest> Lines,
    IReadOnlyList<FreeReturnLine>? FreeLines,
    long Fee,
    RefundMethod Method,
    string? Reason,
    ApprovalCredentials? Approval = null) : ICommand<SalesReturnResult>, IRequirePermission, IValidatable
{
    public Permission RequiredPermission => Permission.SellAtCounter;

    public IEnumerable<string> Validate()
    {
        if (InvoiceId is null && CustomerId is null) yield return "Chọn hóa đơn gốc hoặc khách trả hàng.";
        if (InvoiceId is null && string.IsNullOrWhiteSpace(Reason)) yield return "Trả hàng không có hóa đơn cần ghi lý do.";
        if (Fee < 0) yield return "Phí trả hàng không được âm.";
        if (Lines.All(l => l.Quantity <= 0) && (FreeLines ?? []).All(l => l.Quantity <= 0)) yield return "Chưa chọn hàng trả.";
    }
}

public sealed record SalesReturnResult(Guid Id, string Number, long Refund, RefundMethod Method);

internal sealed class CreateSalesReturnHandler(
    IRepository<SalesInvoice> invoices,
    IRepository<SalesReturn> returns,
    IReturnReadService reader,
    ICustomerRepository customers,
    IProductRepository products,
    IShiftRepository shifts,
    IDebtRepository debts,
    IDocumentNumberGenerator numbers,
    IApprovalService approvals,
    ICurrentUser user,
    IClock clock) : ICommandHandler<CreateSalesReturnCommand, SalesReturnResult>
{
    public async Task<SalesReturnResult> HandleAsync(CreateSalesReturnCommand cmd, CancellationToken ct)
    {
        var now = clock.Now;
        var walkIn = await customers.GetWalkInAsync(ct);
        var shift = await shifts.GetOpenShiftAsync(user.UserId, ct);
        if (cmd.Method != RefundMethod.DebtCredit && shift is null)
            throw new DomainException("Cần mở ca để ghi khoản hoàn tiền trả hàng.");

        var number = await numbers.NextAsync(DocumentType.SalesReturn, now, ct);
        SalesReturn ret;
        if (cmd.InvoiceId is { } invoiceId)
        {
            var invoice = await invoices.FindAsync(invoiceId, ct) ?? throw new NotFoundException("hóa đơn", invoiceId);
            // Thu ngân nhận trả trong ngày; hóa đơn ngày trước cần chủ duyệt
            var sameDay = invoice.CompletedAt?.Date == now.Date;
            if (!sameDay) await RequireApprovalAsync(cmd.Approval, "Hóa đơn của ngày trước, cần chủ cửa hàng duyệt trả hàng.", ct);
            var already = await reader.GetReturnedByInvoiceLineAsync(invoice.Id, ct);
            var delivered = invoice.ForDelivery ? await reader.GetDeliveredByInvoiceLineAsync(invoice.Id, ct) : null;
            ret = SalesReturn.ForInvoice(number, invoice,
                cmd.Lines.Select(l => new ReturnRequestLine(l.InvoiceLineId, l.Quantity, l.Restock)).ToList(),
                already, new Money(cmd.Fee), cmd.Method, user.UserId, shift?.Id, now, cmd.Reason, delivered);
        }
        else
        {
            var approver = await RequireApprovalAsync(cmd.Approval, "Trả hàng không có hóa đơn cần chủ cửa hàng duyệt.", ct);
            var free = cmd.FreeLines ?? [];
            var map = (await products.GetManyAsync(free.Select(l => l.ProductId).Distinct(), ct)).ToDictionary(p => p.Id);
            var lines = free.Select(l =>
            {
                var p = map.GetValueOrDefault(l.ProductId) ?? throw new NotFoundException("mặt hàng", l.ProductId);
                var u = p.GetUnit(l.ProductUnitId);
                return new ReturnFreeLine(p.Id, u.Id, p.Name, u.Name, u.Factor, l.Quantity, new Money(l.UnitPrice), l.Restock);
            }).ToList();
            ret = SalesReturn.WithoutInvoice(number, cmd.CustomerId!.Value, lines, new Money(cmd.Fee), cmd.Method, user.UserId, approver,
                shift?.Id, now, cmd.Reason!);
        }

        if (cmd.Method == RefundMethod.DebtCredit)
        {
            if (ret.CustomerId == walkIn.Id) throw new DomainException("Khách lẻ không có công nợ, chọn hoàn tiền mặt hoặc chuyển khoản.");
            var open = await debts.GetOpenItemsAsync(Domain.Debts.PartyType.Customer, ret.CustomerId, ct);
            var owed = open.Aggregate(Money.Zero, (s, i) => s + i.Outstanding);
            if (ret.RefundAmount > owed)
                throw new DomainException($"Khách đang nợ {owed}, ít hơn tiền hoàn {ret.RefundAmount}. Chọn hoàn tiền mặt hoặc chuyển khoản.");
        }

        returns.Add(ret);
        return new SalesReturnResult(ret.Id, ret.Number, ret.RefundAmount.Amount, ret.RefundMethod);
    }

    private async Task<Guid> RequireApprovalAsync(ApprovalCredentials? approval, string message, CancellationToken ct)
    {
        if (user.Can(Permission.CancelCompletedInvoice)) return user.UserId;
        if (approval is null) throw new ApprovalRequiredException(message);
        var approver = await approvals.VerifyAsync(approval, ct);
        if (!approver.Can(Permission.CancelCompletedInvoice)) throw new ForbiddenException("Tài khoản duyệt không có quyền duyệt trả hàng.");
        return approver.Id;
    }
}

// ---------- Trả hàng nhà cung cấp ----------

public sealed record SupplierReturnLine(Guid ProductId, Guid ProductUnitId, decimal Quantity, long UnitCost);

public sealed record CreatePurchaseReturnCommand(Guid SupplierId, Guid? ReceiptId, IReadOnlyList<SupplierReturnLine> Lines,
    RefundMethod Method, string Reason) : ICommand<SalesReturnResult>, IRequirePermission, IValidatable
{
    public Permission RequiredPermission => Permission.ReceiveGoods;

    public IEnumerable<string> Validate()
    {
        if (string.IsNullOrWhiteSpace(Reason)) yield return "Cần ghi lý do trả hàng nhà cung cấp.";
        if (Lines.All(l => l.Quantity <= 0)) yield return "Chưa chọn hàng trả.";
        if (Lines.Any(l => l.UnitCost < 0)) yield return "Giá trả không được âm.";
    }
}

internal sealed class CreatePurchaseReturnHandler(
    ISupplierRepository suppliers,
    IRepository<PurchaseReceipt> receipts,
    IRepository<PurchaseReturn> returns,
    IProductRepository products,
    IShiftRepository shifts,
    IDebtRepository debts,
    IDocumentNumberGenerator numbers,
    ICurrentUser user,
    IClock clock) : ICommandHandler<CreatePurchaseReturnCommand, SalesReturnResult>
{
    public async Task<SalesReturnResult> HandleAsync(CreatePurchaseReturnCommand cmd, CancellationToken ct)
    {
        var now = clock.Now;
        var supplier = await suppliers.FindAsync(cmd.SupplierId, ct) ?? throw new NotFoundException("nhà cung cấp", cmd.SupplierId);
        DocumentRef? receiptRef = null;
        if (cmd.ReceiptId is { } rid)
        {
            var receipt = await receipts.FindAsync(rid, ct) ?? throw new NotFoundException("phiếu nhập", rid);
            if (receipt.SupplierId != supplier.Id) throw new DomainException("Phiếu nhập không thuộc nhà cung cấp này.");
            receiptRef = new DocumentRef(receipt.Id, receipt.Number!);
        }
        var shift = await shifts.GetOpenShiftAsync(user.UserId, ct);
        if (cmd.Method != RefundMethod.DebtCredit && shift is null)
            throw new DomainException("Cần mở ca để ghi khoản nhà cung cấp hoàn tiền.");

        var map = (await products.GetManyAsync(cmd.Lines.Select(l => l.ProductId).Distinct(), ct)).ToDictionary(p => p.Id);
        var lines = cmd.Lines.Where(l => l.Quantity > 0).Select(l =>
        {
            var p = map.GetValueOrDefault(l.ProductId) ?? throw new NotFoundException("mặt hàng", l.ProductId);
            var u = p.GetUnit(l.ProductUnitId);
            return new PurchaseReturnInput(p.Id, u.Id, p.Name, u.Name, u.Factor, l.Quantity, new Money(l.UnitCost));
        }).ToList();

        var number = await numbers.NextAsync(DocumentType.PurchaseReturn, now, ct);
        var ret = PurchaseReturn.Create(number, supplier.Id, receiptRef, lines, cmd.Method, user.UserId, shift?.Id, now, cmd.Reason);

        if (cmd.Method == RefundMethod.DebtCredit)
        {
            var open = await debts.GetOpenItemsAsync(Domain.Debts.PartyType.Supplier, supplier.Id, ct);
            var owed = open.Aggregate(Money.Zero, (s, i) => s + i.Outstanding);
            if (ret.Total > owed)
                throw new DomainException($"Cửa hàng chỉ đang nợ NCC {owed}, ít hơn giá trị trả {ret.Total}. Chọn NCC hoàn tiền mặt hoặc chuyển khoản.");
        }
        returns.Add(ret);
        return new SalesReturnResult(ret.Id, ret.Number, ret.Total.Amount, ret.RefundMethod);
    }
}
