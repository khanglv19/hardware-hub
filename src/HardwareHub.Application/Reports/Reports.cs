using HardwareHub.Application.Abstractions;
using HardwareHub.Application.Abstractions.Messaging;
using HardwareHub.Application.Abstractions.Services;
using HardwareHub.Domain.Common;
using HardwareHub.Domain.Debts;
using HardwareHub.Domain.Identity;

namespace HardwareHub.Application.Reports;

public sealed record StockRow(Guid ProductId, string Code, string Name, string? Category, string BaseUnit, decimal OnHand, decimal MinStock,
    decimal AverageCost, long Value, bool IsLow, bool IsNegative)
{
    public static StockRow Of(Guid productId, string code, string name, string? category, string baseUnit, decimal onHand, decimal minStock, decimal averageCost) =>
        new(productId, code, name, category, baseUnit, onHand, minStock, averageCost, (long)Math.Round(Math.Max(0, onHand) * averageCost),
            minStock > 0 && onHand <= minStock, onHand < 0);
}

/// <summary>Các con số chung của kho, cho màn hình tổng quan.</summary>
public sealed record StockTotals(int Low, int Negative, long Value)
{
    public static StockTotals Of(IEnumerable<StockRow> rows) => rows.Aggregate(new StockTotals(0, 0, 0),
        (t, r) => new StockTotals(t.Low + (r.IsLow ? 1 : 0), t.Negative + (r.IsNegative ? 1 : 0), t.Value + r.Value));
}

/// <param name="ProductsMissingCost">Số mặt hàng đã bán trong kỳ khi chưa có giá vốn.</param>
public sealed record SalesDays(IReadOnlyList<SalesDayRow> Days, int ProductsMissingCost);

/// <summary>Doanh thu đã trừ hàng khách trả trong ngày (<paramref name="Returns"/>); giá vốn đã trừ phần nhập lại kho.</summary>
public sealed record SalesDayRow(DateOnly Date, int Invoices, long Revenue, long Discounts, long Cost, long GrossProfit, long Cash, long Transfer, long Debt, long Returns = 0);

public sealed record ProductSalesRow(Guid ProductId, string Code, string Name, string BaseUnit, decimal BaseQuantity, long Revenue, long Cost, long GrossProfit)
{
    /// <summary>Có lần bán khi hàng chưa có giá vốn (chưa nhập kho), nên lãi gộp đang cao hơn thực tế.</summary>
    public bool MissingCost { get; init; }
}

public sealed record SalesReport(DateOnly From, DateOnly To, IReadOnlyList<SalesDayRow> Days, IReadOnlyList<ProductSalesRow> Products,
    int CancelledInvoices, long CashExpenses, bool IncludesCost)
{
    public long Revenue => Days.Sum(d => d.Revenue);
    public long Cost => Days.Sum(d => d.Cost);
    public long GrossProfit => Days.Sum(d => d.GrossProfit);
    public double Margin => Revenue == 0 ? 0 : (double)GrossProfit / Revenue;
}

public sealed record DebtAgingRow(Guid PartyId, string Code, string Name, string? Phone, long Total, long Current, long Days31To60, long Days61To90, long Over90, long Overdue);

public sealed record DashboardDto(long TodayRevenue, int TodayInvoices, long TodayGrossProfit, long MonthRevenue, long MonthGrossProfit,
    long Receivables, long OverdueReceivables, long Payables, int LowStockCount, int NegativeStockCount, long StockValue, bool IncludesCost)
{
    /// <summary>Số mặt hàng đã bán trong tháng khi chưa có giá vốn.</summary>
    public int MonthMissingCost { get; init; }

    /// <param name="month">Báo cáo từ đầu tháng đến hôm nay.</param>
    internal static DashboardDto From(DateOnly today, SalesDays month, IReadOnlyList<DebtAgingRow> receivables, IReadOnlyList<DebtAgingRow> payables,
        StockTotals stock, bool cost)
    {
        var day = month.Days.FirstOrDefault(d => d.Date == today);
        return new DashboardDto(day?.Revenue ?? 0, day?.Invoices ?? 0, cost ? day?.GrossProfit ?? 0 : 0,
            month.Days.Sum(d => d.Revenue), cost ? month.Days.Sum(d => d.GrossProfit) : 0,
            receivables.Sum(r => r.Total), receivables.Sum(r => r.Overdue), payables.Sum(r => r.Total),
            stock.Low, stock.Negative, cost ? stock.Value : 0, cost)
        {
            MonthMissingCost = cost ? month.ProductsMissingCost : 0,
        };
    }
}

