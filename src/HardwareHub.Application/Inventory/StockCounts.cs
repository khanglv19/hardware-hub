using HardwareHub.Application.Abstractions;
using HardwareHub.Application.Abstractions.Messaging;
using HardwareHub.Application.Abstractions.Persistence;
using HardwareHub.Application.Abstractions.Services;
using HardwareHub.Application.Behaviors;
using HardwareHub.Domain.Common;
using HardwareHub.Domain.Identity;
using HardwareHub.Domain.Inventory;

namespace HardwareHub.Application.Inventory;

public sealed record StockCountListItem(Guid Id, string Number, string Scope, DateTime StartedAt, StockCountStatus Status,
    int Lines, int Counted, int Variances, DateTime? ApprovedAt);

public sealed record StockCountLineDto(Guid Id, Guid ProductId, string Code, string Name, string BaseUnit, decimal Snapshot,
    decimal? Counted, decimal? Variance, long VarianceValue, string? Note);

public sealed record StockCountDto(Guid Id, string Number, string Scope, DateTime StartedAt, StockCountStatus Status, string CreatedByName,
    DateTime? ApprovedAt, string? ApprovedByName, string? Note, IReadOnlyList<StockCountLineDto> Lines, bool IncludesCost)
{
    public decimal Counted => Lines.Count(l => l.Counted is not null);
    public long Surplus => Lines.Where(l => l.VarianceValue > 0).Sum(l => l.VarianceValue);
    public long Shortage => Lines.Where(l => l.VarianceValue < 0).Sum(l => l.VarianceValue);
}

public interface IStockCountReadService
{
    Task<IReadOnlyList<StockSnapshot>> GetSnapshotAsync(Guid? categoryId, string[] terms, bool onlyInStock, CancellationToken ct);
    Task<IReadOnlyList<StockCountListItem>> ListAsync(int take, CancellationToken ct);
    Task<StockCountDto?> GetAsync(Guid id, CancellationToken ct);
}

public sealed record ListStockCountsQuery(int Take = 100) : IQuery<IReadOnlyList<StockCountListItem>>;

internal sealed class ListStockCountsHandler(IStockCountReadService reader) : IQueryHandler<ListStockCountsQuery, IReadOnlyList<StockCountListItem>>
{
    public Task<IReadOnlyList<StockCountListItem>> HandleAsync(ListStockCountsQuery q, CancellationToken ct) => reader.ListAsync(q.Take, ct);
}

public sealed record GetStockCountQuery(Guid Id) : IQuery<StockCountDto>;

internal sealed class GetStockCountHandler(IStockCountReadService reader, ICurrentUser user) : IQueryHandler<GetStockCountQuery, StockCountDto>
{
    public async Task<StockCountDto> HandleAsync(GetStockCountQuery q, CancellationToken ct)
    {
        var dto = await reader.GetAsync(q.Id, ct) ?? throw new NotFoundException("phiếu kiểm kho", q.Id);
        // Người không xem được giá vốn thì không thấy giá trị chênh lệch
        return user.Can(Permission.ViewCostAndProfit) ? dto
            : dto with { IncludesCost = false, Lines = dto.Lines.Select(l => l with { VarianceValue = 0 }).ToList() };
    }
}

/// <summary>Bắt đầu kiểm: chọn phạm vi theo nhóm hàng và/hoặc từ khóa (ví dụ "thép"), chụp số tồn lúc này.</summary>
public sealed record StartStockCountCommand(string? Scope, Guid? CategoryId, string? Search, bool OnlyInStock = false)
    : ICommand<Guid>, IRequirePermission
{
    public Permission RequiredPermission => Permission.AdjustStock;
}

