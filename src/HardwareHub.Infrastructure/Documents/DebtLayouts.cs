using HardwareHub.Application.Debts;
using HardwareHub.Application.Documents;
using HardwareHub.Application.Purchasing;
using HardwareHub.Domain.Common;
using HardwareHub.Domain.Debts;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace HardwareHub.Infrastructure.Documents;

internal sealed partial class DocumentRenderer
{
    private static IContainer Cell(IContainer c) => c.BorderBottom(0.3f).BorderColor(Colors.Grey.Lighten1).PaddingVertical(2);

    /// <summary>Sao kê công nợ gửi khách/nhà thầu đối chiếu cuối tháng.</summary>
    private void Statement(IContainer container, DebtStatementDto s)
    {
        container.Column(col =>
        {
            col.Spacing(4);
            StoreHeader(col, false);
            col.Item().PaddingTop(6).AlignCenter().Text("BẢNG ĐỐI CHIẾU CÔNG NỢ").Bold().FontSize(14);
            col.Item().AlignCenter().Text($"Từ {s.From:dd/MM/yyyy} đến {s.To:dd/MM/yyyy}");
            col.Item().PaddingTop(4).Text(t =>
            {
                t.Span(s.PartyType == PartyType.Customer ? "Khách hàng: " : "Nhà cung cấp: ").SemiBold();
                t.Span($"{s.PartyName} ({s.PartyCode})");
            });
            if (!string.IsNullOrWhiteSpace(s.Phone)) col.Item().Text("ĐT: " + s.Phone);
            if (!string.IsNullOrWhiteSpace(s.Address)) col.Item().Text("Địa chỉ: " + s.Address);

            col.Item().PaddingTop(6).Table(t =>
            {
                t.ColumnsDefinition(cd =>
                {
                    cd.RelativeColumn(2.2f);
                    cd.RelativeColumn(2.2f);
                    cd.RelativeColumn(3.5f);
                    cd.RelativeColumn(2);
                    cd.RelativeColumn(2);
                    cd.RelativeColumn(2.2f);
                });
                t.Header(h =>
                {
                    foreach (var title in new[] { "Ngày", "Chứng từ", "Diễn giải", s.PartyType == PartyType.Customer ? "Phát sinh nợ" : "Nhập hàng", "Đã trả", "Còn nợ" })
                        h.Cell().BorderBottom(0.8f).PaddingVertical(2).Text(title).SemiBold();
                });
                t.Cell().ColumnSpan(5).Element(Cell).Text("Nợ đầu kỳ").Italic();
                t.Cell().Element(Cell).AlignRight().Text(M(s.OpeningBalance)).SemiBold();
                foreach (var l in s.Lines)
                {
                    t.Cell().Element(Cell).Text(l.At.ToString("dd/MM/yyyy"));
                    t.Cell().Element(Cell).Text(l.DocumentNumber);
                    t.Cell().Element(Cell).Text(l.Description);
                    t.Cell().Element(Cell).AlignRight().Text(l.Increase > 0 ? M(l.Increase) : "");
                    t.Cell().Element(Cell).AlignRight().Text(l.Decrease > 0 ? M(l.Decrease) : "");
                    t.Cell().Element(Cell).AlignRight().Text(M(l.Balance));
                }
            });

            Row(col, "Tổng phát sinh trong kỳ", M(s.Lines.Sum(l => l.Increase)));
            Row(col, "Tổng đã trả trong kỳ", M(s.Lines.Sum(l => l.Decrease)));
            Row(col, "NỢ CUỐI KỲ", M(s.ClosingBalance), bold: true);
            if (!string.IsNullOrWhiteSpace(_store.BankInfo)) col.Item().PaddingTop(4).Text("Chuyển khoản: " + _store.BankInfo);

            col.Item().PaddingTop(16).Row(r =>
            {
                r.RelativeItem().AlignCenter().Text(s.PartyType == PartyType.Customer ? "Khách hàng xác nhận" : "Nhà cung cấp xác nhận").Italic();
                r.RelativeItem().AlignCenter().Text("Cửa hàng").Italic();
            });
        });
    }

