using HardwareHub.Api.Security;
using HardwareHub.Application.Abstractions.Messaging;
using HardwareHub.Application.Reports;
using HardwareHub.Domain.Debts;
using HardwareHub.Domain.Identity;

namespace HardwareHub.Api.Endpoints;

/// <summary>Báo cáo cho quản trị. Giá vốn và lãi chỉ có số khi người xem có quyền xem giá vốn.</summary>
internal static class ReportEndpoints
{
    public static void MapReports(this IEndpointRouteBuilder api)
    {
        var reports = api.MapGroup("/reports").Require(Permission.ViewReports);
        reports.MapGet("/dashboard", (IDispatcher app, CancellationToken ct) => app.QueryAsync(new DashboardQuery(), ct));
        reports.MapGet("/sales", (DateOnly from, DateOnly to, IDispatcher app, CancellationToken ct) => app.QueryAsync(new SalesReportQuery(from, to), ct));
        reports.MapGet("/stock", (string? search, Guid? categoryId, bool? onlyLow, IDispatcher app, CancellationToken ct) =>
            app.QueryAsync(new StockReportQuery(search, categoryId, onlyLow ?? false), ct));
        reports.MapGet("/debt-aging", (PartyType party, IDispatcher app, CancellationToken ct) => app.QueryAsync(new DebtAgingQuery(party), ct));
    }
}
