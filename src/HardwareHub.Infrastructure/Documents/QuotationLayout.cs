using HardwareHub.Application.Sales;
using QuestPDF.Fluent;
using QuestPDF.Infrastructure;

namespace HardwareHub.Infrastructure.Documents;

internal sealed partial class DocumentRenderer
{
    /// <summary>Báo giá gửi nhà thầu (PDF qua Zalo hoặc in A4/A5).</summary>
    private void QuotationSheet(IContainer container, QuotationDetailDto q)
    {
        container.Column(col =>
        {
            col.Spacing(4);
            StoreHeader(col, false);
            col.Item().PaddingTop(6).AlignCenter().Text("BẢNG BÁO GIÁ").Bold().FontSize(14);
            col.Item().AlignCenter().Text($"Số: {q.Number}   Ngày: {q.CreatedAt:dd/MM/yyyy}");
            col.Item().Text(t => { t.Span("Kính gửi: ").SemiBold(); t.Span(q.IsWalkIn ? q.ContactName ?? "Quý khách" : q.CustomerName); });
            if (!q.IsWalkIn && q.ContactName is { Length: > 0 } contact) col.Item().Text("Người nhận: " + contact);
            if (q.CustomerPhone is { Length: > 0 } phone && !q.IsWalkIn) col.Item().Text("Điện thoại: " + phone);
            if (q.ProjectName is { Length: > 0 } project) col.Item().Text("Công trình: " + project);
            col.Item().PaddingTop(4).Table(t =>
            {
                t.ColumnsDefinition(cd =>
                {
                    cd.ConstantColumn(22);
                    cd.RelativeColumn(5);
                    cd.RelativeColumn(1.2f);
                    cd.RelativeColumn(1.4f);
                    cd.RelativeColumn(2);
                    cd.RelativeColumn(2.3f);
                });
                t.Header(h =>
                {
                    foreach (var title in new[] { "#", "Tên hàng", "ĐVT", "SL", "Đơn giá", "Thành tiền" })
                        h.Cell().BorderBottom(0.8f).PaddingVertical(2).Text(title).SemiBold();
                });
                var i = 0;
                foreach (var l in q.Lines)
                {
                    t.Cell().Element(Cell).Text((++i).ToString());
                    t.Cell().Element(Cell).Text(l.Discount > 0 ? $"{l.ProductName} (giảm {M(l.Discount)})" : l.ProductName);
                    t.Cell().Element(Cell).Text(l.UnitName);
                    t.Cell().Element(Cell).AlignRight().Text(Q(l.Quantity));
                    t.Cell().Element(Cell).AlignRight().Text(M(l.UnitPrice));
                    t.Cell().Element(Cell).AlignRight().Text(M(l.Amount));
                }
            });
            Row(col, "Tiền hàng", M(q.Subtotal));
            if (q.OrderDiscount > 0) Row(col, "Chiết khấu", "-" + M(q.OrderDiscount));
            if (q.ShippingFee > 0) Row(col, "Phí vận chuyển", M(q.ShippingFee));
            Row(col, "TỔNG CỘNG", M(q.Total), bold: true);
            col.Item().PaddingTop(4).Text($"Báo giá có hiệu lực đến hết ngày {q.ValidUntil:dd/MM/yyyy}. Quá hạn, giá tính theo giá hiện hành.").Italic();
            if (q.Note is { Length: > 0 } note) col.Item().Text("Ghi chú: " + note);
            col.Item().Text("Người lập: " + q.CreatedByName);
            if (_store.BankInfo is { Length: > 0 } bank) col.Item().Text("Chuyển khoản: " + bank);
        });
    }
}
