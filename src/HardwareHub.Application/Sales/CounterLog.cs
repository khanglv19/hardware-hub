using HardwareHub.Application.Abstractions;
using HardwareHub.Application.Abstractions.Messaging;
using HardwareHub.Application.Abstractions.Services;
using HardwareHub.Application.Cash;
using HardwareHub.Application.Settings;
using HardwareHub.Domain.Cash;
using HardwareHub.Domain.Identity;
using HardwareHub.Domain.Sales;

namespace HardwareHub.Application.Sales;

public sealed record CounterActionDto(DateTime At, string CashierName, Guid? ShiftId, string DocumentNumber, CounterActionKind Kind,
    string? ProductName, string? UnitName, decimal? QuantityBefore, decimal? QuantityAfter, string? Details);

/// <summary>Tóm tắt một ca để quản trị xem lại; <paramref name="Flags"/> khác None là ca có dấu hiệu bất thường.</summary>
/// <param name="Expenses">Tiền chi vặt còn hiệu lực.</param>
/// <param name="ExpenseCount">Số khoản chi vặt đã ghi, tính cả khoản đã hủy.</param>
public sealed record ShiftReviewDto(Guid ShiftId, string CashierName, DateTime OpenedAt, DateTime? ClosedAt,
    long? ExpectedCash, long? CountedCash, long? Variance, long Expenses, int ExpenseCount, int Removals, int Reprints, int QuickReturns, ShiftFlags Flags);

/// <summary>Ca đang mở, để chọn két trả tiền hoàn. Không kèm số tiền nào (đếm mù).</summary>
public sealed record OpenShiftItem(Guid ShiftId, string CashierName, DateTime OpenedAt);

public interface ICounterLogReadService
{
    Task<IReadOnlyList<OpenShiftItem>> GetOpenShiftsAsync(CancellationToken ct);
    Task<IReadOnlyList<CounterActionDto>> SearchAsync(DateTime from, DateTime to, Guid? shiftId, CounterActionKind? kind, string? text, int take, CancellationToken ct);
    Task<IReadOnlyList<ShiftReviewDto>> GetShiftReviewsAsync(DateTime from, DateTime to, ShiftReviewRules rules, CancellationToken ct);
    /// <summary>null khi không có ca này.</summary>
    Task<IReadOnlyList<ShiftExpenseDto>?> GetShiftExpensesAsync(Guid shiftId, CancellationToken ct);
}

/// <summary>Xem nhật ký tại quầy. Chỉ người có quyền xem nhật ký thao tác; thu ngân không xem được.</summary>
public sealed record SearchCounterActionsQuery(DateOnly From, DateOnly To, Guid? ShiftId = null, CounterActionKind? Kind = null, string? Text = null, int Take = 500)
    : IQuery<IReadOnlyList<CounterActionDto>>;

internal sealed class SearchCounterActionsHandler(ICounterLogReadService reader, ICurrentUser user)
    : IQueryHandler<SearchCounterActionsQuery, IReadOnlyList<CounterActionDto>>
{
    public Task<IReadOnlyList<CounterActionDto>> HandleAsync(SearchCounterActionsQuery q, CancellationToken ct)
    {
        if (!user.Can(Permission.ViewAuditLog)) throw new ForbiddenException("Chưa được admin cấp quyền xem nhật ký tại quầy.");
        return reader.SearchAsync(q.From.ToDateTime(TimeOnly.MinValue), q.To.AddDays(1).ToDateTime(TimeOnly.MinValue),
            q.ShiftId, q.Kind, q.Text?.Trim(), Math.Clamp(q.Take, 1, 2000), ct);
    }
}

/// <summary>Các ca mở trong khoảng ngày, kèm đánh dấu ca lệch tiền, xóa đơn nhiều, trả hàng ngay sau khi bán.</summary>
public sealed record GetShiftReviewsQuery(DateOnly From, DateOnly To) : IQuery<IReadOnlyList<ShiftReviewDto>>;

internal sealed class GetShiftReviewsHandler(ICounterLogReadService reader, IStoreSettings settings, ICurrentUser user)
    : IQueryHandler<GetShiftReviewsQuery, IReadOnlyList<ShiftReviewDto>>
{
    public async Task<IReadOnlyList<ShiftReviewDto>> HandleAsync(GetShiftReviewsQuery q, CancellationToken ct)
    {
        if (!user.Can(Permission.ViewAuditLog)) throw new ForbiddenException("Chưa được admin cấp quyền xem lại ca bán hàng.");
        var rules = (await settings.GetStoreAsync(ct)).ReviewRules();
        return await reader.GetShiftReviewsAsync(q.From.ToDateTime(TimeOnly.MinValue), q.To.AddDays(1).ToDateTime(TimeOnly.MinValue), rules, ct);
    }
}

/// <summary>Từng khoản chi vặt của một ca, để quản trị xem lại tiền trong két đã chi vào việc gì.</summary>
public sealed record GetShiftExpensesQuery(Guid ShiftId) : IQuery<IReadOnlyList<ShiftExpenseDto>>;

internal sealed class GetShiftExpensesHandler(ICounterLogReadService reader, ICurrentUser user) : IQueryHandler<GetShiftExpensesQuery, IReadOnlyList<ShiftExpenseDto>>
{
    public async Task<IReadOnlyList<ShiftExpenseDto>> HandleAsync(GetShiftExpensesQuery q, CancellationToken ct)
    {
        if (!user.Can(Permission.ViewAuditLog)) throw new ForbiddenException("Chưa được admin cấp quyền xem lại ca bán hàng.");
        return await reader.GetShiftExpensesAsync(q.ShiftId, ct) ?? throw new NotFoundException("ca bán hàng", q.ShiftId);
    }
}

public sealed record ListOpenShiftsQuery : IQuery<IReadOnlyList<OpenShiftItem>>;

internal sealed class ListOpenShiftsHandler(ICounterLogReadService reader) : IQueryHandler<ListOpenShiftsQuery, IReadOnlyList<OpenShiftItem>>
{
    public Task<IReadOnlyList<OpenShiftItem>> HandleAsync(ListOpenShiftsQuery q, CancellationToken ct) => reader.GetOpenShiftsAsync(ct);
}
