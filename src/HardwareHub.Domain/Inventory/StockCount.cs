using HardwareHub.Domain.Common;

namespace HardwareHub.Domain.Inventory;

public enum StockCountStatus
{
    Counting = 1,
    Approved = 2,
    Cancelled = 3,
}

/// <summary>
/// Phiếu kiểm kho. Lúc bắt đầu chụp lại số tồn sổ sách của từng mặt hàng trong phạm vi;
/// người đếm nhập số thực tế; chủ duyệt thì mỗi mặt hàng được điều chỉnh đúng bằng chênh lệch
/// (thực đếm − số chụp). Vì điều chỉnh theo chênh lệch chứ không gán thẳng số đếm, hàng bán ra/nhập vào
/// trong lúc đang kiểm vẫn được tính đúng (bán hàng không phải dừng khi kiểm kho).
/// </summary>
public sealed class StockCount : AggregateRoot
{
    private readonly List<StockCountLine> _lines = [];

    public string Number { get; private set; } = null!;
    public string Scope { get; private set; } = null!;
    public DateTime StartedAt { get; private set; }
    public Guid CreatedBy { get; private set; }
    public StockCountStatus Status { get; private set; }
    public DateTime? ApprovedAt { get; private set; }
    public Guid? ApprovedBy { get; private set; }
    public string? Note { get; private set; }

    public IReadOnlyList<StockCountLine> Lines => _lines;
    public int CountedLines => _lines.Count(l => l.Counted is not null);
    public int VarianceLines => _lines.Count(l => l.Variance is { IsZero: false });

    private StockCount() { }

    public static StockCount Start(string number, string scope, IEnumerable<StockSnapshot> snapshot, Guid createdBy, DateTime at)
    {
        var count = new StockCount
        {
            Number = Guard.NotBlank(number, "Số phiếu kiểm"),
            Scope = Guard.NotBlank(scope, "Phạm vi kiểm").Trim(),
            StartedAt = at,
            CreatedBy = createdBy,
            Status = StockCountStatus.Counting,
        };
        foreach (var s in snapshot) count._lines.Add(StockCountLine.Create(s));
        if (count._lines.Count == 0) throw new DomainException("Phạm vi kiểm không có mặt hàng nào.");
        return count;
    }

    /// <summary>Ghi số thực đếm (theo đơn vị gốc); null = chưa đếm, bỏ qua khi duyệt.</summary>
    public void RecordCount(Guid lineId, Quantity? counted, string? note = null)
    {
        EnsureCounting();
        var line = _lines.SingleOrDefault(l => l.Id == lineId) ?? throw new DomainException("Không tìm thấy dòng kiểm.");
        line.Record(counted, note);
    }

    public void Approve(Guid approvedBy, DateTime at, string? note)
    {
        EnsureCounting();
        if (CountedLines == 0) throw new DomainException("Chưa nhập số đếm nào.");
        Status = StockCountStatus.Approved;
        ApprovedBy = approvedBy;
        ApprovedAt = at;
        Note = note?.Trim();
        Raise(new StockCountApproved(Id, Number, at,
            _lines.Where(l => l.Variance is { IsZero: false })
                .Select(l => new StockVariance(l.ProductId, l.Variance!.Value, l.Note ?? note ?? "Kiểm kho")).ToList()));
    }

    public void Cancel()
    {
        EnsureCounting();
        Status = StockCountStatus.Cancelled;
    }

    private void EnsureCounting()
    {
        if (Status != StockCountStatus.Counting) throw new DomainException("Phiếu kiểm đã duyệt hoặc đã hủy.");
    }
}

public sealed class StockCountLine : Entity
{
    public Guid ProductId { get; private set; }
    public string ProductCode { get; private set; } = null!;
    public string ProductName { get; private set; } = null!;
    public string BaseUnit { get; private set; } = null!;
    /// <summary>Tồn sổ sách lúc bắt đầu kiểm.</summary>
    public Quantity SnapshotQuantity { get; private set; }
    public decimal SnapshotCost { get; private set; }
    public Quantity? Counted { get; private set; }
    public string? Note { get; private set; }

    public Quantity? Variance => Counted is { } c ? c - SnapshotQuantity : null;

    private StockCountLine() { }

    internal static StockCountLine Create(StockSnapshot s) => new()
    {
        ProductId = s.ProductId,
        ProductCode = s.Code,
        ProductName = s.Name,
        BaseUnit = s.BaseUnit,
        SnapshotQuantity = s.OnHand,
        SnapshotCost = s.AverageCost,
    };

    internal void Record(Quantity? counted, string? note)
    {
        if (counted is { IsNegative: true }) throw new DomainException($"{ProductName}: số đếm không được âm.");
        Counted = counted;
        Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
    }
}

public sealed record StockSnapshot(Guid ProductId, string Code, string Name, string BaseUnit, Quantity OnHand, decimal AverageCost);

public sealed record StockVariance(Guid ProductId, Quantity Delta, string Reason);

public sealed record StockCountApproved(Guid CountId, string Number, DateTime OccurredAt, IReadOnlyList<StockVariance> Variances) : IDomainEvent;
