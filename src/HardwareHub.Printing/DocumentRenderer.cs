using System.Globalization;
using HardwareHub.Application.Abstractions.Services;
using HardwareHub.Application.Documents;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace HardwareHub.Printing;

/// <summary>
/// Dựng chứng từ bằng QuestPDF (giấy phép Community, miễn phí cho doanh nghiệp nhỏ).
/// Nằm riêng để app ở quầy in được mà không phải mang theo phần truy cập CSDL.
/// </summary>
public sealed class DocumentRenderer : IDocumentRenderer
{
    static DocumentRenderer()
    {
        QuestPDF.Settings.License = LicenseType.Community;
        QuestPDF.Settings.UseSystemFonts = true; // Arial có sẵn trên Windows, đủ dấu tiếng Việt
    }

    public byte[] RenderPdf(StoreOptions store, PrintableDocument document, PaperSize size) => new DocumentLayouts(store).Build(document, size).GeneratePdf();

    public IReadOnlyList<byte[]> RenderImages(StoreOptions store, PrintableDocument document, PaperSize size, int dpi) =>
        new DocumentLayouts(store).Build(document, size).GenerateImages(new ImageGenerationSettings { RasterDpi = dpi, ImageFormat = ImageFormat.Png }).ToList();
}

/// <summary>Bố cục từng loại chứng từ, đầu trang là thông tin cửa hàng.</summary>
internal sealed partial class DocumentLayouts(StoreOptions store)
{
    private static readonly CultureInfo Vi = CultureInfo.GetCultureInfo("vi-VN");
    /// <summary>Arial có sẵn trên Windows; máy Linux (chạy test) dùng Liberation Sans cùng kích thước chữ.</summary>
    private static readonly string Font = OperatingSystem.IsWindows() ? "Arial" : "Liberation Sans";

    public IDocument Build(PrintableDocument document, PaperSize size) => document switch
    {
        InvoicePrint p => Create(size, c => Invoice(c, p.Invoice, p.Copy, size)),
        DebtStatementPrint p => Create(size == PaperSize.K80 ? PaperSize.A4 : size, c => Statement(c, p.Statement)),
        DebtPaymentPrint p => Create(size, c => PaymentSlip(c, p.Payment, size)),
        PurchasePrint p => Create(size == PaperSize.K80 ? PaperSize.A5 : size, c => Purchase(c, p.Receipt)),
        StockCountPrint p => Create(PaperSize.A4, c => StockCountSheet(c, p.Count, p.ShowResult)),
        CloseOutPrint p => Create(size, c => CloseOutSlip(c, p.CloseOut, p.Cashier)),
        _ => throw new NotSupportedException(document.GetType().Name),
    };

    private static IDocument Create(PaperSize size, Action<IContainer> content) => Document.Create(doc => doc.Page(page =>
    {
        switch (size)
        {
            case PaperSize.K80:
                page.ContinuousSize(80, Unit.Millimetre);
                page.Margin(3, Unit.Millimetre);
                page.DefaultTextStyle(t => t.FontFamily(Font).FontSize(8.5f));
                break;
            case PaperSize.A6:
                page.Size(PageSizes.A6);
                page.Margin(6, Unit.Millimetre);
                page.DefaultTextStyle(t => t.FontFamily(Font).FontSize(8));
                break;
            case PaperSize.A5:
                page.Size(PageSizes.A5);
                page.Margin(10, Unit.Millimetre);
                page.DefaultTextStyle(t => t.FontFamily(Font).FontSize(9.5f));
                break;
            default:
                page.Size(PageSizes.A4);
                page.Margin(14, Unit.Millimetre);
                page.DefaultTextStyle(t => t.FontFamily(Font).FontSize(10));
                break;
        }
        page.Content().Element(content);
    }));

    private static string M(long amount) => amount.ToString("N0", Vi);
    private static string Q(decimal qty) => qty.ToString("#,0.###", Vi);
    private static string D(DateTime? d) => d?.ToString("dd/MM/yyyy HH:mm", Vi) ?? "";

    private void StoreHeader(ColumnDescriptor col, bool compact)
    {
        col.Item().AlignCenter().Text(store.Name).Bold().FontSize(compact ? 11 : 14);
        if (!string.IsNullOrWhiteSpace(store.Address)) col.Item().AlignCenter().Text(store.Address);
        if (!string.IsNullOrWhiteSpace(store.Phone)) col.Item().AlignCenter().Text("ĐT: " + store.Phone);
    }

    private static void Row(ColumnDescriptor col, string label, string value, bool bold = false) =>
        col.Item().Row(r =>
        {
            r.RelativeItem().Text(label);
            var t = r.AutoItem().Text(value);
            if (bold) t.Bold();
        });
}
