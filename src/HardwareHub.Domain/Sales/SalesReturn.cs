using HardwareHub.Domain.Common;

namespace HardwareHub.Domain.Sales;

public enum RefundMethod
{
    Cash = 1,
    BankTransfer = 2,
    /// <summary>Trừ vào công nợ của khách (mặc định cho khách đang nợ).</summary>
    DebtCredit = 3,
}

/// <summary>
/// Phiếu khách trả hàng. Hoàn theo giá trên hóa đơn gốc (đã trừ giảm giá dòng và chia đều giảm giá đơn),
/// không theo giá hiện tại. Hàng còn bán được thì nhập lại kho; hàng hỏng/đã cắt thì không nhập.
/// Có thể trừ phí trả hàng. Không có hóa đơn gốc thì cần chủ duyệt (kiểm ở tầng ứng dụng).
/// </summary>
public sealed class SalesReturn : AggregateRoot
{
    private readonly List<SalesReturnLine> _lines = [];

    public string Number { get; private set; } = null!;
    public DateTime ReturnedAt { get; private set; }
    public Guid CustomerId { get; private set; }
    public Guid? InvoiceId { get; private set; }
    public string? InvoiceNumber { get; private set; }
    public Guid CreatedBy { get; private set; }
    public Guid? ApprovedBy { get; private set; }
    public Guid? ShiftId { get; private set; }
    public Money ReturnFee { get; private set; }
    public RefundMethod RefundMethod { get; private set; }
    public string? Reason { get; private set; }

    public IReadOnlyList<SalesReturnLine> Lines => _lines;
    public Money GoodsAmount => _lines.Aggregate(Money.Zero, (s, l) => s + l.Amount);
    public Money RefundAmount => GoodsAmount - ReturnFee;

    private SalesReturn() { }

    private static Quantity Max0(Quantity q) => q.IsNegative ? Quantity.Zero : q;

    /// <summary>
    /// Trả theo hóa đơn gốc. <paramref name="alreadyReturned"/>: số đã trả trước đó theo từng dòng hóa đơn.
    /// <paramref name="delivered"/>: với đơn giao hàng, số khách đã thực nhận theo từng dòng (phiếu giao đã xác nhận);
    /// hàng chưa giao chưa ra khỏi kho nên không nhận trả.
    /// </summary>
    public static SalesReturn ForInvoice(string number, SalesInvoice invoice, IReadOnlyList<ReturnRequestLine> lines,
        IReadOnlyDictionary<Guid, Quantity> alreadyReturned, Money fee, RefundMethod method, Guid createdBy, Guid? shiftId,
        DateTime at, string? reason, IReadOnlyDictionary<Guid, Quantity>? delivered = null)
    {
        if (invoice.ForDelivery && delivered is null)
            throw new InvalidOperationException("Đơn giao hàng cần số đã giao thực tế để kiểm tra trả hàng.");
        if (invoice.Status != SalesInvoiceStatus.Completed) throw new DomainException("Chỉ nhận trả hàng của hóa đơn đã hoàn tất.");
        // Giảm giá cả đơn và bớt lẻ chia đều theo tỷ lệ tiền hàng
        var orderFactor = invoice.Subtotal.IsZero ? 0m : (decimal)invoice.Total.Amount / invoice.Subtotal.Amount;
        var ret = Begin(number, invoice.CustomerId, createdBy, shiftId, at, reason, method);
        ret.InvoiceId = invoice.Id;
        ret.InvoiceNumber = invoice.Number;
        var inThisReturn = new Dictionary<Guid, Quantity>();
        foreach (var req in lines.Where(l => l.Quantity.IsPositive))
        {
            var line = invoice.Lines.SingleOrDefault(l => l.Id == req.InvoiceLineId)
                       ?? throw new DomainException("Dòng hàng không thuộc hóa đơn gốc.");
            // Cùng một dòng có thể tách làm hai (phần nhập lại kho, phần hỏng) nên cộng dồn trong phiếu này
            var returned = alreadyReturned.GetValueOrDefault(line.Id) + inThisReturn.GetValueOrDefault(line.Id);
            inThisReturn[line.Id] = inThisReturn.GetValueOrDefault(line.Id) + req.Quantity;
            var received = invoice.ForDelivery ? delivered!.GetValueOrDefault(line.Id) : line.Quantity;
            var remaining = received - returned;
            if (req.Quantity > remaining)
                throw new DomainException(invoice.ForDelivery
                    ? $"{line.ProductName}: chỉ còn trả được {Max0(remaining)} {line.UnitName} (đã mua {line.Quantity}, đã giao {received}, đã trả {returned})."
                    : $"{line.ProductName}: chỉ còn trả được {Max0(remaining)} {line.UnitName} (đã mua {line.Quantity}, đã trả {returned}).");
            var unitPrice = line.Quantity.IsZero ? 0m : line.Amount.Amount * orderFactor / line.Quantity.Value;
            ret._lines.Add(SalesReturnLine.Create(line.Id, line.ProductId, line.ProductUnitId, line.ProductName, line.UnitName,
                line.ConversionFactor, req.Quantity, unitPrice, req.Restock));
        }
        ret.Finish(fee);
        return ret;
    }

