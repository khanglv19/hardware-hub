using HardwareHub.Application.Abstractions;
using HardwareHub.Application.Abstractions.Messaging;
using HardwareHub.Application.Abstractions.Persistence;
using HardwareHub.Application.Abstractions.Services;
using HardwareHub.Application.Behaviors;
using HardwareHub.Domain.Common;
using HardwareHub.Domain.Debts;
using HardwareHub.Domain.Identity;
using HardwareHub.Domain.Sales;

namespace HardwareHub.Application.Sales;

// ---------- DTO ----------

public sealed record AwaitingDeliveryItem(Guid InvoiceId, string InvoiceNumber, DateTime CompletedAt, string CustomerName, string? Address,
    string? ReceiverName, long Total, long Debt, int OpenNotes);

public sealed record DeliverableLineDto(Guid InvoiceLineId, string ProductName, string UnitName, decimal Ordered, decimal Delivered,
    decimal InProgress)
{
    public decimal Remaining => Ordered - Delivered - InProgress;
}

public sealed record DeliverableInvoiceDto(Guid InvoiceId, string InvoiceNumber, Guid CustomerId, string CustomerName, bool IsWalkIn,
    string? DefaultAddress, string? Phone, string? ReceiverName, long Debt, long CodPlanned, IReadOnlyList<DeliverableLineDto> Lines);

public sealed record DeliveryListItem(Guid Id, string Number, DateTime CreatedAt, DateTime? ScheduledAt, string InvoiceNumber, string CustomerName,
    string Address, string? DriverName, string? Vehicle, DeliveryStatus Status, long CodAmount, long CollectedAmount);

public sealed record DeliveryLineDto(Guid Id, string ProductName, string UnitName, decimal Quantity, decimal? DeliveredQuantity);

public sealed record DeliveryDetailDto(Guid Id, string Number, DateTime CreatedAt, DeliveryStatus Status, Guid InvoiceId, string InvoiceNumber,
    string CustomerName, string? CustomerPhone, string Address, string? ReceiverName, string? ReceiverPhone, DateTime? ScheduledAt,
    string? Vehicle, string? DriverName, long CodAmount, long CollectedAmount, DateTime? DispatchedAt, DateTime? DeliveredAt, string? Note,
    IReadOnlyList<DeliveryLineDto> Lines);

public interface IDeliveryReadService
{
    Task<IReadOnlyList<AwaitingDeliveryItem>> ListAwaitingAsync(CancellationToken ct);
    Task<DeliverableInvoiceDto?> GetDeliverableAsync(Guid invoiceId, CancellationToken ct);
    Task<IReadOnlyList<DeliveryListItem>> SearchAsync(DateTime from, DateTime to, string[] terms, DeliveryStatus? status, CancellationToken ct);
    Task<DeliveryDetailDto?> GetAsync(Guid id, CancellationToken ct);
}

// ---------- Truy vấn ----------

public sealed record ListAwaitingDeliveryQuery : IQuery<IReadOnlyList<AwaitingDeliveryItem>>;

internal sealed class ListAwaitingDeliveryHandler(IDeliveryReadService reader) : IQueryHandler<ListAwaitingDeliveryQuery, IReadOnlyList<AwaitingDeliveryItem>>
{
    public Task<IReadOnlyList<AwaitingDeliveryItem>> HandleAsync(ListAwaitingDeliveryQuery q, CancellationToken ct) => reader.ListAwaitingAsync(ct);
}

public sealed record GetDeliverableInvoiceQuery(Guid InvoiceId) : IQuery<DeliverableInvoiceDto>;

internal sealed class GetDeliverableInvoiceHandler(IDeliveryReadService reader) : IQueryHandler<GetDeliverableInvoiceQuery, DeliverableInvoiceDto>
{
    public async Task<DeliverableInvoiceDto> HandleAsync(GetDeliverableInvoiceQuery q, CancellationToken ct) =>
        await reader.GetDeliverableAsync(q.InvoiceId, ct) ?? throw new NotFoundException("hóa đơn giao hàng", q.InvoiceId);
}

public sealed record SearchDeliveriesQuery(DateOnly From, DateOnly To, string? Text = null, DeliveryStatus? Status = null) : IQuery<IReadOnlyList<DeliveryListItem>>;

internal sealed class SearchDeliveriesHandler(IDeliveryReadService reader) : IQueryHandler<SearchDeliveriesQuery, IReadOnlyList<DeliveryListItem>>
{
    public Task<IReadOnlyList<DeliveryListItem>> HandleAsync(SearchDeliveriesQuery q, CancellationToken ct) =>
        reader.SearchAsync(q.From.ToDateTime(TimeOnly.MinValue), q.To.AddDays(1).ToDateTime(TimeOnly.MinValue), SearchTerms.Split(q.Text), q.Status, ct);
}

public sealed record GetDeliveryQuery(Guid Id) : IQuery<DeliveryDetailDto>;

