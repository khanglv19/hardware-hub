using HardwareHub.Application.Abstractions.Messaging;
using HardwareHub.Application.Abstractions.Services;
using HardwareHub.Application.Catalog;
using HardwareHub.Application.Debts;
using HardwareHub.Application.Reports;
using HardwareHub.Application.Sales;
using HardwareHub.Domain.Debts;
using HardwareHub.Domain.Identity;
using HardwareHub.Domain.Pricing;
using static HardwareHub.Application.DataExchange.ExportFormat;

namespace HardwareHub.Application.DataExchange;

public sealed record ExportFile(string FileName, byte[] Content);

public enum ExportKind
{
    PriceList = 1,
    Stock = 2,
    Receivables = 3,
    Payables = 4,
    Invoices = 5,
    SalesReport = 6,
}

/// <summary>File mẫu .xlsx để chép dữ liệu cũ vào rồi nhập.</summary>
public sealed record GetImportTemplateQuery(ImportKind Kind) : IQuery<ExportFile>;

internal sealed class GetImportTemplateHandler(ISpreadsheetService excel) : IQueryHandler<GetImportTemplateQuery, ExportFile>
{
    private static readonly string[] Units = ["cái", "cây", "kg", "m", "cuộn", "bộ", "hộp", "thùng", "tấm", "bao", "tấn", "lít"];
    private static readonly string[] Tiers = ["Lẻ", "Thợ", "Nhà thầu", "Đại lý"];

    public Task<ExportFile> HandleAsync(GetImportTemplateQuery q, CancellationToken ct)
    {
        var columns = ImportTemplates.For(q.Kind);
        string?[][] examples = q.Kind switch
        {
            ImportKind.Products =>
            [
                ["TC10-HP", "Thép cây phi 10 Hòa Phát", "kg", "1", "16000", "15500", "15200", "15000", "Thép xây dựng", "Hòa Phát", null, "sat 10", "500"],
                ["TC10-HP", "Thép cây phi 10 Hòa Phát", "cây", "7.21", "115000", "110000", "108000", "106000", null, null, null, null, null],
                ["ONG21-BM", "Ống nhựa PVC Bình Minh phi 21", "cây", "1", "32000", "30000", null, null, "Ống nước", "Bình Minh", "8934567000011", "ong 21", "20"],
            ],
            ImportKind.Customers =>
            [
                [null, "Anh Tư hồ", "0909111222", "Ấp 3, xã Tân Thạnh", "Thợ", "5000000", "30", "1250000", "Nợ chuyển từ sổ"],
                [null, "Cty XD An Phú", "02833334444", "12 Lê Lợi", "Nhà thầu", "50000000", "45", "0", null],
            ],
            ImportKind.Suppliers => [[null, "Đại lý thép Minh Phát", "0908123456", "QL1A", "45000000", null]],
            _ => [["TC10-HP", "Thép cây phi 10 Hòa Phát", "cây", "100", "101000"], ["ONG21-BM", "Ống nhựa PVC Bình Minh phi 21", null, "40", "25000"]],
        };
        var choices = q.Kind switch
        {
            ImportKind.Products => new Dictionary<string, IReadOnlyList<string>> { ["unit"] = Units },
            ImportKind.Customers => new Dictionary<string, IReadOnlyList<string>> { ["tier"] = Tiers },
            ImportKind.OpeningStock => new Dictionary<string, IReadOnlyList<string>> { ["unit"] = Units },
            _ => null,
        };
        var name = q.Kind switch
        {
            ImportKind.Products => "mau-hang-hoa",
            ImportKind.Customers => "mau-khach-hang",
            ImportKind.Suppliers => "mau-nha-cung-cap",
            _ => "mau-ton-dau-ky",
        };
        return Task.FromResult(new ExportFile($"{name}.xlsx", excel.WriteTemplate(ImportTemplates.Title(q.Kind), columns, examples, choices)));
    }
}

public sealed record ExportQuery(ExportKind Kind, DateOnly? From = null, DateOnly? To = null) : IQuery<ExportFile>;

