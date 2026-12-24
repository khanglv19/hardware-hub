using HardwareHub.Domain.Common;

namespace HardwareHub.Domain.Sales;

public enum CounterOrderStatus
{
    Active = 1,    // Đang ở giỏ hàng trên màn hình
    Held = 2,      // Đang treo
    Paid = 3,      // Đã thành hóa đơn
    Discarded = 4, // Thu ngân xóa cả giỏ hoặc bỏ đơn treo
}

/// <summary>Loại thao tác trên đơn tại quầy, ghi vào nhật ký. Lưu theo số: chỉ thêm ở cuối.</summary>
public enum CounterActionKind
{
    AddItem = 1,          // Quét hoặc thêm hàng
    IncreaseQuantity = 2,
    DecreaseQuantity = 3,
    RemoveLine = 4,
    ClearOrder = 5,       // Xóa cả giỏ
    DiscardHeldOrder = 6, // Bỏ đơn treo
    ChangeCustomer = 7,
    ChangeUnit = 8,
    Reprint = 9,          // In lại hóa đơn
    HoldOrder = 10,
    ResumeOrder = 11,
}

/// <summary>
/// Đơn đang lập tại quầy: giỏ hàng trên màn hình hoặc đơn treo. Lưu ở máy chủ ngay từ dòng đầu tiên nên tắt máy đột ngột vẫn còn.
/// Đơn không chứa giá: giá luôn tính lại từ bảng giá và khuyến mãi. Mỗi thay đổi phát <see cref="CounterOrderChanged"/>
/// để ghi nhật ký, kể cả khi đơn không bao giờ được thanh toán.
/// </summary>
public sealed class CounterOrder : AggregateRoot
{
    private readonly List<CounterOrderLine> _lines = [];