internal sealed class GetDeliveryHandler(IDeliveryReadService reader) : IQueryHandler<GetDeliveryQuery, DeliveryDetailDto>
{
    public async Task<DeliveryDetailDto> HandleAsync(GetDeliveryQuery q, CancellationToken ct) =>
        await reader.GetAsync(q.Id, ct) ?? throw new NotFoundException("phiếu giao", q.Id);
}

// ---------- Lệnh ----------

public sealed record DeliveryLineInput(Guid InvoiceLineId, decimal Quantity);

/// <summary>Lập phiếu giao cho một đợt: chọn hàng và số lượng còn chờ giao của hóa đơn.</summary>
public sealed record PlanDeliveryCommand(Guid InvoiceId, IReadOnlyList<DeliveryLineInput> Lines, DeliveryDetails Details, long CodAmount = 0)
    : ICommand<DeliveryPlanned>, IRequirePermission, IValidatable
{
    public Permission RequiredPermission => Permission.ManageDeliveries;

    public IEnumerable<string> Validate()
    {
        if (Lines.All(l => l.Quantity <= 0)) yield return "Phiếu giao chưa có hàng.";
        if (Lines.Any(l => l.Quantity < 0)) yield return "Số lượng không được âm.";
        if (string.IsNullOrWhiteSpace(Details.Address)) yield return "Nhập địa chỉ giao.";
        if (CodAmount < 0) yield return "Tiền thu hộ không được âm.";
    }
}

public sealed record DeliveryPlanned(Guid Id, string Number);

internal sealed class PlanDeliveryHandler(
    IRepository<SalesInvoice> invoices,
    IRepository<DeliveryNote> notes,
    IDeliveryReadService reader,
    IDocumentNumberGenerator numbers,
    ICurrentUser user,
    IClock clock) : ICommandHandler<PlanDeliveryCommand, DeliveryPlanned>
{
    public async Task<DeliveryPlanned> HandleAsync(PlanDeliveryCommand cmd, CancellationToken ct)
    {
        var invoice = await invoices.FindAsync(cmd.InvoiceId, ct) ?? throw new NotFoundException("hóa đơn", cmd.InvoiceId);
        var plan = await reader.GetDeliverableAsync(invoice.Id, ct) ?? throw new NotFoundException("hóa đơn", cmd.InvoiceId);
        var note = await DeliveryPlanning.PlanAsync(invoice, plan.Lines.ToDictionary(l => l.InvoiceLineId, l => l.Remaining), cmd.Lines,
            cmd.Details, cmd.CodAmount, numbers, user.UserId, clock.Now, ct);
        notes.Add(note);
        return new DeliveryPlanned(note.Id, note.Number);
    }
}

internal static class DeliveryPlanning
{
    public static async Task<DeliveryNote> PlanAsync(SalesInvoice invoice, IReadOnlyDictionary<Guid, decimal> remaining,
        IReadOnlyList<DeliveryLineInput> lines, DeliveryDetails details, long cod, IDocumentNumberGenerator numbers, Guid userId, DateTime now,
        CancellationToken ct)
    {
        if (!invoice.ForDelivery || invoice.Status != SalesInvoiceStatus.Completed)
            throw new DomainException("Hóa đơn này không phải đơn giao hàng hoặc chưa chốt/đã hủy.");
        var items = new List<DeliveryItem>();
        foreach (var input in lines.Where(l => l.Quantity > 0))
        {
            var line = invoice.Lines.SingleOrDefault(l => l.Id == input.InvoiceLineId) ?? throw new DomainException("Dòng hàng không thuộc hóa đơn.");
            var left = remaining.GetValueOrDefault(line.Id);
            if (input.Quantity > left)
                throw new DomainException($"{line.ProductName}: chỉ còn {left:0.###} {line.UnitName} chờ giao.");
            items.Add(new DeliveryItem(line.Id, line.ProductId, line.ProductName, line.UnitName, line.ConversionFactor, input.Quantity));
        }
        var number = await numbers.NextAsync(DocumentType.Delivery, now, ct);
        return DeliveryNote.Plan(number, invoice.Id, invoice.Number!, invoice.CustomerId, items, details, new Money(cod), userId, now);
    }
}

public sealed record UpdateDeliveryCommand(Guid Id, DeliveryDetails Details) : ICommand<Unit>, IRequirePermission
{
    public Permission RequiredPermission => Permission.ManageDeliveries;
}

internal sealed class UpdateDeliveryHandler(IRepository<DeliveryNote> notes) : ICommandHandler<UpdateDeliveryCommand, Unit>
{
    public async Task<Unit> HandleAsync(UpdateDeliveryCommand cmd, CancellationToken ct)
    {
        var note = await notes.FindAsync(cmd.Id, ct) ?? throw new NotFoundException("phiếu giao", cmd.Id);
        note.SetDetails(cmd.Details);
        return Unit.Value;
    }
}

