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
    };

    public async Task<string> NextAsync(DocumentType type, DateTime at, CancellationToken ct)
    {
        var prefix = Prefixes[type];
        var year = at.Year;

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
        return $"{prefix}-{year}-{value:0000}";
    }
}