    public string Number { get; private set; } = null!;
    public Guid CashierId { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public DateTime? HeldAt { get; private set; }
    public DateTime? ClosedAt { get; private set; }
    public CounterOrderStatus Status { get; private set; }
    /// <summary>null = khách lẻ.</summary>
    public Guid? CustomerId { get; private set; }
    public Guid? CustomerProjectId { get; private set; }
    public string? ReceiverName { get; private set; }
    public Guid? InvoiceId { get; private set; }

    public IReadOnlyList<CounterOrderLine> Lines => _lines;

    private CounterOrder() { }

    public static CounterOrder Start(string number, Guid cashierId, DateTime now) => new()
    {
        Number = Guard.NotBlank(number, "Mã đơn"),
        CashierId = cashierId,
        CreatedAt = now,
        Status = CounterOrderStatus.Active,
    };

    /// <summary>Thêm hàng; hàng cùng đơn vị đã có trong giỏ thì cộng dồn số lượng.</summary>
    public CounterOrderLine AddItem(CounterItem item, Quantity quantity)
    {
        EnsureActive();
        Guard.Positive(quantity, "Số lượng");
        var line = _lines.FirstOrDefault(l => l.ProductUnitId == item.ProductUnitId);
        var before = line?.Quantity ?? Quantity.Zero;
        if (line is null)
        {
            line = CounterOrderLine.Create(item, quantity, _lines.Count == 0 ? 1 : _lines.Max(l => l.Position) + 1);
            _lines.Add(line);
        }
        else line.SetQuantity(before + quantity);
        RaiseLine(CounterActionKind.AddItem, line, before, line.Quantity);
        return line;
    }

    public void ChangeQuantity(Guid lineId, Quantity quantity)
    {
        EnsureActive();
        var line = GetLine(lineId);
        var before = line.Quantity;
        line.SetQuantity(quantity);
        if (line.Quantity == before) return;
        RaiseLine(line.Quantity > before ? CounterActionKind.IncreaseQuantity : CounterActionKind.DecreaseQuantity, line, before, line.Quantity);
    }

    /// <summary>Đổi đơn vị bán của một dòng; trùng đơn vị với dòng khác thì gộp vào dòng đó.</summary>
    public void ChangeUnit(Guid lineId, CounterItem item)
    {
        EnsureActive();
        var line = GetLine(lineId);
        if (line.ProductId != item.ProductId) throw new DomainException("Đơn vị không thuộc mặt hàng này.");
        if (line.ProductUnitId == item.ProductUnitId) return;
        var oldUnit = line.UnitName;
        var quantity = line.Quantity;
        if (_lines.FirstOrDefault(l => l.ProductUnitId == item.ProductUnitId) is { } same)
        {
            same.SetQuantity(same.Quantity + quantity);
            _lines.Remove(line);
            line = same;
        }
        else line.SetUnit(item);
        RaiseLine(CounterActionKind.ChangeUnit, line, quantity, line.Quantity, $"{oldUnit} → {item.UnitName}");
    }

    public void RemoveLine(Guid lineId)
    {
        EnsureActive();
        var line = GetLine(lineId);
        _lines.Remove(line);
        RaiseLine(CounterActionKind.RemoveLine, line, line.Quantity, Quantity.Zero);
    }

    /// <summary>Đổi khách của đơn. <paramref name="oldName"/> và <paramref name="newName"/> dùng để ghi nhật ký.</summary>
    public void ChangeCustomer(Guid? customerId, string oldName, string newName)
    {
        EnsureActive();
        if (customerId == CustomerId) return;
        CustomerId = customerId;
        CustomerProjectId = null;
        ReceiverName = null;
        Raise(CounterActionKind.ChangeCustomer, $"{oldName} → {newName}");
    }

    public void SetDelivery(Guid? projectId, string? receiverName)
    {
        EnsureActive();
        CustomerProjectId = CustomerId is null ? null : projectId;
        ReceiverName = string.IsNullOrWhiteSpace(receiverName) ? null : receiverName.Trim();
    }

    public void Hold(DateTime now)
    {
        EnsureActive();
        if (_lines.Count == 0) throw new DomainException("Đơn chưa có hàng, không cần treo.");
        Status = CounterOrderStatus.Held;
        HeldAt = now;
        Raise(CounterActionKind.HoldOrder, DescribeLines());
    }

    public void Resume()
    {
        if (Status != CounterOrderStatus.Held) throw new DomainException("Đơn này không ở trạng thái treo.");
        Status = CounterOrderStatus.Active;
        HeldAt = null;
        Raise(CounterActionKind.ResumeOrder, DescribeLines());
    }

    /// <summary>Xóa cả giỏ hoặc bỏ đơn treo. Đơn được giữ lại trong hệ thống, nhật ký ghi toàn bộ hàng.</summary>
    public void Discard(DateTime now)
    {
        if (Status is not (CounterOrderStatus.Active or CounterOrderStatus.Held)) throw new DomainException("Đơn đã đóng.");
        var kind = Status == CounterOrderStatus.Held ? CounterActionKind.DiscardHeldOrder : CounterActionKind.ClearOrder;
        Status = CounterOrderStatus.Discarded;
        ClosedAt = now;
        if (_lines.Count > 0) Raise(kind, DescribeLines());
    }

    public void MarkPaid(Guid invoiceId, DateTime now)
    {
        EnsureActive();
        Status = CounterOrderStatus.Paid;
        InvoiceId = invoiceId;
        ClosedAt = now;
    }

    private string DescribeLines() => string.Join("; ", _lines.OrderBy(l => l.Position).Select(l => $"{l.ProductName} {l.Quantity} {l.UnitName}"));

    private CounterOrderLine GetLine(Guid lineId) =>
        _lines.SingleOrDefault(l => l.Id == lineId) ?? throw new DomainException("Dòng hàng không còn trong giỏ.");

    private void EnsureActive()
    {
        if (Status == CounterOrderStatus.Held) throw new DomainException("Đơn đang treo, hãy mở lại trước.");
        if (Status != CounterOrderStatus.Active) throw new DomainException("Đơn đã đóng, không sửa được.");
    }

    private void RaiseLine(CounterActionKind kind, CounterOrderLine line, Quantity before, Quantity after, string? details = null) =>
        Raise(new CounterOrderChanged(Id, Number, kind, line.ProductId, line.ProductName, line.UnitName, before, after, details));

    private void Raise(CounterActionKind kind, string? details) =>
        Raise(new CounterOrderChanged(Id, Number, kind, null, null, null, null, null, details));
}

public sealed class CounterOrderLine : Entity
{
    public int Position { get; private set; }
    public Guid ProductId { get; private set; }
    public Guid ProductUnitId { get; private set; }
    public string ProductName { get; private set; } = null!;
    public string UnitName { get; private set; } = null!;
    public Quantity Quantity { get; private set; }

    private CounterOrderLine() { }

    internal static CounterOrderLine Create(CounterItem item, Quantity quantity, int position) => new()
    {
        Position = position,
        ProductId = item.ProductId,
        ProductUnitId = item.ProductUnitId,
        ProductName = item.ProductName,
        UnitName = item.UnitName,
        Quantity = quantity,
    };

    internal void SetQuantity(Quantity quantity) => Quantity = Guard.Positive(quantity, "Số lượng");

    internal void SetUnit(CounterItem item)
    {
        ProductUnitId = item.ProductUnitId;
        UnitName = item.UnitName;
    }
}

/// <summary>Mặt hàng và đơn vị đưa vào giỏ (đã tra tên từ danh mục).</summary>
public sealed record CounterItem(Guid ProductId, Guid ProductUnitId, string ProductName, string UnitName);

/// <summary>Một thao tác của thu ngân trên đơn tại quầy.</summary>
public sealed record CounterOrderChanged(
    Guid OrderId,
    string OrderNumber,
    CounterActionKind Kind,
    Guid? ProductId,
    string? ProductName,
    string? UnitName,
    Quantity? QuantityBefore,
    Quantity? QuantityAfter,
    string? Details) : IDomainEvent;
