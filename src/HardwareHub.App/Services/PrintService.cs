using System.Drawing;
using System.Drawing.Printing;
using HardwareHub.Application.Abstractions.Services;
using HardwareHub.Application.Documents;
using HardwareHub.Contracts;
using Microsoft.Extensions.Logging;
using PaperSize = HardwareHub.Application.Documents.PaperSize;

namespace HardwareHub.App.Services;

public sealed class PrintingOptions
{
    public const string Section = "Printing";
    /// <summary>Tên máy in nhiệt K80 trong Windows; để trống = máy in mặc định.</summary>
    public string? ReceiptPrinter { get; set; }
    /// <summary>Máy in A4/A5 cho hóa đơn nhiều dòng, sao kê.</summary>
    public string? DocumentPrinter { get; set; }
    public int ReceiptDpi { get; set; } = 203;
    public int DocumentDpi { get; set; } = 200;
    public PaperSize DefaultInvoicePaper { get; set; } = PaperSize.K80;
}

/// <summary>
/// In chứng từ: dựng ảnh từ cùng bố cục với PDF (QuestPDF) rồi gửi ra máy in qua driver Windows,
/// nên in được tiếng Việt trên mọi máy in nhiệt có driver, không phụ thuộc bảng mã ESC/POS.
/// </summary>
public sealed class PrintService(HardwareHubClient api, IDocumentRenderer renderer, StoreOptions store, PrintingOptions options, ILogger<PrintService> logger)
{
    public static IReadOnlyList<string> InstalledPrinters() => PrinterSettings.InstalledPrinters.Cast<string>().ToList();

    public async Task PrintInvoiceAsync(Guid invoiceId, PaperSize size)
    {
        // Máy chủ đếm số lần in: từ lần thứ hai hóa đơn có chữ "Bản in lại"
        var (invoice, copy) = await api.PrintInvoiceAsync(invoiceId);
        await PrintAsync(new InvoicePrint(invoice, copy), size, invoice.Number ?? "hoa-don");
    }

    public async Task<string> SaveInvoicePdfAsync(Guid invoiceId, PaperSize size)
    {
        var (invoice, copy) = await api.PrintInvoiceAsync(invoiceId);
        return SavePdf(new InvoicePrint(invoice, copy), size, invoice.Number ?? "hoa-don");
    }

    public Task PrintAsync(PrintableDocument document, PaperSize size, string jobName) => Task.Run(() =>
    {
        var receipt = size == PaperSize.K80;
        var dpi = receipt ? options.ReceiptDpi : options.DocumentDpi;
        var pages = renderer.RenderImages(store, document, size, dpi).Select(b => new Bitmap(new MemoryStream(b))).ToList();
        try
        {
            using var doc = new PrintDocument { DocumentName = jobName };
            var printer = receipt ? options.ReceiptPrinter : options.DocumentPrinter;
            if (!string.IsNullOrWhiteSpace(printer)) doc.PrinterSettings.PrinterName = printer;
            if (!doc.PrinterSettings.IsValid) throw new InvalidOperationException($"Không tìm thấy máy in \"{printer}\".");
            doc.OriginAtMargins = false;
            doc.DefaultPageSettings.Margins = new Margins(0, 0, 0, 0);

            if (receipt)
            {
                // Khổ 80 mm, chiều dài theo nội dung (đơn vị 1/100 inch).
                var first = pages[0];
                doc.DefaultPageSettings.PaperSize = new System.Drawing.Printing.PaperSize("K80", 315, (int)(first.Height * 100.0 / dpi) + 20);
            }
            else if (size == PaperSize.A5)
            {
                var a5 = doc.PrinterSettings.PaperSizes.Cast<System.Drawing.Printing.PaperSize>().FirstOrDefault(p => p.Kind == PaperKind.A5);
                if (a5 is not null) doc.DefaultPageSettings.PaperSize = a5;
            }

            var index = 0;
            doc.PrintPage += (_, e) =>
            {
                var img = pages[index++];
                var bounds = e.PageBounds;
                var scale = Math.Min(bounds.Width / (img.Width * 100f / dpi), 1f);
                var w = img.Width * 100f / dpi * scale;
                var h = img.Height * 100f / dpi * scale;
                e.Graphics!.DrawImage(img, 0, 0, w, h);
                e.HasMorePages = index < pages.Count;
            };
            doc.Print();
            logger.LogInformation("Đã in {Job} ({Size}) ra {Printer}", jobName, size, doc.PrinterSettings.PrinterName);
        }
        finally
        {
            pages.ForEach(p => p.Dispose());
        }
    });

    public string SavePdf(PrintableDocument document, PaperSize size, string fileName)
    {
        var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "HardwareHub");
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, $"{fileName}.pdf");
        File.WriteAllBytes(path, renderer.RenderPdf(store, document, size));
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(path) { UseShellExecute = true });
        return path;
    }
}
