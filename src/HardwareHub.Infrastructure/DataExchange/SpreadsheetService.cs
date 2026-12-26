using ClosedXML.Excel;
using HardwareHub.Application.Abstractions;
using HardwareHub.Application.Abstractions.Services;
using HardwareHub.Application.DataExchange;
using HardwareHub.Domain.Common;

namespace HardwareHub.Infrastructure.DataExchange;

/// <summary>Đọc/ghi .xlsx bằng ClosedXML.</summary>
internal sealed class SpreadsheetService : ISpreadsheetService
{
    public SheetData Read(Stream file, IReadOnlyList<SheetColumn> columns, string? sheetName = null)
    {
        using var wb = Open(file);
        var ws = sheetName is not null && wb.TryGetWorksheet(sheetName, out var named) ? named : wb.Worksheets.First();
        var used = ws.RangeUsed();
        if (used is null) return new SheetData([], columns.Where(c => c.Required).Select(c => c.Header).ToList(), []);

        var keyOf = new Dictionary<string, string>();
        foreach (var c in columns)
            foreach (var name in c.Aliases.Append(c.Header))
                keyOf.TryAdd(TextNormalizer.ToSearchKey(name), c.Key);

        // Tìm dòng tiêu đề: dòng trong 10 dòng đầu ghép được nhiều cột nhất (file cũ hay có tiêu đề cửa hàng ở trên).
        var lastCol = used.LastColumn().ColumnNumber();
        var firstRow = used.FirstRow().RowNumber();
        var lastRow = used.LastRow().RowNumber();
        var bestRow = firstRow;
        var bestMap = new Dictionary<int, string>();
        for (var r = firstRow; r <= Math.Min(firstRow + 9, lastRow); r++)
        {
            var map = new Dictionary<int, string>();
            for (var c = 1; c <= lastCol; c++)
            {
                var header = TextNormalizer.ToSearchKey(ws.Cell(r, c).GetFormattedString().Replace("*", ""));
                if (header.Length > 0 && keyOf.TryGetValue(header, out var key) && !map.ContainsValue(key)) map[c] = key;
            }
            if (map.Count > bestMap.Count) { bestMap = map; bestRow = r; }
        }

        var unknown = new List<string>();
        for (var c = 1; c <= lastCol; c++)
        {
            var text = ws.Cell(bestRow, c).GetFormattedString().Trim();
            if (text.Length > 0 && !bestMap.ContainsKey(c)) unknown.Add(text);
        }
        var missing = columns.Where(c => c.Required && !bestMap.ContainsValue(c.Key)).Select(c => c.Header).ToList();

        var rows = new List<SheetRow>();
        for (var r = bestRow + 1; r <= lastRow; r++)
        {
            var values = new Dictionary<string, string?>();
            var numbers = new Dictionary<string, decimal>();
            foreach (var (col, key) in bestMap)
            {
                var cell = ws.Cell(r, col);
                if (cell.DataType == XLDataType.Number) numbers[key] = (decimal)cell.GetDouble();
                var text = cell.DataType == XLDataType.Number ? cell.GetDouble().ToString(System.Globalization.CultureInfo.InvariantCulture) : cell.GetFormattedString();
                values[key] = string.IsNullOrWhiteSpace(text) ? null : text.Trim();
            }
            if (values.Values.All(v => v is null)) continue;
            rows.Add(new SheetRow(r, values, numbers));
        }
        return new SheetData(rows, missing, unknown);
    }

