using HardwareHub.Application.Sales;
using QuestPDF.Fluent;
using QuestPDF.Infrastructure;

namespace HardwareHub.Infrastructure.Documents;

internal sealed partial class DocumentRenderer
{
    /// <summary>Phiếu giao hàng: tài xế mang theo, người nhận ký.</summary>
    private void DeliverySheet(IContainer container, DeliveryDetailDto d)
    {
        container.Column(col =>
        {
            col.Spacing(3);
            StoreHeader(col, false);
            col.Item().PaddingTop(4).AlignCenter().Text("PHIẾU GIAO HÀNG").Bold().FontSize(13);
            col.Item().AlignCenter().Text($"Số: {d.Number}   Theo hóa đơn: {d.InvoiceNumber}");
            col.Item().Text(t => { t.Span("Khách hàng: ").SemiBold(); t.Span(d.CustomerName); });
            col.Item().Text(t => { t.Span("Giao tới: ").SemiBold(); t.Span(d.Address); });
            var receiver = string.Join(" · ", new[] { d.ReceiverName, d.ReceiverPhone ?? d.CustomerPhone }.Where(x => !string.IsNullOrWhiteSpace(x)));
            if (receiver.Length > 0) col.Item().Text("Người nhận: " + receiver);
            if (d.ScheduledAt is { } at) col.Item().Text($"Hẹn giao: {at:HH:mm dd/MM/yyyy}");
            var driver = string.Join(" · ", new[] { d.DriverName, d.Vehicle }.Where(x => !string.IsNullOrWhiteSpace(x)));
            if (driver.Length > 0) col.Item().Text("Tài xế/xe: " + driver);
            col.Item().PaddingTop(4).Table(t =>
            {
                t.ColumnsDefinition(cd =>
                {
                    cd.ConstantColumn(22);
                    cd.RelativeColumn(5);
                    cd.RelativeColumn(1.3f);
                    cd.RelativeColumn(1.5f);
                    cd.RelativeColumn(1.6f);
                });
                t.Header(h =>
                {
                    foreach (var title in new[] { "#", "Tên hàng", "ĐVT", "SL giao", "Thực nhận" })
                        h.Cell().BorderBottom(0.8f).PaddingVertical(2).Text(title).SemiBold();
                });
                var i = 0;
                foreach (var l in d.Lines)
                {
                    t.Cell().Element(Cell).Text((++i).ToString());
                    t.Cell().Element(Cell).Text(l.ProductName);
                    t.Cell().Element(Cell).Text(l.UnitName);
                    t.Cell().Element(Cell).AlignRight().Text(Q(l.Quantity));
                    t.Cell().Element(Cell).AlignRight().Text(l.DeliveredQuantity is { } q ? Q(q) : "");
                }
            });
            if (d.CodAmount > 0) Row(col, "Tiền thu hộ", M(d.CodAmount), bold: true);
            if (d.Note is { Length: > 0 } note) col.Item().Text("Ghi chú: " + note);
            col.Item().PaddingTop(10).Row(r =>
            {
                foreach (var who in new[] { "Người nhận hàng", "Tài xế", "Thủ kho" })
                    r.RelativeItem().Column(c =>
                    {
                        c.Item().AlignCenter().Text(who).SemiBold();
                        c.Item().AlignCenter().Text("(ký, ghi rõ họ tên)").Italic().FontSize(8);
                        c.Item().Height(40);
                    });
            });
        });
    }
}
