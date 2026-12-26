using HardwareHub.Api.Security;
using HardwareHub.Application.Abstractions;
using HardwareHub.Application.Abstractions.Messaging;
using HardwareHub.Application.DataExchange;
using HardwareHub.Domain.Identity;

namespace HardwareHub.Api.Endpoints;

/// <summary>
/// Nhập, xuất Excel. File được gửi nguyên trong thân yêu cầu ở cả bước xem trước lẫn bước nhập, máy chủ không giữ lại file nào.
/// </summary>
internal static class DataEndpoints
{
    private const int MaxFileBytes = 10 * 1024 * 1024;

    public static void MapData(this IEndpointRouteBuilder api)
    {
        var data = api.MapGroup("").Require(Permission.ImportData);
        data.MapGet("/imports/{kind}/template", async (ImportKind kind, IDispatcher app, CancellationToken ct) =>
            Files.Excel(await app.QueryAsync(new GetImportTemplateQuery(kind), ct)));
        data.MapPost("/imports/{kind}/preview", async (ImportKind kind, HttpRequest request, ISpreadsheetService excel, IDispatcher app, CancellationToken ct) =>
        {
            var sheet = await ReadAsync(kind, request, excel, ct);
            var preview = await app.QueryAsync(new PreviewImportQuery(kind, sheet.Rows), ct);
            return new { preview.Rows, preview.Valid, sheet.UnknownHeaders };
        });
        data.MapPost("/imports/{kind}", async (ImportKind kind, HttpRequest request, ISpreadsheetService excel, IDispatcher app, CancellationToken ct) =>
        {
            var sheet = await ReadAsync(kind, request, excel, ct);
            return new { imported = (await app.SendAsync(new ImportDataCommand(kind, sheet.Rows), ct)).Valid };
        });
        data.MapGet("/exports/{kind}", async (ExportKind kind, DateOnly? from, DateOnly? to, IDispatcher app, CancellationToken ct) =>
            Files.Excel(await app.QueryAsync(new ExportQuery(kind, from, to), ct)));

        // Bộ dữ liệu mẫu đi qua đúng luồng nhập Excel; mã đã có thì bỏ qua nên bấm lại không thêm trùng
        data.MapPost("/sample-data", async (IDispatcher app, CancellationToken ct) =>
        {
            var products = await app.SendAsync(new ImportDataCommand(ImportKind.Products, SampleData.ProductRows()), ct);
            var suppliers = await app.SendAsync(new ImportDataCommand(ImportKind.Suppliers, SampleData.SupplierRows()), ct);
            await app.SendAsync(new ImportDataCommand(ImportKind.OpeningStock, SampleData.OpeningStockRows()), ct);
            return new { products = products.Valid, suppliers = suppliers.Valid };
        });
    }

    private static async Task<SheetData> ReadAsync(ImportKind kind, HttpRequest request, ISpreadsheetService excel, CancellationToken ct)
    {
        if (request.ContentLength is null or 0) throw new ValidationException(["Chưa chọn file Excel."]);
        if (request.ContentLength > MaxFileBytes) throw new ValidationException(["File lớn hơn 10 MB. Hãy tách thành nhiều file nhỏ hơn."]);
        using var file = new MemoryStream();
        await request.Body.CopyToAsync(file, ct);
        file.Position = 0;

        var sheet = excel.Read(file, ImportTemplates.For(kind));
        if (sheet.MissingColumns.Count > 0)
            throw new ValidationException([$"File thiếu cột bắt buộc: {string.Join(", ", sheet.MissingColumns)}. Đổi tên tiêu đề cột cho khớp file mẫu."
                + (sheet.UnknownHeaders.Count > 0 ? $" Các cột đang có: {string.Join(", ", sheet.UnknownHeaders)}." : "")]);
        return sheet;
    }
}
