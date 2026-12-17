using HardwareHub.Application.Documents;
using HardwareHub.Application.Sales;
using HardwareHub.Domain.Common;
using HardwareHub.Domain.Sales;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace HardwareHub.Infrastructure.Documents;

internal sealed partial class DocumentRenderer
{
    private void Invoice(IContainer container, InvoiceDetailDto inv, PaperSize size)
    {
        var compact = size == PaperSize.K80;
        container.Column(col =>
        {
            col.Spacing(compact ? 2 : 4);
            StoreHeader(col, compact);
            col.Item().PaddingTop(4).AlignCenter().Text(inv.Status == SalesInvoiceStatus.Cancelled ? "HÓA ĐƠN BÁN HÀNG (ĐÃ HỦY)" : "HÓA ĐƠN BÁN HÀNG")
                .Bold().FontSize(compact ? 11 : 13);
            col.Item().AlignCenter().Text($"Số: {inv.Number}   {D(inv.CompletedAt)}");

            col.Item().PaddingTop(4).Text(t => { t.Span("Khách: ").SemiBold(); t.Span(inv.CustomerName); });
            if (!string.IsNullOrWhiteSpace(inv.CustomerPhone)) col.Item().Text("ĐT: " + inv.CustomerPhone);
            if (!compact && !string.IsNullOrWhiteSpace(inv.CustomerAddress)) col.Item().Text("Địa chỉ: " + inv.CustomerAddress);
            if (inv.ProjectName is { } project) col.Item().Text("Công trình: " + project);
            if (inv.ReceiverName is { Length: > 0 } receiver) col.Item().Text("Người nhận: " + receiver);
            col.Item().Text("Thu ngân: " + inv.CashierName);

            if (compact) col.Item().PaddingTop(4).Element(c => CompactLines(c, inv));
            else col.Item().PaddingTop(4).Element(c => FullLines(c, inv));

            col.Item().PaddingTop(4).LineHorizontal(0.5f);
            Row(col, "Tiền hàng", M(inv.Subtotal));
            if (inv.LineDiscounts + inv.OrderDiscount > 0) Row(col, "Giảm giá", "-" + M(inv.LineDiscounts + inv.OrderDiscount));
            if (inv.RoundingDiscount > 0) Row(col, "Bớt lẻ", "-" + M(inv.RoundingDiscount));
            if (inv.ShippingFee > 0) Row(col, "Phí giao hàng", M(inv.ShippingFee));
            Row(col, "TỔNG CỘNG", M(inv.Total), bold: true);
            foreach (var p in inv.Payments)
                Row(col, p.Method == PaymentMethod.Cash ? "Tiền mặt" : "Chuyển khoản", M(p.Amount));

            if (!inv.IsWalkIn)
            {
                col.Item().PaddingTop(4).LineHorizontal(0.5f);
                Row(col, "Nợ cũ", M(inv.PreviousDebt));
                Row(col, "Mua hôm nay còn nợ", M(inv.Debt));
                Row(col, "Tổng nợ", M(inv.TotalDebtAfter), bold: true);
            }

            if (!string.IsNullOrWhiteSpace(inv.Note)) col.Item().PaddingTop(4).Text("Ghi chú: " + inv.Note).Italic();
            if (!string.IsNullOrWhiteSpace(_store.BankInfo)) col.Item().PaddingTop(4).Text("Chuyển khoản: " + _store.BankInfo);

            if (!inv.IsWalkIn && inv.Debt > 0)
                col.Item().PaddingTop(compact ? 8 : 12).Row(r =>
                {
                    r.RelativeItem().AlignCenter().Text("Người mua ký").Italic();
                    r.RelativeItem().AlignCenter().Text("Người bán ký").Italic();
                });

            col.Item().PaddingTop(compact ? 24 : 36).AlignCenter().Text(_store.InvoiceFooter).Italic();
        });
    }

    private static void CompactLines(IContainer c, InvoiceDetailDto inv) => c.Column(col =>
    {
        col.Spacing(2);
        foreach (var l in inv.Lines)
        {
            col.Item().Text(l.ProductName).SemiBold();
            col.Item().Row(r =>
            {
                r.RelativeItem().Text($"{Q(l.Quantity)} {l.UnitName} x {M(l.UnitPrice)}");
                r.AutoItem().Text(M(l.Amount));
            });
            if (l.Discount > 0) col.Item().AlignRight().Text($"(giảm {M(l.Discount)})").FontSize(7.5f);
        }
    });

    private static void FullLines(IContainer c, InvoiceDetailDto inv) => c.Table(t =>
    {
        t.ColumnsDefinition(cd =>
        {
            cd.ConstantColumn(22);
            cd.RelativeColumn(5);
            cd.RelativeColumn(1.4f);
            cd.RelativeColumn(1.4f);
            cd.RelativeColumn(2);
            cd.RelativeColumn(2.2f);
        });
        t.Header(h =>
        {
            foreach (var title in new[] { "#", "Tên hàng", "ĐVT", "SL", "Đơn giá", "Thành tiền" })
                h.Cell().BorderBottom(0.8f).PaddingVertical(2).Text(title).SemiBold();
        });
        var i = 1;
        foreach (var l in inv.Lines)
        {
            t.Cell().BorderBottom(0.3f).BorderColor(Colors.Grey.Lighten1).PaddingVertical(2).Text((i++).ToString());
            t.Cell().BorderBottom(0.3f).BorderColor(Colors.Grey.Lighten1).PaddingVertical(2).Text(l.ProductName);
            t.Cell().BorderBottom(0.3f).BorderColor(Colors.Grey.Lighten1).PaddingVertical(2).Text(l.UnitName);
            t.Cell().BorderBottom(0.3f).BorderColor(Colors.Grey.Lighten1).PaddingVertical(2).AlignRight().Text(Q(l.Quantity));
            t.Cell().BorderBottom(0.3f).BorderColor(Colors.Grey.Lighten1).PaddingVertical(2).AlignRight().Text(M(l.UnitPrice));
            t.Cell().BorderBottom(0.3f).BorderColor(Colors.Grey.Lighten1).PaddingVertical(2).AlignRight().Text(M(l.Amount));
        }
    });
}
