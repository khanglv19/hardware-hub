using HardwareHub.Application.Abstractions.Services;

namespace HardwareHub.Application.DataExchange;

/// <summary>Cột của file mẫu: tiêu đề chuẩn, các tên khác hay gặp trong file Excel cũ, có bắt buộc không.</summary>
public sealed record SheetColumn(string Key, string Header, bool Required = false, string? Note = null, params string[] Aliases);

/// <summary>
/// Một dòng đọc từ Excel theo Key của cột: chữ như hiển thị, và số thật nếu ô là ô số
/// (để không phải đoán "1.125" là một nghìn hay một phẩy).
/// </summary>
public sealed record SheetRow(int RowNumber, IReadOnlyDictionary<string, string?> Values, IReadOnlyDictionary<string, decimal>? Numbers = null)
{
    public string? this[string key] => Values.TryGetValue(key, out var v) && !string.IsNullOrWhiteSpace(v) ? v.Trim() : null;

    public bool TryNumber(string key, out decimal value)
    {
        if (Numbers is not null && Numbers.TryGetValue(key, out value)) return true;
        return ImportText.TryNumber(this[key], out value);
    }
}

public sealed record SheetData(IReadOnlyList<SheetRow> Rows, IReadOnlyList<string> MissingColumns, IReadOnlyList<string> UnknownHeaders);

/// <summary>Bảng xuất Excel: tiêu đề, cột, dòng dữ liệu (số giữ kiểu số để tính tiếp trong Excel).</summary>
public sealed record ExportTable(string SheetName, string Title, string? Subtitle, IReadOnlyList<ExportColumn> Columns, IReadOnlyList<object?[]> Rows,
    bool TotalRow = false);

public enum ExportFormat { Text, Money, Quantity, Date, DateTime, Percent }

public sealed record ExportColumn(string Header, ExportFormat Format = ExportFormat.Text, double Width = 0, bool Sum = false);

/// <summary>Đọc/ghi Excel (ClosedXML ở hạ tầng). Application chỉ biết dòng và cột.</summary>
public interface ISpreadsheetService
{
    /// <summary>Tìm dòng tiêu đề trong 10 dòng đầu của sheet đầu tiên (hoặc sheet tên <paramref name="sheetName"/>), ghép cột theo tên.</summary>
    SheetData Read(Stream file, IReadOnlyList<SheetColumn> columns, string? sheetName = null);

    byte[] WriteTemplate(string sheetName, IReadOnlyList<SheetColumn> columns, IReadOnlyList<string?[]> examples,
        IReadOnlyDictionary<string, IReadOnlyList<string>>? choices = null);

    /// <param name="store">Tên, địa chỉ cửa hàng in ở đầu bảng.</param>
    byte[] Write(StoreOptions store, params ExportTable[] tables);
}