internal sealed class StartStockCountHandler(
    IStockCountReadService reader,
    IRepository<StockCount> counts,
    IDocumentNumberGenerator numbers,
    ICurrentUser user,
    IClock clock) : ICommandHandler<StartStockCountCommand, Guid>
{
    public async Task<Guid> HandleAsync(StartStockCountCommand cmd, CancellationToken ct)
    {
        var now = clock.Now;
        var snapshot = await reader.GetSnapshotAsync(cmd.CategoryId, SearchTerms.Split(cmd.Search), cmd.OnlyInStock, ct);
        var scope = !string.IsNullOrWhiteSpace(cmd.Scope) ? cmd.Scope
            : !string.IsNullOrWhiteSpace(cmd.Search) ? $"Hàng có \"{cmd.Search.Trim()}\""
            : cmd.CategoryId is null ? "Toàn bộ kho" : "Theo nhóm hàng";
        var number = await numbers.NextAsync(DocumentType.StockCount, now, ct);
        var count = StockCount.Start(number, scope, snapshot, user.UserId, now);
        counts.Add(count);
        return count.Id;
    }
}

public sealed record CountEntry(Guid LineId, decimal? Counted, string? Note = null);

public sealed record RecordStockCountsCommand(Guid CountId, IReadOnlyList<CountEntry> Entries) : ICommand<Unit>, IRequirePermission
{
    public Permission RequiredPermission => Permission.AdjustStock;
}

internal sealed class RecordStockCountsHandler(IRepository<StockCount> counts) : ICommandHandler<RecordStockCountsCommand, Unit>
{
    public async Task<Unit> HandleAsync(RecordStockCountsCommand cmd, CancellationToken ct)
    {
        var count = await counts.FindAsync(cmd.CountId, ct) ?? throw new NotFoundException("phiếu kiểm kho", cmd.CountId);
        foreach (var e in cmd.Entries) count.RecordCount(e.LineId, e.Counted is { } c ? new Quantity(c) : null, e.Note);
        return Unit.Value;
    }
}

/// <summary>Chủ duyệt chênh lệch → sinh điều chỉnh kho. Người kiểm không có quyền duyệt thì nhập tài khoản chủ.</summary>
public sealed record ApproveStockCountCommand(Guid CountId, string? Note, ApprovalCredentials? Approval = null) : ICommand<int>, IRequirePermission
{
    public Permission RequiredPermission => Permission.AdjustStock;
}

internal sealed class ApproveStockCountHandler(IRepository<StockCount> counts, IApprovalService approvals, ICurrentUser user, IClock clock)
    : ICommandHandler<ApproveStockCountCommand, int>
{
    public async Task<int> HandleAsync(ApproveStockCountCommand cmd, CancellationToken ct)
    {
        var count = await counts.FindAsync(cmd.CountId, ct) ?? throw new NotFoundException("phiếu kiểm kho", cmd.CountId);
        var by = user.UserId;
        if (!user.Can(Permission.ApproveStockCount))
        {
            if (cmd.Approval is null) throw new ApprovalRequiredException("Duyệt chênh lệch kiểm kho cần chủ cửa hàng.");
            var approver = await approvals.VerifyAsync(cmd.Approval, ct);
            if (!approver.Can(Permission.ApproveStockCount)) throw new ForbiddenException("Tài khoản duyệt không có quyền duyệt kiểm kho.");
            by = approver.Id;
        }
        count.Approve(by, clock.Now, cmd.Note);
        return count.VarianceLines;
    }
}

public sealed record CancelStockCountCommand(Guid CountId) : ICommand<Unit>, IRequirePermission
{
    public Permission RequiredPermission => Permission.AdjustStock;
}

internal sealed class CancelStockCountHandler(IRepository<StockCount> counts) : ICommandHandler<CancelStockCountCommand, Unit>
{
    public async Task<Unit> HandleAsync(CancelStockCountCommand cmd, CancellationToken ct)
    {
        var count = await counts.FindAsync(cmd.CountId, ct) ?? throw new NotFoundException("phiếu kiểm kho", cmd.CountId);
        count.Cancel();
        return Unit.Value;
    }
}
