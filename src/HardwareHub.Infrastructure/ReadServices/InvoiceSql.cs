using HardwareHub.Domain.Common;
using HardwareHub.Domain.Sales;
using HardwareHub.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace HardwareHub.Infrastructure.ReadServices;

/// <param name="Discount">Giảm giá từng dòng cộng giảm giá cả đơn; phần làm tròn tổng không phải giảm giá.</param>
internal sealed record InvoiceAmounts(Guid Id, string? Number, SalesInvoiceStatus Status, DateTime? CompletedAt, Guid CustomerId, Guid CashierId,
    long Total, long Discount, long Paid, long PaidInCash);

internal static class InvoiceSql
{
    /// <summary>
    /// Hóa đơn kèm các tổng tiền, SQL Server cộng sẵn nên không phải tải từng dòng hàng về máy chủ. Lọc và gộp tiếp bằng LINQ được.
    /// Tiền từng dòng làm tròn đến đồng trước khi cộng, giống <see cref="SalesInvoiceLine.Amount"/> và <see cref="SalesInvoice.Total"/>.
    /// </summary>
    public static IQueryable<InvoiceAmounts> InvoiceAmounts(this HardwareHubDbContext db) => db.Database.SqlQuery<InvoiceAmounts>($"""
        SELECT i.Id, i.Number, i.Status, i.CompletedAt, i.CustomerId, i.CashierId,
            ISNULL(l.Goods, 0) - i.OrderDiscount - i.RoundingDiscount AS Total, ISNULL(l.Discount, 0) + i.OrderDiscount AS Discount,
            ISNULL(p.Paid, 0) AS Paid, ISNULL(p.Cash, 0) AS PaidInCash
        FROM sales.SalesInvoices i
        OUTER APPLY (SELECT SUM(CAST(ROUND(x.Quantity * x.UnitPrice, 0) AS bigint) - x.Discount) AS Goods, SUM(x.Discount) AS Discount
                     FROM sales.SalesInvoiceLines x WHERE x.SalesInvoiceId = i.Id) l
        OUTER APPLY (SELECT SUM(x.Amount) AS Paid, SUM(CASE WHEN x.Method = {(int)PaymentMethod.Cash} THEN x.Amount ELSE 0 END) AS Cash
                     FROM sales.SalesPayments x WHERE x.SalesInvoiceId = i.Id) p
        """);
}
