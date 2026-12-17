using HardwareHub.Application.Inventory;
using HardwareHub.Domain.Inventory;
using QuestPDF.Fluent;
using QuestPDF.Infrastructure;

namespace HardwareHub.Infrastructure.Documents;

internal sealed partial class DocumentRenderer
{
    private void StockCountSheet(IContainer container, StockCountDto c, bool showResult)
    {
        container.Column(col =>
        {
            col.Spacing(4);
            StoreHeader(col, false);
            col.Item().PaddingTop(6).AlignCenter().Text(showResult ? "BIÊN BẢN KIỂM KHO" : "PHIẾU ĐẾM HÀNG").Bold().FontSize(13);
            col.Item().AlignCenter().Text($"Số: {c.Number}   Bắt đầu: {D(c.StartedAt)}   Phạm vi: {c.Scope}");
            col.Item().PaddingTop(4).Table(t =>
            {
                t.ColumnsDefinition(cd =>
                {
                    cd.ConstantColumn(24);
                    cd.RelativeColumn(1.6f);
                    cd.RelativeColumn(5);
                    cd.RelativeColumn(1.2f);
                    if (showResult)
                    {
                        cd.RelativeColumn(1.5f);
                        cd.RelativeColumn(1.5f);
                        cd.RelativeColumn(1.5f);
                        if (c.IncludesCost) cd.RelativeColumn(2);
                    }
                    else
                    {
                        cd.RelativeColumn(2);
                        cd.RelativeColumn(3);
                    }
                });
                string[] headers = showResult
                    ? c.IncludesCost ? ["#", "Mã", "Tên hàng", "ĐVT", "Sổ sách", "Thực đếm", "Chênh lệch", "Giá trị CL"] : ["#", "Mã", "Tên hàng", "ĐVT", "Sổ sách", "Thực đếm", "Chênh lệch"]
                    : ["#", "Mã", "Tên hàng", "ĐVT", "Số đếm", "Ghi chú"];
                t.Header(h =>
                {
                    foreach (var title in headers) h.Cell().BorderBottom(0.8f).PaddingVertical(2).Text(title).SemiBold();
                });
                var i = 0;
                foreach (var l in showResult ? c.Lines.Where(l => l.Counted is not null) : c.Lines)
                {
                    t.Cell().Element(Cell).Text((++i).ToString());
                    t.Cell().Element(Cell).Text(l.Code);
                    t.Cell().Element(Cell).Text(l.Name);
                    t.Cell().Element(Cell).Text(l.BaseUnit);
                    if (showResult)
                    {
                        t.Cell().Element(Cell).AlignRight().Text(Q(l.Snapshot));
                        t.Cell().Element(Cell).AlignRight().Text(Q(l.Counted ?? 0));
                        var v = t.Cell().Element(Cell).AlignRight().Text((l.Variance ?? 0) > 0 ? "+" + Q(l.Variance!.Value) : Q(l.Variance ?? 0));
                        if (l.Variance is not null and not 0) v.SemiBold();
                        if (c.IncludesCost) t.Cell().Element(Cell).AlignRight().Text(l.VarianceValue == 0 ? "" : M(l.VarianceValue));
                    }
                    else
                    {
                        // Ô trống để ghi tay, cao hơn cho dễ viết
                        t.Cell().BorderBottom(0.3f).Height(18).Text("");
                        t.Cell().BorderBottom(0.3f).Height(18).Text("");
                    }
                }
            });
            if (showResult)
            {
                if (c.IncludesCost)
                {
                    Row(col, "Thừa (giá trị)", M(c.Surplus));
                    Row(col, "Thiếu (giá trị)", M(c.Shortage));
                    Row(col, "Chênh lệch thuần", M(c.Surplus + c.Shortage), bold: true);
                }
                col.Item().Text(c.Status == StockCountStatus.Approved
                    ? $"Đã duyệt: {D(c.ApprovedAt)} bởi {c.ApprovedByName}" + (c.Note is { Length: > 0 } n ? $" ({n})" : "")
                    : "Chưa duyệt");
            }
            col.Item().PaddingTop(16).Row(r =>
            {
                r.RelativeItem().AlignCenter().Text("Người đếm").SemiBold();
                r.RelativeItem().AlignCenter().Text("Thủ kho").SemiBold();
                r.RelativeItem().AlignCenter().Text("Chủ cửa hàng").SemiBold();
            });
        });
    }
}
