using HardwareHub.Application.Sales;
using HardwareHub.Application.Settings;
using HardwareHub.Domain.Common;
using HardwareHub.Domain.Debts;

namespace HardwareHub.Application.Reports;

/// <summary>Số liệu ngày <paramref name="Date"/> và tháng chứa ngày đó, tính tới lúc gửi.</summary>
public sealed record CopyOverview(DateOnly Date, DashboardDto Figures);

/// <summary>Doanh thu một tháng: từng ngày và các mặt hàng bán chạy nhất.</summary>
public sealed record CopySalesMonth(IReadOnlyList<SalesDayRow> Days, IReadOnlyList<ProductSalesRow> TopProducts);

/// <summary>Một phần của bản sao, thay trọn phần cũ có cùng <paramref name="Key"/> nên gửi lại bao nhiêu lần cũng không cộng đôi.</summary>
public sealed record ReportCopySection(string Key, object Content);

/// <summary>Mốc của lần gửi trước, để lần sau chỉ tính lại phần có thể đã đổi.</summary>
public sealed record ReportCopyMark(long Version, DateOnly Date);

/// <param name="Changed">Các phần cần tính lại từ lần gửi trước.</param>
/// <param name="AllKeys">Mọi phần đang có hiệu lực; nơi nhận bỏ những phần không còn trong danh sách.</param>
public sealed record ReportCopy(ReportCopyMark Mark, DateTime AsOf, string StoreName, IReadOnlyList<ReportCopySection> Changed, IReadOnlyList<string> AllKeys);

public interface IReportCopySource
{
    /// <summary>Tăng lên mỗi khi có dữ liệu nghiệp vụ được ghi xong.</summary>
    Task<long> GetVersionAsync(CancellationToken ct);

    /// <summary>Ngày đầu của các tháng có hóa đơn hoặc phiếu trả hàng được ghi hay hủy sau mốc.</summary>
    Task<IReadOnlyList<DateOnly>> GetSalesMonthsChangedAfterAsync(long version, CancellationToken ct);
}

/// <summary>
/// Soạn bản sao báo cáo gửi lên cloud: đủ để xem tình hình kinh doanh khi máy cửa hàng tắt.
/// Không có tài khoản, mật khẩu hay số điện thoại.
/// </summary>
public sealed class ReportCopyBuilder(IReportReadService reports, ICounterLogReadService counter, IStoreSettings settings, IReportCopySource source, IClock clock)
{
    private const int Months = 12, ShiftDays = 90, TopProducts = 100;

    /// <param name="last">Mốc lần gửi thành công trước; null thì soạn lại toàn bộ.</param>
    public async Task<ReportCopy> BuildAsync(ReportCopyMark? last, CancellationToken ct)
    {
        // Lấy mốc trước khi đọc: thay đổi xảy ra trong lúc đọc sẽ được gửi ở lần sau
        var mark = new ReportCopyMark(await source.GetVersionAsync(ct), clock.Today);
        var asOf = clock.Now;
        var store = await settings.GetStoreAsync(ct);
        var thisMonth = new DateOnly(mark.Date.Year, mark.Date.Month, 1);
        var months = Enumerable.Range(0, Months).Select(i => thisMonth.AddMonths(-i)).ToList();
        string[] keys = ["overview", "stock", "customer-debts", "supplier-debts", "shifts", .. months.Select(SalesKey)];

        if (mark == last) return new ReportCopy(mark, asOf, store.Name, [], keys);

        // Đơn cũ có thể bị hủy hoặc trả hàng sau nhiều tháng nên tính lại đúng những tháng đó, và luôn tính tháng này
        var changedMonths = last is null || last.Date != mark.Date ? months
            : months.Intersect([thisMonth, .. await source.GetSalesMonthsChangedAfterAsync(last.Version, ct)]).ToList();

        var sections = new List<ReportCopySection>();
        SalesDays? thisMonthDays = null;
        foreach (var month in changedMonths)
        {
            var report = await reports.GetSalesAsync(month, month == thisMonth ? mark.Date : month.AddMonths(1).AddDays(-1), ct);
            if (month == thisMonth) thisMonthDays = new SalesDays(report.Days, report.Products.Count(p => p.MissingCost));
            sections.Add(new(SalesKey(month), new CopySalesMonth(report.Days, report.Products.Take(TopProducts).ToList())));
        }

        var stock = await reports.GetStockAsync([], null, false, ct);
        var receivables = await reports.GetDebtAgingAsync(PartyType.Customer, mark.Date, ct);
        var payables = await reports.GetDebtAgingAsync(PartyType.Supplier, mark.Date, ct);
        var shifts = await counter.GetShiftReviewsAsync(mark.Date.AddDays(1 - ShiftDays).ToDateTime(TimeOnly.MinValue),
            mark.Date.AddDays(1).ToDateTime(TimeOnly.MinValue), store.ReviewRules(), ct);
        sections.Add(new("overview", new CopyOverview(mark.Date, DashboardDto.From(mark.Date, thisMonthDays!, receivables, payables, StockTotals.Of(stock), cost: true))));
        sections.Add(new("stock", stock));
        sections.Add(new("customer-debts", WithoutPhone(receivables)));
        sections.Add(new("supplier-debts", WithoutPhone(payables)));
        sections.Add(new("shifts", shifts));
        return new ReportCopy(mark, asOf, store.Name, sections, keys);
    }

    private static string SalesKey(DateOnly month) => $"sales-{month:yyyy-MM}";
    private static List<DebtAgingRow> WithoutPhone(IReadOnlyList<DebtAgingRow> rows) => rows.Select(r => r with { Phone = null }).ToList();
}