/// <summary>Kho soạn xong, xe chạy: phiếu sang "Đang giao", trừ kho.</summary>
public sealed record DispatchDeliveryCommand(Guid Id) : ICommand<Unit>, IRequirePermission
{
    public Permission RequiredPermission => Permission.ManageDeliveries;
}

internal sealed class DispatchDeliveryHandler(IRepository<DeliveryNote> notes, IClock clock) : ICommandHandler<DispatchDeliveryCommand, Unit>
{
    public async Task<Unit> HandleAsync(DispatchDeliveryCommand cmd, CancellationToken ct)
    {
        var note = await notes.FindAsync(cmd.Id, ct) ?? throw new NotFoundException("phiếu giao", cmd.Id);
        note.Dispatch(clock.Now);
        return Unit.Value;
    }
}

/// <summary>
/// Tài xế về nộp phiếu và tiền: ghi số thực giao (dòng không ghi = giao đủ) và tiền thu hộ.
/// Tiền thu hộ vào quỹ ca của người nhận tiền và trừ vào nợ của hóa đơn.
/// </summary>
public sealed record ConfirmDeliveryCommand(Guid Id, IReadOnlyList<DeliveryLineInput> Delivered, long Collected = 0)
    : ICommand<Unit>, IRequirePermission, IValidatable
{
    public Permission RequiredPermission => Permission.ManageDeliveries;

    public IEnumerable<string> Validate()
    {
        if (Collected < 0) yield return "Tiền thu hộ không được âm.";
    }
}

internal sealed class ConfirmDeliveryHandler(IRepository<DeliveryNote> notes, IShiftRepository shifts, ICurrentUser user, IClock clock)
    : ICommandHandler<ConfirmDeliveryCommand, Unit>
{
    public async Task<Unit> HandleAsync(ConfirmDeliveryCommand cmd, CancellationToken ct)
    {
        var note = await notes.FindAsync(cmd.Id, ct) ?? throw new NotFoundException("phiếu giao", cmd.Id);
        var shift = await shifts.GetOpenShiftAsync(user.UserId, ct);
        if (cmd.Collected > 0 && shift is null) throw new DomainException("Nhận tiền thu hộ cần mở ca trước.");
        note.ConfirmDelivered(cmd.Delivered.ToDictionary(l => l.InvoiceLineId, l => l.Quantity), new Money(cmd.Collected), shift?.Id,
            user.UserId, clock.Now);
        return Unit.Value;
    }
}

public sealed record CancelDeliveryCommand(Guid Id) : ICommand<Unit>, IRequirePermission
{
    public Permission RequiredPermission => Permission.ManageDeliveries;
}

internal sealed class CancelDeliveryHandler(IRepository<DeliveryNote> notes) : ICommandHandler<CancelDeliveryCommand, Unit>
{
    public async Task<Unit> HandleAsync(CancelDeliveryCommand cmd, CancellationToken ct)
    {
        var note = await notes.FindAsync(cmd.Id, ct) ?? throw new NotFoundException("phiếu giao", cmd.Id);
        note.Cancel();
        return Unit.Value;
    }
}

// ---------- Phản ứng sự kiện ----------

/// <summary>Tiền tài xế thu hộ: lập phiếu thu trừ vào nợ của chính hóa đơn đó trước; phiếu thu vào quỹ ca.</summary>
internal sealed class CollectCashOnDelivery(IDebtRepository debts, IDocumentNumberGenerator numbers) : IDomainEventHandler<DeliveryCompleted>
{
    public async Task HandleAsync(DeliveryCompleted e, CancellationToken ct)
    {
        if (!e.Collected.IsPositive) return;
        var open = await debts.GetOpenItemsAsync(PartyType.Customer, e.CustomerId, ct);
        var own = open.FirstOrDefault(i => i.SourceDocumentId == e.InvoiceId);
        var number = await numbers.NextAsync(DocumentType.CustomerReceipt, e.OccurredAt, ct);
        debts.AddPayment(DebtPayment.Record(number, PartyType.Customer, e.CustomerId, e.Collected, PaymentMethod.Cash, open, e.ConfirmedBy,
            e.OccurredAt, e.ShiftId, own is null ? null : [own.Id, .. open.Where(i => i.Id != own.Id).Select(i => i.Id)], "Thu hộ " + e.Number));
    }
}

/// <summary>Hủy hóa đơn giao hàng: hủy luôn các phiếu giao chưa xong (kho được hoàn theo hóa đơn).</summary>
internal sealed class CancelDeliveriesOnSaleCancelled(IDeliveryRepository notes) : IDomainEventHandler<SaleCancelled>
{
    public async Task HandleAsync(SaleCancelled e, CancellationToken ct)
    {
        foreach (var note in await notes.GetByInvoiceAsync(e.InvoiceId, ct)) note.CancelWithInvoice();
    }
}

public interface IDeliveryRepository
{
    Task<IReadOnlyList<DeliveryNote>> GetByInvoiceAsync(Guid invoiceId, CancellationToken ct);
}
