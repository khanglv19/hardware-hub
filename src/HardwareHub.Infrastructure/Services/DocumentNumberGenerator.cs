using Microsoft.EntityFrameworkCore;
using HardwareHub.Application.Abstractions.Services;
using HardwareHub.Infrastructure.Persistence;

namespace HardwareHub.Infrastructure.Services;

/// <summary>
/// Cấp số bằng UPDATE ... OUTPUT trong transaction hiện tại: dòng đếm bị khóa tới khi commit,
/// nên hai máy/hai luồng không bao giờ nhận trùng số, và rollback thì số không bị "nhảy".
/// </summary>
internal sealed class DocumentNumberGenerator(HardwareHubDbContext db) : IDocumentNumberGenerator
{
    private static readonly Dictionary<DocumentType, string> Prefixes = new()
    {
        [DocumentType.SalesInvoice] = "HD",
        [DocumentType.PurchaseReceipt] = "PN",
        [DocumentType.CustomerReceipt] = "PT",
        [DocumentType.SupplierPayment] = "PC",
        [DocumentType.SalesReturn] = "TH",
        [DocumentType.StockAdjustment] = "DC",
        [DocumentType.StockCount] = "KK",
        [DocumentType.PurchaseReturn] = "TN",
        [DocumentType.CounterOrder] = "DQ",
    };

    public async Task<string> NextAsync(DocumentType type, DateTime at, CancellationToken ct)
    {
        // Hóa đơn bán: chỉ có số, dạng nămthángngày.số thứ tự trong ngày (20261220.0001).
        // Đơn tại quầy cũng đánh số theo ngày, có đầu DQ (DQ20261220.0001).
        if (type is DocumentType.SalesInvoice or DocumentType.CounterOrder)
        {
            var day = at.Year * 10000 + at.Month * 100 + at.Day;
            var label = type == DocumentType.SalesInvoice ? "" : Prefixes[type];
            return $"{label}{day}.{await NextValueAsync(Prefixes[type], day, ct):0000}";
        }
        var value = await NextValueAsync(Prefixes[type], at.Year, ct);
        return $"{Prefixes[type]}-{at.Year}-{value:0000}";
    }

    public async Task<string> NextCodeAsync(string prefix, int digits, CancellationToken ct)
    {
        var value = await NextValueAsync(prefix, 0, ct);
        return prefix + value.ToString(new string('0', digits));
    }

    private async Task<int> NextValueAsync(string prefix, int year, CancellationToken ct)
    {

        var next = await db.Database.SqlQuery<int>($"""
            UPDATE [system].[DocumentSequences] WITH (UPDLOCK, HOLDLOCK)
            SET [LastValue] = [LastValue] + 1
            OUTPUT inserted.[LastValue] AS [Value]
            WHERE [Prefix] = {prefix} AND [Year] = {year}
            """).ToListAsync(ct);

        int value;
        if (next.Count == 1)
        {
            value = next[0];
        }
        else
        {
            await db.Database.ExecuteSqlAsync($"""
                INSERT INTO [system].[DocumentSequences] ([Prefix], [Year], [LastValue]) VALUES ({prefix}, {year}, 1)
                """, ct);
            value = 1;
        }
        return value;
    }
}
