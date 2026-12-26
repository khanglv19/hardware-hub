using HardwareHub.Application.Reports;
using HardwareHub.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace HardwareHub.Infrastructure.ReadServices;

/// <summary>Dựa vào <c>rowversion</c> có sẵn trên mọi aggregate: số này tăng chung cho cả CSDL mỗi lần thêm hay sửa.</summary>
internal sealed class ReportCopySource(HardwareHubDbContext db) : IReportCopySource
{
    // MIN_ACTIVE_ROWVERSION bỏ qua giao dịch chưa ghi xong, nên không sót thay đổi đang dở
    public Task<long> GetVersionAsync(CancellationToken ct) =>
        db.Database.SqlQuery<long>($"SELECT CAST(MIN_ACTIVE_ROWVERSION() AS bigint) - 1 AS Value").SingleAsync(ct);

    public async Task<IReadOnlyList<DateOnly>> GetSalesMonthsChangedAfterAsync(long version, CancellationToken ct)
    {
        var months = await db.Database.SqlQuery<DateTime>($"""
            SELECT DISTINCT DATEFROMPARTS(YEAR(CompletedAt), MONTH(CompletedAt), 1) AS Value FROM sales.SalesInvoices
            WHERE RowVersion > CAST({version} AS binary(8)) AND CompletedAt IS NOT NULL
            UNION
            SELECT DISTINCT DATEFROMPARTS(YEAR(ReturnedAt), MONTH(ReturnedAt), 1) FROM sales.SalesReturns WHERE RowVersion > CAST({version} AS binary(8))
            """).ToListAsync(ct);
        return months.Select(DateOnly.FromDateTime).ToList();
    }
}