    private static XLWorkbook Open(Stream file)
    {
        try { return new XLWorkbook(file); }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // ClosedXML báo đủ loại lỗi khi file hỏng, có mật khẩu hoặc là .xls đổi đuôi
            throw new ValidationException(["Không đọc được file. Hãy chọn file Excel dạng .xlsx, không đặt mật khẩu."]);
        }
    }

    public byte[] WriteTemplate(string sheetName, IReadOnlyList<SheetColumn> columns, IReadOnlyList<string?[]> examples,
        IReadOnlyDictionary<string, IReadOnlyList<string>>? choices = null)
    {
        using var wb = new XLWorkbook();
        var ws = wb.AddWorksheet(sheetName);
        for (var i = 0; i < columns.Count; i++)
        {
            var col = columns[i];
            var cell = ws.Cell(1, i + 1);
            cell.Value = col.Header;
            cell.Style.Font.Bold = true;
            cell.Style.Fill.BackgroundColor = col.Required ? XLColor.FromHtml("#FFE08A") : XLColor.FromHtml("#E8EEF7");
            cell.Style.Border.BottomBorder = XLBorderStyleValues.Thin;
            if (col.Note is { } note) cell.CreateComment().AddText(note);
        }
        for (var r = 0; r < examples.Count; r++)
            for (var c = 0; c < Math.Min(columns.Count, examples[r].Length); c++)
            {
                var v = examples[r][c];
                if (v is null) continue;
                var cell = ws.Cell(r + 2, c + 1);
                if (decimal.TryParse(v, System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out var d)) cell.Value = d;
                else cell.Value = v;
                cell.Style.Font.Italic = true;
                cell.Style.Font.FontColor = XLColor.Gray;
            }

        if (choices is not null)
        {
            var lists = wb.AddWorksheet("DanhSach");
            var listCol = 1;
            foreach (var (key, values) in choices)
            {
                var index = columns.ToList().FindIndex(c => c.Key == key);
                if (index < 0) continue;
                for (var i = 0; i < values.Count; i++) lists.Cell(i + 1, listCol).Value = values[i];
                var range = lists.Range(1, listCol, values.Count, listCol);
                ws.Range(2, index + 1, 2000, index + 1).CreateDataValidation().List(range, true);
                listCol++;
            }
            lists.Hide();
        }

        ws.SheetView.FreezeRows(1);
        ws.Columns(1, columns.Count).AdjustToContents(8, 40);
        return Save(wb);
    }

    public byte[] Write(StoreOptions store, params ExportTable[] tables)
    {
        using var wb = new XLWorkbook();
        foreach (var t in tables)
        {
            var ws = wb.AddWorksheet(SafeName(t.SheetName));
            var n = t.Columns.Count;
            ws.Cell(1, 1).Value = store.Name;
            ws.Cell(1, 1).Style.Font.Bold = true;
            ws.Cell(2, 1).Value = string.Join(" · ", new[] { store.Address, store.Phone }.Where(s => !string.IsNullOrWhiteSpace(s)));
            ws.Cell(3, 1).Value = t.Title;
            ws.Range(3, 1, 3, Math.Max(1, n)).Merge().Style.Font.SetBold().Font.SetFontSize(14).Alignment.SetHorizontal(XLAlignmentHorizontalValues.Center);
            var headerRow = 5;
            if (t.Subtitle is { } sub)
            {
                ws.Cell(4, 1).Value = sub;
                ws.Range(4, 1, 4, Math.Max(1, n)).Merge().Style.Alignment.SetHorizontal(XLAlignmentHorizontalValues.Center).Font.SetItalic();
                headerRow = 6;
            }

            for (var c = 0; c < n; c++)
            {
                var cell = ws.Cell(headerRow, c + 1);
                cell.Value = t.Columns[c].Header;
                cell.Style.Font.Bold = true;
                cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#E8EEF7");
                cell.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
                cell.Style.Alignment.WrapText = true;
            }

            var r = headerRow + 1;
            foreach (var row in t.Rows)
            {
                for (var c = 0; c < n && c < row.Length; c++) SetValue(ws.Cell(r, c + 1), row[c], t.Columns[c].Format);
                r++;
            }
            var lastData = r - 1;
            if (t.TotalRow && t.Rows.Count > 0)
            {
                ws.Cell(r, 1).Value = "Tổng cộng";
                for (var c = 0; c < n; c++)
                    if (t.Columns[c].Sum)
                    {
                        var cell = ws.Cell(r, c + 1);
                        cell.FormulaA1 = $"SUM({ws.Cell(headerRow + 1, c + 1).Address}:{ws.Cell(lastData, c + 1).Address})";
                        cell.Style.NumberFormat.Format = t.Columns[c].Format == ExportFormat.Quantity ? "#,##0.###" : "#,##0";
                    }
                ws.Row(r).Style.Font.Bold = true;
                lastData = r;
            }
            if (lastData > headerRow) ws.Range(headerRow, 1, lastData, n).Style.Border.SetInsideBorder(XLBorderStyleValues.Hair).Border.SetOutsideBorder(XLBorderStyleValues.Thin);

            for (var c = 0; c < n; c++)
            {
                if (t.Columns[c].Width > 0) ws.Column(c + 1).Width = t.Columns[c].Width;
                else ws.Column(c + 1).AdjustToContents(headerRow, Math.Max(headerRow, lastData), 8, 50);
            }
            ws.SheetView.FreezeRows(headerRow);
            ws.PageSetup.PageOrientation = n > 6 ? XLPageOrientation.Landscape : XLPageOrientation.Portrait;
            ws.PageSetup.FitToPages(1, 0);
            ws.PageSetup.SetRowsToRepeatAtTop(headerRow, headerRow);
        }
        return Save(wb);
    }

    private static void SetValue(IXLCell cell, object? value, ExportFormat format)
    {
        switch (value)
        {
            case null: return;
            case long l: cell.Value = l; break;
            case int i: cell.Value = i; break;
            case decimal d: cell.Value = d; break;
            case double db: cell.Value = db; break;
            case DateTime dt: cell.Value = dt; break;
            case DateOnly d0: cell.Value = d0.ToDateTime(TimeOnly.MinValue); break;
            case bool b: cell.Value = b ? "Có" : ""; break;
            default: cell.Value = value.ToString(); break;
        }
        cell.Style.NumberFormat.Format = format switch
        {
            ExportFormat.Money => "#,##0",
            ExportFormat.Quantity => "#,##0.###",
            ExportFormat.Date => "dd/mm/yyyy",
            ExportFormat.DateTime => "dd/mm/yyyy hh:mm",
            ExportFormat.Percent => "0.0%",
            _ => cell.Style.NumberFormat.Format,
        };
    }

    private static string SafeName(string name)
    {
        var invalid = new[] { ':', '\\', '/', '?', '*', '[', ']' };
        var clean = new string(name.Where(c => !invalid.Contains(c)).ToArray());
        return clean.Length > 31 ? clean[..31] : clean;
    }

    private static byte[] Save(XLWorkbook wb)
    {
        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }
}