public interface IReportReadService
{
    Task<IReadOnlyList<StockRow>> GetStockAsync(string[] terms, Guid? categoryId, bool onlyLow, CancellationToken ct);
    Task<StockTotals> GetStockTotalsAsync(CancellationToken ct);
    Task<SalesReport> GetSalesAsync(DateOnly from, DateOnly to, CancellationToken ct);
    /// <summary>Chỉ phần theo ngày của <see cref="GetSalesAsync"/>, nhẹ hơn vì không phải cộng theo từng mặt hàng.</summary>
    Task<SalesDays> GetSalesDaysAsync(DateOnly from, DateOnly to, CancellationToken ct);
    Task<IReadOnlyList<DebtAgingRow>> GetDebtAgingAsync(PartyType type, DateOnly today, CancellationToken ct);
}

internal static class ReportAccess
{
    public static void Ensure(ICurrentUser user)
    {
        if (!user.Can(Permission.ViewReports)) throw new ForbiddenException("Bạn không có quyền xem báo cáo.");
    }

    public static bool SeesCost(ICurrentUser user) => user.Can(Permission.ViewCostAndProfit);
}

public sealed record StockReportQuery(string? Text = null, Guid? CategoryId = null, bool OnlyLow = false) : IQuery<IReadOnlyList<StockRow>>;

internal sealed class StockReportHandler(IReportReadService reader, ICurrentUser user) : IQueryHandler<StockReportQuery, IReadOnlyList<StockRow>>
{
    public async Task<IReadOnlyList<StockRow>> HandleAsync(StockReportQuery q, CancellationToken ct)
    {
        // Tồn kho thì người bán cũng cần xem (còn hàng không); giá vốn chỉ cho người có quyền.
        var rows = await reader.GetStockAsync(SearchTerms.Split(q.Text), q.CategoryId, q.OnlyLow, ct);
        return ReportAccess.SeesCost(user) ? rows : rows.Select(r => r with { AverageCost = 0, Value = 0 }).ToList();
    }
}

public sealed record SalesReportQuery(DateOnly From, DateOnly To) : IQuery<SalesReport>;

internal sealed class SalesReportHandler(IReportReadService reader, ICurrentUser user) : IQueryHandler<SalesReportQuery, SalesReport>
{
    public async Task<SalesReport> HandleAsync(SalesReportQuery q, CancellationToken ct)
    {
        ReportAccess.Ensure(user);
        if (q.To < q.From) throw new ValidationException(["Ngày kết thúc phải sau ngày bắt đầu."]);
        var report = await reader.GetSalesAsync(q.From, q.To, ct);
        if (ReportAccess.SeesCost(user)) return report;
        return report with
        {
            IncludesCost = false,
            Days = report.Days.Select(d => d with { Cost = 0, GrossProfit = 0 }).ToList(),
            Products = report.Products.Select(p => p with { Cost = 0, GrossProfit = 0, MissingCost = false }).ToList(),
        };
    }
}

public sealed record DebtAgingQuery(PartyType PartyType) : IQuery<IReadOnlyList<DebtAgingRow>>;

internal sealed class DebtAgingHandler(IReportReadService reader, ICurrentUser user, IClock clock) : IQueryHandler<DebtAgingQuery, IReadOnlyList<DebtAgingRow>>
{
    public Task<IReadOnlyList<DebtAgingRow>> HandleAsync(DebtAgingQuery q, CancellationToken ct)
    {
        ReportAccess.Ensure(user);
        return reader.GetDebtAgingAsync(q.PartyType, clock.Today, ct);
    }
}

public sealed record DashboardQuery : IQuery<DashboardDto>;

internal sealed class DashboardHandler(IReportReadService reader, ICurrentUser user, IClock clock) : IQueryHandler<DashboardQuery, DashboardDto>
{
    public async Task<DashboardDto> HandleAsync(DashboardQuery q, CancellationToken ct)
    {
        ReportAccess.Ensure(user);
        var today = clock.Today;
        return DashboardDto.From(today,
            await reader.GetSalesDaysAsync(new DateOnly(today.Year, today.Month, 1), today, ct),
            await reader.GetDebtAgingAsync(PartyType.Customer, today, ct),
            await reader.GetDebtAgingAsync(PartyType.Supplier, today, ct),
            await reader.GetStockTotalsAsync(ct),
            ReportAccess.SeesCost(user));
    }
}
