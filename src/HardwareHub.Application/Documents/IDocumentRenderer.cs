using HardwareHub.Application.Sales;

namespace HardwareHub.Application.Documents;

public enum PaperSize
{
    K80 = 1, // Máy in nhiệt 80 mm
    A5 = 2,
    A4 = 3,
    A6 = 4, // Phiếu kết toán lưu PDF khi không có máy in
}

/// <summary>
/// Dựng chứng từ in (hóa đơn, báo giá, sao kê) thành PDF để gửi Zalo, hoặc thành ảnh để in thẳng ra máy in.
/// Một bố cục duy nhất cho cả hai đầu ra.
/// </summary>
public interface IDocumentRenderer
{
    byte[] RenderPdf(PrintableDocument document, PaperSize size);
    IReadOnlyList<byte[]> RenderImages(PrintableDocument document, PaperSize size, int dpi);
}

/// <summary>Các loại chứng từ in được.</summary>
public abstract record PrintableDocument;

public sealed record InvoicePrint(InvoiceDetailDto Invoice) : PrintableDocument;

public sealed record DebtStatementPrint(Debts.DebtStatementDto Statement) : PrintableDocument;

public sealed record DebtPaymentPrint(Debts.DebtPaymentDto Payment) : PrintableDocument;

public sealed record PurchasePrint(Purchasing.PurchaseDetailDto Receipt) : PrintableDocument;

/// <summary>Phiếu kiểm kho. <paramref name="ShowResult"/> = false: phiếu đếm để trống, không in số tồn để người đếm không bị ảnh hưởng.</summary>
public sealed record StockCountPrint(Inventory.StockCountDto Count, bool ShowResult) : PrintableDocument;

public sealed record QuotationPrint(Sales.QuotationDetailDto Quotation) : PrintableDocument;

public sealed record DeliveryPrint(Sales.DeliveryDetailDto Delivery) : PrintableDocument;

/// <summary>Phiếu kết toán ca (giấy 80mm).</summary>
public sealed record CloseOutPrint(Cash.CloseOutDto CloseOut, string Cashier) : PrintableDocument;
