using HardwareHub.Application.Cash;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace HardwareHub.Printing;

internal sealed partial class DocumentLayouts
{
    /// <summary>Phiếu kết toán ca, giấy 80mm: số tờ từng mệnh giá, tiền lý thuyết, dự phòng, chênh lệch, tiền cần nộp, doanh thu theo phương thức.</summary>
    private void CloseOutSlip(IContainer container, CloseOutDto k, string cashier)
    {
        container.Column(col =>
        {
            col.Spacing(2);
            StoreHeader(col, true);
            col.Item().PaddingTop(4).AlignCenter().Text("KẾT TOÁN CA").Bold().FontSize(12);
            Row(col, "Thu ngân", cashier);
            Row(col, "Mở ca", D(k.OpenedAt));
            Row(col, "Kết toán", D(k.ClosedAt ?? DateTime.Now));

            Divider(col, "Tiền mặt");
            col.Item().Table(t =>
            {
                t.ColumnsDefinition(cd => { cd.RelativeColumn(3); cd.RelativeColumn(1.4f); cd.RelativeColumn(3); });
                t.Header(h =>
                {
                    h.Cell().Text("Mệnh giá").SemiBold();
                    h.Cell().AlignRight().Text("SL").SemiBold();
                    h.Cell().AlignRight().Text("Số tiền").SemiBold();
                });
                foreach (var l in k.Count)
                {
                    t.Cell().Text(M(l.Denomination));
                    t.Cell().AlignRight().Text(l.Count.ToString());
                    t.Cell().AlignRight().Text(M(l.Amount));
                }
            });
            Row(col, "Tổng tiền đếm được", M(k.CountedCash ?? 0), bold: true);

            Divider(col, "Đối chiếu");
            Row(col, "Doanh thu tiền mặt", M(k.CashRevenue));
            Row(col, "Tiền thu khác", M(k.CashIn));
            Row(col, "Tiền chi", M(k.CashOut));
            Row(col, "Dự phòng", M(k.Float));
            Row(col, "Tiền lý thuyết", M(k.ExpectedCash), bold: true);
            Row(col, "Tiền đếm được", M(k.CountedCash ?? 0));
            Row(col, "Chênh lệch", Signed(k.Variance ?? 0), bold: true);
            Row(col, "TIỀN CẦN NỘP", M(k.CashToHandIn ?? 0), bold: true);

            // Người nhận tiền thấy ngay tiền chi vào việc gì; khoản đã hủy chỉ xem trên web
            if (k.Expenses.Where(e => e.CancelReason is null).ToList() is { Count: > 0 } expenses)
            {
                Divider(col, "Chi vặt trong ca");
                foreach (var e in expenses) Row(col, e.Note, M(e.Amount));
            }

            Divider(col, "Doanh thu theo thanh toán");
            foreach (var p in k.RevenueByMethod) Row(col, p.Name, M(p.Amount));
            Row(col, "Tổng doanh thu", M(k.Revenue), bold: true);

            col.Item().PaddingTop(10).Row(r =>
            {
                r.RelativeItem().AlignCenter().Text("Thu ngân").Italic();
                r.RelativeItem().AlignCenter().Text("Người nhận tiền").Italic();
            });
            col.Item().Height(28);
        });
    }

    private static void Divider(ColumnDescriptor col, string title) =>
        col.Item().PaddingTop(4).Row(r =>
        {
            r.RelativeItem().AlignMiddle().LineHorizontal(0.5f).LineDashPattern([2f, 2f]).LineColor(Colors.Grey.Darken1);
            r.AutoItem().PaddingHorizontal(4).Text(title).SemiBold();
            r.RelativeItem().AlignMiddle().LineHorizontal(0.5f).LineDashPattern([2f, 2f]).LineColor(Colors.Grey.Darken1);
        });

    private static string Signed(long amount) => amount > 0 ? "+" + M(amount) : M(amount);
}