    /// <summary>Trả không có hóa đơn: giá do người lập nhập (giá hiện hành hoặc thấp nhất 30 ngày), có người duyệt.</summary>
    public static SalesReturn WithoutInvoice(string number, Guid customerId, IReadOnlyList<ReturnFreeLine> lines, Money fee,
        RefundMethod method, Guid createdBy, Guid approvedBy, Guid? shiftId, DateTime at, string reason)
    {
        var ret = Begin(number, customerId, createdBy, shiftId, at, Guard.NotBlank(reason, "Lý do trả hàng"), method);
        ret.ApprovedBy = approvedBy;
        foreach (var l in lines.Where(l => l.Quantity.IsPositive))
            ret._lines.Add(SalesReturnLine.Create(null, l.ProductId, l.ProductUnitId, l.ProductName, l.UnitName, l.ConversionFactor,
                l.Quantity, Guard.NotNegative(l.UnitPrice, "Đơn giá").Amount, l.Restock));
        ret.Finish(fee);
        return ret;
    }

    private static SalesReturn Begin(string number, Guid customerId, Guid createdBy, Guid? shiftId, DateTime at, string? reason, RefundMethod method) => new()
    {
        Number = Guard.NotBlank(number, "Số phiếu trả"),
        CustomerId = customerId,
        CreatedBy = createdBy,
        ShiftId = shiftId,
        ReturnedAt = at,
        Reason = reason?.Trim(),
        RefundMethod = method,
        ReturnFee = Money.Zero,
    };

    private void Finish(Money fee)
    {
        if (_lines.Count == 0) throw new DomainException("Chưa chọn hàng trả.");
        ReturnFee = Guard.NotNegative(fee, "Phí trả hàng");
        if (ReturnFee > GoodsAmount) throw new DomainException("Phí trả hàng lớn hơn tiền hàng trả.");
        Raise(new GoodsReturnedByCustomer(Id, Number, CustomerId, InvoiceId, ShiftId, ReturnedAt, GoodsAmount, RefundAmount, RefundMethod,
            _lines.Select(l => new ReturnedItem(l.ProductId, l.BaseQuantity, l.Restock)).ToList()));
    }
}

public sealed class SalesReturnLine : Entity
{
    public Guid? InvoiceLineId { get; private set; }
    public Guid ProductId { get; private set; }
    public Guid ProductUnitId { get; private set; }
    public string ProductName { get; private set; } = null!;
    public string UnitName { get; private set; } = null!;
    public decimal ConversionFactor { get; private set; }
    public Quantity Quantity { get; private set; }
    /// <summary>Đơn giá hoàn (có thể lẻ đồng do chia giảm giá đơn).</summary>
    public decimal UnitPrice { get; private set; }
    /// <summary>Hàng còn bán được, nhập lại kho.</summary>
    public bool Restock { get; private set; }

    public Quantity BaseQuantity => Quantity * ConversionFactor;
    public Money Amount => Money.FromDecimal(Quantity.Value * UnitPrice);

    private SalesReturnLine() { }

    internal static SalesReturnLine Create(Guid? invoiceLineId, Guid productId, Guid unitId, string productName, string unitName,
        decimal factor, Quantity quantity, decimal unitPrice, bool restock) => new()
    {
        InvoiceLineId = invoiceLineId,
        ProductId = productId,
        ProductUnitId = unitId,
        ProductName = productName,
        UnitName = unitName,
        ConversionFactor = factor,
        Quantity = Guard.Positive(quantity, "Số lượng trả"),
        UnitPrice = Math.Round(unitPrice, 4),
        Restock = restock,
    };
}

public sealed record ReturnRequestLine(Guid InvoiceLineId, Quantity Quantity, bool Restock);

public sealed record ReturnFreeLine(Guid ProductId, Guid ProductUnitId, string ProductName, string UnitName, decimal ConversionFactor,
    Quantity Quantity, Money UnitPrice, bool Restock);

public sealed record ReturnedItem(Guid ProductId, Quantity BaseQuantity, bool Restock);

public sealed record GoodsReturnedByCustomer(
    Guid ReturnId,
    string ReturnNumber,
    Guid CustomerId,
    Guid? InvoiceId,
    Guid? ShiftId,
    DateTime OccurredAt,
    Money GoodsAmount,
    Money RefundAmount,
    RefundMethod RefundMethod,
    IReadOnlyList<ReturnedItem> Items) : IDomainEvent;
