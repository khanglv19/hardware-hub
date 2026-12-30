using HardwareHub.Api.Security;
using HardwareHub.Application.Abstractions.Messaging;
using HardwareHub.Application.Sales;
using HardwareHub.Domain.Identity;

namespace HardwareHub.Api.Endpoints;

/// <summary>Dành cho quản trị: nhật ký tại quầy và các ca có dấu hiệu bất thường. Chỉ đọc, không có cách sửa hay xóa.</summary>
internal static class ReviewEndpoints
{
    public static void MapReviews(this IEndpointRouteBuilder api)
    {
        var review = api.MapGroup("").Require(Permission.ViewAuditLog);
        review.MapGet("/counter-actions", (DateOnly from, DateOnly to, Guid? shiftId, Domain.Sales.CounterActionKind? kind, string? search, int? take, IDispatcher app, CancellationToken ct) =>
            app.QueryAsync(new SearchCounterActionsQuery(from, to, shiftId, kind, search, take ?? 500), ct));
        review.MapGet("/shift-reviews", (DateOnly from, DateOnly to, IDispatcher app, CancellationToken ct) => app.QueryAsync(new GetShiftReviewsQuery(from, to), ct));
        review.MapGet("/shift-reviews/{shiftId:guid}/expenses", (Guid shiftId, IDispatcher app, CancellationToken ct) => app.QueryAsync(new GetShiftExpensesQuery(shiftId), ct));
    }
}