    /// <summary>Phiếu thu nợ (đưa khách) hoặc phiếu chi trả NCC.</summary>
    private void PaymentSlip(IContainer container, DebtPaymentDto p, PaperSize size)
    {
        var compact = size == PaperSize.K80;
        var customer = p.PartyType == PartyType.Customer;
        container.Column(col =>
        {
            col.Spacing(compact ? 2 : 4);
            StoreHeader(col, compact);
            col.Item().PaddingTop(4).AlignCenter().Text(p.IsWriteOff ? "PHIẾU XÓA NỢ" : customer ? "PHIẾU THU NỢ" : "PHIẾU CHI TRẢ NỢ NCC")
                .Bold().FontSize(compact ? 11 : 13);
            col.Item().AlignCenter().Text($"Số: {p.Number}   {D(p.PaidAt)}");
            col.Item().PaddingTop(4).Text(t => { t.Span(customer ? "Khách: " : "Nhà cung cấp: ").SemiBold(); t.Span(p.PartyName); });
            Row(col, "Số tiền", M(p.Amount), bold: true);
            if (p.Method is { } m) Row(col, "Hình thức", m == PaymentMethod.Cash ? "Tiền mặt" : "Chuyển khoản");
            if (p.Allocations.Count > 0)
            {
                col.Item().PaddingTop(4).Text("Trừ vào:").SemiBold();
                foreach (var a in p.Allocations) Row(col, "  " + a.DocumentNumber, M(a.Amount));
            }
            Row(col, "Còn nợ sau phiếu này", M(p.BalanceAfter), bold: true);
            if (!string.IsNullOrWhiteSpace(p.Note)) col.Item().Text("Ghi chú: " + p.Note).Italic();
            col.Item().Text("Người lập: " + p.CreatedByName);
            col.Item().PaddingTop(compact ? 8 : 12).Row(r =>
            {
                r.RelativeItem().AlignCenter().Text(customer ? "Người nộp" : "Người nhận").Italic();
                r.RelativeItem().AlignCenter().Text("Người lập").Italic();
            });
            col.Item().PaddingTop(compact ? 24 : 36).Text("");
        });
    }

    private void Purchase(IContainer container, PurchaseDetailDto r)
    {
        container.Column(col =>
        {
            col.Spacing(4);
            StoreHeader(col, false);
            col.Item().PaddingTop(6).AlignCenter().Text("PHIẾU NHẬP HÀNG").Bold().FontSize(13);
            col.Item().AlignCenter().Text($"Số: {r.Number}   {D(r.ReceivedAt)}");
            col.Item().Text(t => { t.Span("Nhà cung cấp: ").SemiBold(); t.Span(r.SupplierName); });
            if (r.SupplierReference is { Length: > 0 } refNo) col.Item().Text("Số phiếu NCC: " + refNo);
            col.Item().PaddingTop(4).Table(t =>
            {
                t.ColumnsDefinition(cd =>
                {
                    cd.RelativeColumn(5);
                    cd.RelativeColumn(1.4f);
                    cd.RelativeColumn(1.6f);
                    cd.RelativeColumn(2);
                    cd.RelativeColumn(2.2f);
                });
                t.Header(h =>
                {
                    foreach (var title in new[] { "Tên hàng", "ĐVT", "SL", "Giá nhập", "Thành tiền" })
                        h.Cell().BorderBottom(0.8f).PaddingVertical(2).Text(title).SemiBold();
                });
                foreach (var l in r.Lines)
                {
                    t.Cell().Element(Cell).Text(l.ActualBaseQuantity is { } a ? $"{l.ProductName} (cân thực {Q(a)})" : l.ProductName);
                    t.Cell().Element(Cell).Text(l.UnitName);
                    t.Cell().Element(Cell).AlignRight().Text(Q(l.Quantity));
                    t.Cell().Element(Cell).AlignRight().Text(M(l.UnitCost));
                    t.Cell().Element(Cell).AlignRight().Text(M(l.Amount));
                }
            });
            Row(col, "Tiền hàng", M(r.GoodsTotal));
            if (r.FreightCost > 0) Row(col, "Phí vận chuyển", M(r.FreightCost));
            Row(col, "TỔNG", M(r.Total), bold: true);
            Row(col, "Đã trả", M(r.Paid));
            Row(col, "Còn nợ NCC", M(r.Payable), bold: true);
            col.Item().Text("Người nhập: " + r.CreatedByName);
        });
    }
}
