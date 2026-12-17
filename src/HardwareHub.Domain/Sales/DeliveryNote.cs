using HardwareHub.Domain.Common;

namespace HardwareHub.Domain.Sales;

public enum DeliveryStatus
{
    Planned = 1,    // Đã lập, kho đang soạn
    Dispatched = 2, // Đang giao: hàng đã rời kho (trừ kho lúc này)
    Delivered = 3,  // Tài xế đã nộp phiếu và tiền thu hộ
    Cancelled = 4,
}

/// <summary>
/// Phiếu giao hàng của một hóa đơn giao tận nơi. Một hóa đơn có thể giao nhiều đợt (thép trước, điện nước sau).
/// Trừ kho khi xuất giao; giao thiếu thì phần còn lại nhập lại kho và còn chờ giao đợt sau.
/// </summary>
public sealed class DeliveryNote : AggregateRoot
{
    private readonly List<DeliveryLine> _lines = [];

    public string Number { get; private set; } = null!;
    public Guid InvoiceId { get; private set; }
    public string InvoiceNumber { get; private set; } = null!;
    public Guid CustomerId { get; private set; }
    public string Address { get; private set; } = null!;
    public string? ReceiverName { get; private set; }
    public string? ReceiverPhone { get; private set; }
    public DateTime? ScheduledAt { get; private set; }
    public string? Vehicle { get; private set; }
    public string? DriverName { get; private set; }
    /// <summary>Số tiền tài xế cần thu hộ (dự kiến).</summary>
    public Money CodAmount { get; private set; }
    /// <summary>Số tiền tài xế thực nộp.</summary>
    public Money CollectedAmount { get; private set; }
    public DeliveryStatus Status { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public Guid CreatedBy { get; private set; }
    public DateTime? DispatchedAt { get; private set; }
    public DateTime? DeliveredAt { get; private set; }
    public string? Note { get; private set; }

    public IReadOnlyList<DeliveryLine> Lines => _lines;

    private DeliveryNote() { }

    public static DeliveryNote Plan(string number, Guid invoiceId, string invoiceNumber, Guid customerId, IReadOnlyList<DeliveryItem> items,
        DeliveryDetails details, Money codAmount, Guid createdBy, DateTime at)
    {
        if (items.Count == 0 || items.All(i => i.Quantity.Value <= 0)) throw new DomainException("Phiếu giao chưa có hàng.");
        var note = new DeliveryNote
        {
            Number = Guard.NotBlank(number, "Số phiếu giao"),
            InvoiceId = invoiceId,
            InvoiceNumber = invoiceNumber,
            CustomerId = customerId,
            CodAmount = Guard.NotNegative(codAmount, "Tiền thu hộ"),
            CollectedAmount = Money.Zero,
            Status = DeliveryStatus.Planned,
            CreatedAt = at,
            CreatedBy = createdBy,
        };
        note.SetDetails(details);
        foreach (var i in items.Where(i => i.Quantity.Value > 0)) note._lines.Add(DeliveryLine.Create(i));
        return note;
    }

    /// <summary>Đổi địa chỉ, giờ hẹn, xe, tài xế trước khi giao xong.</summary>
    public void SetDetails(DeliveryDetails d)
    {
        if (Status is DeliveryStatus.Delivered or DeliveryStatus.Cancelled) throw new DomainException("Phiếu giao đã xong hoặc đã hủy.");
        Address = Guard.NotBlank(d.Address, "Địa chỉ giao");
        ReceiverName = Clean(d.ReceiverName);
        ReceiverPhone = Clean(d.ReceiverPhone);
        ScheduledAt = d.ScheduledAt;
        Vehicle = Clean(d.Vehicle);
        DriverName = Clean(d.DriverName);
        Note = Clean(d.Note);
    }

    /// <summary>Kho soạn xong, xe chạy: trừ kho.</summary>
    public void Dispatch(DateTime at)
    {
        if (Status != DeliveryStatus.Planned) throw new DomainException("Chỉ xuất giao được phiếu đang soạn.");
        Status = DeliveryStatus.Dispatched;
        DispatchedAt = at;
        Raise(new DeliveryDispatched(Id, Number, InvoiceId, at, _lines.Select(l => new SoldItem(l.ProductId, l.BaseQuantity)).ToList()));
    }

    /// <summary>
    /// Tài xế về nộp phiếu: ghi số thực giao từng dòng (bỏ trống = giao đủ) và tiền thu hộ.
    /// Phần không giao được nhập lại kho.
    /// </summary>
    public void ConfirmDelivered(IReadOnlyDictionary<Guid, decimal> delivered, Money collected, Guid? shiftId, Guid confirmedBy, DateTime at)
    {
        if (Status != DeliveryStatus.Dispatched) throw new DomainException("Chỉ xác nhận được phiếu đang giao.");
        foreach (var line in _lines)
            line.SetDelivered(delivered.TryGetValue(line.Id, out var q) ? new Quantity(q) : line.Quantity);
        CollectedAmount = Guard.NotNegative(collected, "Tiền thu hộ");
        Status = DeliveryStatus.Delivered;
        DeliveredAt = at;
        Raise(new DeliveryCompleted(Id, Number, InvoiceId, CustomerId, at, CollectedAmount, shiftId, confirmedBy,
            _lines.Where(l => l.ReturnedBaseQuantity.Value > 0).Select(l => new SoldItem(l.ProductId, l.ReturnedBaseQuantity)).ToList()));
    }

    public void Cancel()
    {
        if (Status != DeliveryStatus.Planned) throw new DomainException("Chỉ hủy được phiếu chưa xuất kho. Phiếu đang giao thì xác nhận số thực giao.");
        Status = DeliveryStatus.Cancelled;
    }

    /// <summary>Hóa đơn bị hủy: phiếu chưa xong cũng hủy theo (kho đã hoàn theo hóa đơn).</summary>
    public void CancelWithInvoice()
    {
        if (Status is DeliveryStatus.Planned or DeliveryStatus.Dispatched) Status = DeliveryStatus.Cancelled;
    }

    private static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}

public sealed class DeliveryLine : Entity
{
    public Guid InvoiceLineId { get; private set; }
    public Guid ProductId { get; private set; }
    public string ProductName { get; private set; } = null!;
    public string UnitName { get; private set; } = null!;
    public decimal ConversionFactor { get; private set; }
    public Quantity Quantity { get; private set; }
    public Quantity? DeliveredQuantity { get; private set; }