internal sealed class ExportHandler(
    ISpreadsheetService excel,
    IReportReadService reports,
    IProductAdminReadService productReader,
    ISalesReadService salesReader,
    ICurrentUser user,
    Domain.Common.IClock clock,
    IDispatcher dispatcher) : IQueryHandler<ExportQuery, ExportFile>
{
    public async Task<ExportFile> HandleAsync(ExportQuery q, CancellationToken ct)
    {
        var today = clock.Today;
        var stamp = $"{today:yyyyMMdd}";
        var cost = user.Can(Permission.ViewCostAndProfit);
        switch (q.Kind)
        {
            case ExportKind.PriceList:
            {
                var stock = await reports.GetStockAsync([], null, false, ct);
                var ids = stock.Select(s => s.ProductId).ToList();
                var prices = (await productReader.GetCurrentTierPricesAsync(ids, clock.Now, ct)).ToLookup(p => p.ProductUnitId);
                var rows = new List<object?[]>();
                foreach (var s in stock)
                {
                    var detail = await productReader.GetAsync(s.ProductId, ct);
                    foreach (var u in detail!.Units)
                    {
                        long? P(PriceTier t) => prices[u.Id].FirstOrDefault(p => p.Tier == t)?.Price;
                        if (prices[u.Id].Any())
                            rows.Add([s.Code, s.Name, s.Category, u.Name, u.IsBase ? null : u.Factor, P(PriceTier.Retail), P(PriceTier.Worker), P(PriceTier.Contractor), P(PriceTier.Dealer)]);
                    }
                }
                return new($"bang-gia-{stamp}.xlsx", excel.Write(new ExportTable("Bảng giá", "BẢNG GIÁ BÁN", $"Áp dụng từ {today:dd/MM/yyyy}",
                    [new("Mã hàng"), new("Tên hàng", Width: 40), new("Nhóm"), new("ĐVT"), new("Quy đổi", Quantity), new("Giá lẻ", Money), new("Giá thợ", Money),
                     new("Giá nhà thầu", Money), new("Giá đại lý", Money)], rows)));
            }
            case ExportKind.Stock:
            {
                var stock = await reports.GetStockAsync([], null, false, ct);
                List<ExportColumn> cols = [new("Mã hàng"), new("Tên hàng", Width: 40), new("Nhóm"), new("ĐVT gốc"), new("Tồn", Quantity), new("Tồn tối thiểu", Quantity), new("Sắp hết")];
                if (cost) cols.AddRange([new("Giá vốn BQ", Money), new("Giá trị tồn", Money, Sum: true)]);
                var rows = stock.Select(s => cost
                    ? new object?[] { s.Code, s.Name, s.Category, s.BaseUnit, s.OnHand, s.MinStock, s.IsLow || s.IsNegative, (long)s.AverageCost, s.Value }
                    : new object?[] { s.Code, s.Name, s.Category, s.BaseUnit, s.OnHand, s.MinStock, s.IsLow || s.IsNegative }).ToList();
                return new($"ton-kho-{stamp}.xlsx", excel.Write(new ExportTable("Tồn kho", "BÁO CÁO TỒN KHO", $"Tại ngày {today:dd/MM/yyyy}", cols, rows, TotalRow: cost)));
            }
            case ExportKind.Receivables:
            case ExportKind.Payables:
            {
                var type = q.Kind == ExportKind.Receivables ? PartyType.Customer : PartyType.Supplier;
                var rows = await dispatcher.QueryAsync(new DebtAgingQuery(type), ct);
                var title = type == PartyType.Customer ? "CÔNG NỢ PHẢI THU KHÁCH HÀNG" : "CÔNG NỢ PHẢI TRẢ NHÀ CUNG CẤP";
                return new($"{(type == PartyType.Customer ? "phai-thu" : "phai-tra")}-{stamp}.xlsx", excel.Write(new ExportTable("Công nợ", title, $"Tại ngày {today:dd/MM/yyyy}",
                    [new("Mã"), new("Tên", Width: 32), new("Điện thoại"), new("Tổng nợ", Money, Sum: true), new("≤ 30 ngày", Money, Sum: true), new("31-60 ngày", Money, Sum: true),
                     new("61-90 ngày", Money, Sum: true), new("> 90 ngày", Money, Sum: true), new("Quá hạn", Money, Sum: true)],
                    rows.Select(r => new object?[] { r.Code, r.Name, r.Phone, r.Total, r.Current, r.Days31To60, r.Days61To90, r.Over90, r.Overdue }).ToList(), TotalRow: true)));
            }
            case ExportKind.Invoices:
            {
                var from = q.From ?? today;
                var to = q.To ?? today;
                var list = await salesReader.SearchInvoicesAsync(from, to, null, null, 100_000, ct);
                return new($"hoa-don-{from:yyyyMMdd}-{to:yyyyMMdd}.xlsx", excel.Write(new ExportTable("Hóa đơn", "DANH SÁCH HÓA ĐƠN BÁN HÀNG", $"Từ {from:dd/MM/yyyy} đến {to:dd/MM/yyyy}",
                    [new("Số HĐ"), new("Ngày", ExportFormat.DateTime), new("Khách hàng", Width: 30), new("Tổng tiền", Money, Sum: true), new("Đã trả", Money, Sum: true),
                     new("Ghi nợ", Money, Sum: true), new("Trạng thái"), new("Thu ngân")],
                    list.Select(i => new object?[] { i.Number, i.CompletedAt, i.CustomerName, i.Status == Domain.Sales.SalesInvoiceStatus.Cancelled ? 0L : i.Total,
                        i.Status == Domain.Sales.SalesInvoiceStatus.Cancelled ? 0L : i.Paid, i.Status == Domain.Sales.SalesInvoiceStatus.Cancelled ? 0L : i.Debt,
                        i.Status == Domain.Sales.SalesInvoiceStatus.Cancelled ? "Đã hủy" : "", i.CashierName }).ToList(), TotalRow: true)));
            }
            default:
            {
                var from = q.From ?? new DateOnly(today.Year, today.Month, 1);
                var to = q.To ?? today;
                var r = await dispatcher.QueryAsync(new SalesReportQuery(from, to), ct);
                var sub = $"Từ {from:dd/MM/yyyy} đến {to:dd/MM/yyyy}";
                List<ExportColumn> dayCols = [new("Ngày", Date), new("Số HĐ"), new("Doanh thu (đã trừ trả hàng)", Money, Width: 18, Sum: true), new("Hàng trả", Money, Sum: true), new("Giảm giá", Money, Sum: true)];
                if (r.IncludesCost) dayCols.AddRange([new("Giá vốn", Money, Sum: true), new("Lãi gộp", Money, Sum: true)]);
                dayCols.AddRange([new("Tiền mặt", Money, Sum: true), new("Chuyển khoản", Money, Sum: true), new("Ghi nợ", Money, Sum: true)]);
                var dayRows = r.Days.Select(d => r.IncludesCost
                    ? new object?[] { d.Date, d.Invoices, d.Revenue, d.Returns, d.Discounts, d.Cost, d.GrossProfit, d.Cash, d.Transfer, d.Debt }
                    : new object?[] { d.Date, d.Invoices, d.Revenue, d.Returns, d.Discounts, d.Cash, d.Transfer, d.Debt }).ToList();
                List<ExportColumn> pCols = [new("Mã hàng"), new("Tên hàng", Width: 40), new("ĐVT gốc"), new("Số lượng", Quantity, Sum: true), new("Doanh thu", Money, Sum: true)];
                if (r.IncludesCost) pCols.AddRange([new("Giá vốn", Money, Sum: true), new("Lãi gộp", Money, Sum: true)]);
                var pRows = r.Products.Select(p => r.IncludesCost
                    ? new object?[] { p.Code, p.Name, p.BaseUnit, p.BaseQuantity, p.Revenue, p.Cost, p.GrossProfit }
                    : new object?[] { p.Code, p.Name, p.BaseUnit, p.BaseQuantity, p.Revenue }).ToList();
                return new($"doanh-thu-{from:yyyyMMdd}-{to:yyyyMMdd}.xlsx", excel.Write(
                    new ExportTable("Theo ngày", "DOANH THU THEO NGÀY", sub, dayCols, dayRows, TotalRow: true),
                    new ExportTable("Theo mặt hàng", "DOANH THU THEO MẶT HÀNG", sub, pCols, pRows, TotalRow: true)));
            }
        }
    }
}

