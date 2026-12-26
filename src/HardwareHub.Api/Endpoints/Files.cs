using HardwareHub.Application.Abstractions.Messaging;
using HardwareHub.Application.DataExchange;
using HardwareHub.Application.Documents;
using HardwareHub.Application.Settings;

namespace HardwareHub.Api.Endpoints;

internal static class Files
{
    private const string ExcelType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    /// <summary>Dựng PDF với tên và địa chỉ cửa hàng đang lưu trong cài đặt.</summary>
    public static async Task<IResult> PdfAsync(this IDocumentRenderer renderer, IDispatcher app, PrintableDocument document, PaperSize size, string name, CancellationToken ct)
    {
        var store = (await app.QueryAsync(new GetStoreSettingsQuery(), ct)).Store;
        return Results.File(renderer.RenderPdf(store, document, size), "application/pdf", $"{name}.pdf");
    }

    public static IResult Excel(ExportFile file) => Results.File(file.Content, ExcelType, file.FileName);
}