    public Quantity BaseQuantity => Quantity * ConversionFactor;
    public Quantity ReturnedBaseQuantity => DeliveredQuantity is { } d ? (Quantity - d) * ConversionFactor : new Quantity(0);

    private DeliveryLine() { }

    internal static DeliveryLine Create(DeliveryItem i) => new()
    {
        InvoiceLineId = i.InvoiceLineId,
        ProductId = i.ProductId,
        ProductName = i.ProductName,
        UnitName = i.UnitName,
        ConversionFactor = i.ConversionFactor,
        Quantity = i.Quantity,
    };

    internal void SetDelivered(Quantity q)
    {
        if (q.Value < 0 || q.Value > Quantity.Value) throw new DomainException($"{ProductName}: số thực giao phải từ 0 đến {Quantity.Value:0.###}.");
        DeliveredQuantity = q;
    }
}

public sealed record DeliveryItem(Guid InvoiceLineId, Guid ProductId, string ProductName, string UnitName, decimal ConversionFactor, Quantity Quantity);

public sealed record DeliveryDetails(string Address, string? ReceiverName = null, string? ReceiverPhone = null, DateTime? ScheduledAt = null,
    string? Vehicle = null, string? DriverName = null, string? Note = null);

public sealed record DeliveryDispatched(Guid DeliveryId, string Number, Guid InvoiceId, DateTime OccurredAt, IReadOnlyList<SoldItem> Items) : IDomainEvent;

public sealed record DeliveryCompleted(Guid DeliveryId, string Number, Guid InvoiceId, Guid CustomerId, DateTime OccurredAt, Money Collected,
    Guid? ShiftId, Guid ConfirmedBy, IReadOnlyList<SoldItem> Returned) : IDomainEvent;