/// <summary>Sao kê công nợ một khách/NCC ra Excel.</summary>
public sealed record ExportStatementQuery(PartyType PartyType, Guid PartyId, DateOnly From, DateOnly To) : IQuery<ExportFile>;

internal sealed class ExportStatementHandler(ISpreadsheetService excel, IDebtReadService debts) : IQueryHandler<ExportStatementQuery, ExportFile>
{
    public async Task<ExportFile> HandleAsync(ExportStatementQuery q, CancellationToken ct)
    {
        var s = await debts.GetStatementAsync(q.PartyType, q.PartyId, q.From, q.To, ct);
        var rows = new List<object?[]> { new object?[] { null, null, "Nợ đầu kỳ", null, null, s.OpeningBalance } };
        rows.AddRange(s.Lines.Select(l => new object?[] { l.At, l.DocumentNumber, l.Description, l.Increase == 0 ? null : l.Increase, l.Decrease == 0 ? null : l.Decrease, l.Balance }));
        rows.Add([null, null, "Nợ cuối kỳ", s.Lines.Sum(l => l.Increase), s.Lines.Sum(l => l.Decrease), s.ClosingBalance]);
        return new($"doi-chieu-{s.PartyCode}-{q.To:yyyyMMdd}.xlsx", excel.Write(new ExportTable("Đối chiếu", $"ĐỐI CHIẾU CÔNG NỢ: {s.PartyName}",
            $"Từ {q.From:dd/MM/yyyy} đến {q.To:dd/MM/yyyy}",
            [new("Ngày", ExportFormat.Date), new("Chứng từ"), new("Diễn giải", Width: 36), new("Phát sinh", Money), new("Đã trả", Money), new("Còn nợ", Money)], rows)));
    }
}
