using System.Globalization;
using HardwareHub.Application.Abstractions.Messaging;
using HardwareHub.Application.Abstractions.Persistence;
using HardwareHub.Application.Abstractions.Services;
using HardwareHub.Application.Catalog;
using HardwareHub.Application.Behaviors;
using HardwareHub.Application.Settings;
using HardwareHub.Domain.Catalog;
using HardwareHub.Domain.Common;
using HardwareHub.Domain.Debts;
using HardwareHub.Domain.Identity;
using HardwareHub.Domain.Inventory;
using HardwareHub.Domain.Partners;
using HardwareHub.Domain.Pricing;

namespace HardwareHub.Application.DataExchange;

public enum ImportKind
{
    Products = 1,      // Danh mục hàng + bảng giá
    Customers = 2,     // Khách hàng + nợ đầu kỳ
    Suppliers = 3,     // Nhà cung cấp + nợ phải trả đầu kỳ
    OpeningStock = 4,  // Tồn kho đầu kỳ
}

public enum RowStatus { Ok, Error, Duplicate }

public sealed record ImportRowResult(int RowNumber, RowStatus Status, string Summary, string? Message);

public sealed record ImportPreview(ImportKind Kind, IReadOnlyList<ImportRowResult> Rows, IReadOnlyList<string> MissingColumns)
{
    public int Valid => Rows.Count(r => r.Status == RowStatus.Ok);
}

/// <summary>Định nghĩa cột của từng loại file mẫu. Aliases giúp đọc được file Excel cũ ("ĐVT", "Đơn vị tính").</summary>
public static class ImportTemplates
{
    public static readonly IReadOnlyList<SheetColumn> Products =
    [
        new("code", "Mã hàng", true, "Mỗi đơn vị một dòng, cùng mã = cùng mặt hàng", "ma", "ma hang", "ma sp"),
        new("name", "Tên hàng", true, null, "ten", "ten hang", "ten san pham", "hang hoa"),
        new("unit", "ĐVT", true, "Dòng đầu của mã là đơn vị gốc tính tồn", "dvt", "don vi", "don vi tinh"),
        new("factor", "Hệ số", false, "1 đơn vị này = ? đơn vị gốc (gốc = 1)", "he so", "quy doi"),
        new("retail", "Giá lẻ", false, null, "gia le", "gia ban", "gia ban le"),
        new("worker", "Giá thợ", false, null, "gia tho"),
        new("contractor", "Giá nhà thầu", false, null, "gia nha thau", "gia cong trinh"),
        new("dealer", "Giá đại lý", false, null, "gia dai ly", "gia si"),
        new("category", "Nhóm hàng", false, null, "nhom", "nhom hang", "loai"),
        new("brand", "Thương hiệu", false, null, "thuong hieu", "hang sx", "nha san xuat"),
        new("barcode", "Mã vạch", false, null, "ma vach", "barcode"),
        new("aliases", "Tên gọi tắt", false, null, "ten goi tat", "ten khac"),
        new("minstock", "Tồn tối thiểu", false, null, "ton toi thieu"),
    ];

    public static readonly IReadOnlyList<SheetColumn> Customers =
    [
        new("code", "Mã khách", false, "Bỏ trống để tự cấp KH0001", "ma", "ma khach", "ma kh"),
        new("name", "Tên khách", true, null, "ten", "ten khach", "ho ten", "khach hang"),
        new("phone", "Số điện thoại", false, null, "sdt", "dien thoai", "so dien thoai", "dt"),
        new("address", "Địa chỉ", false, null, "dia chi"),
        new("tier", "Nhóm khách", false, "Lẻ / Thợ / Nhà thầu / Đại lý", "nhom", "nhom khach", "loai khach"),
        new("limit", "Hạn mức nợ", false, null, "han muc", "han muc no"),
        new("days", "Số ngày nợ", false, null, "so ngay no", "han no"),
        new("debt", "Nợ đầu kỳ", false, "Số còn nợ tại ngày chuyển đổi", "no", "con no", "no dau ky", "du no"),
        new("note", "Ghi chú", false, null, "ghi chu"),
    ];

    public static readonly IReadOnlyList<SheetColumn> Suppliers =
    [
        new("code", "Mã NCC", false, "Bỏ trống để tự cấp NCC001", "ma", "ma ncc"),
        new("name", "Tên nhà cung cấp", true, null, "ten", "ten ncc", "nha cung cap"),
        new("phone", "Số điện thoại", false, null, "sdt", "dien thoai", "so dien thoai"),
        new("address", "Địa chỉ", false, null, "dia chi"),
        new("debt", "Còn nợ NCC", false, "Số cửa hàng còn phải trả", "no", "con no", "phai tra", "no dau ky"),
        new("note", "Ghi chú", false, null, "ghi chu"),
    ];

    public static readonly IReadOnlyList<SheetColumn> OpeningStock =
    [
        new("code", "Mã hàng", true, null, "ma", "ma hang"),
        new("name", "Tên hàng", false, "Chỉ để đối chiếu", "ten", "ten hang"),
        new("unit", "ĐVT", false, "Bỏ trống = đơn vị gốc", "dvt", "don vi"),
        new("qty", "Tồn cuối", true, null, "ton", "ton cuoi", "so luong", "sl", "ton kho"),
        new("cost", "Giá vốn", false, "Giá nhập trên 1 ĐVT của dòng", "gia von", "gia nhap"),
    ];

    public static IReadOnlyList<SheetColumn> For(ImportKind kind) => kind switch
    {
        ImportKind.Products => Products,
        ImportKind.Customers => Customers,
        ImportKind.Suppliers => Suppliers,
        _ => OpeningStock,
    };

    public static string Title(ImportKind kind) => kind switch
    {
        ImportKind.Products => "Danh mục hàng và bảng giá",
        ImportKind.Customers => "Khách hàng và nợ đầu kỳ",
        ImportKind.Suppliers => "Nhà cung cấp và nợ đầu kỳ",
        _ => "Tồn kho đầu kỳ",
    };
}

/// <summary>Tra cứu dữ liệu đang có để phát hiện trùng khi nhập.</summary>
public interface IImportLookup
{
    Task<HashSet<string>> ProductCodesAsync(CancellationToken ct);
    Task<Dictionary<string, (Guid Id, IReadOnlyDictionary<string, (Guid UnitId, decimal Factor)> Units)>> ProductsByCodeAsync(CancellationToken ct);
    Task<HashSet<Guid>> ProductsWithStockAsync(CancellationToken ct);
    Task<HashSet<string>> BarcodesAsync(CancellationToken ct);
    Task<(HashSet<string> Codes, HashSet<string> Phones, HashSet<string> Names)> CustomersAsync(CancellationToken ct);
    Task<(HashSet<string> Codes, HashSet<string> Names)> SuppliersAsync(CancellationToken ct);
    Task<Dictionary<string, Guid>> CategoriesAsync(CancellationToken ct);
    Task<Dictionary<string, Guid>> BrandsAsync(CancellationToken ct);
}

/// <summary>Chuẩn hóa dữ liệu gõ tay trong Excel cũ.</summary>
public static class ImportText
{
    private static readonly Dictionary<string, string> UnitAliases = new(StringComparer.OrdinalIgnoreCase)
    {
        ["c"] = "cái", ["cai"] = "cái", ["chiec"] = "cái",
        ["cay"] = "cây", ["kg"] = "kg", ["ky"] = "kg", ["ki"] = "kg", ["kilogam"] = "kg",
        ["m"] = "m", ["met"] = "m", ["mét"] = "m",
        ["cuon"] = "cuộn", ["thung"] = "thùng", ["hop"] = "hộp", ["bo"] = "bộ", ["bich"] = "bịch", ["goi"] = "gói",
        ["tam"] = "tấm", ["bao"] = "bao", ["cuộn"] = "cuộn", ["tan"] = "tấn", ["lit"] = "lít", ["chai"] = "chai", ["sợi"] = "sợi", ["soi"] = "sợi",
    };

    public static string Unit(string raw)
    {
        var t = raw.Trim().TrimEnd('.').ToLowerInvariant();
        return UnitAliases.TryGetValue(TextNormalizer.ToSearchKey(t), out var u) ? u : t;
    }

    public static string Key(string? s) => TextNormalizer.ToSearchKey(s ?? "");

    /// <summary>Chỉ giữ chữ số; nhiều số trong một ô thì lấy số đầu.</summary>
    public static string? Phone(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var first = raw.Split(['/', ',', ';', '-', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault() ?? raw;
        var digits = new string(first.Where(char.IsDigit).ToArray());
        if (digits.StartsWith("84") && digits.Length == 11) digits = "0" + digits[2..];
        return digits.Length >= 8 ? digits : null;
    }

    /// <summary>
    /// Đọc số gõ tay kiểu Việt Nam: "15.000", "15,000", "7,21", "1.5tr", "15k".
    /// Dấu ngăn cuối cùng có đúng 3 chữ số phía sau và chỉ một loại dấu → hiểu là ngăn nghìn.
    /// </summary>
    public static bool TryNumber(string? raw, out decimal value)
    {
        value = 0;
        if (string.IsNullOrWhiteSpace(raw)) return false;
        var s = raw.Trim().ToLowerInvariant().Replace("đ", "").Replace("vnd", "").Replace(" ", "");
        decimal multiplier = 1;
        if (s.EndsWith("tr")) { multiplier = 1_000_000; s = s[..^2]; }
        else if (s.EndsWith('k')) { multiplier = 1_000; s = s[..^1]; }
        if (s.Length == 0) return false;

        var hasDot = s.Contains('.');
        var hasComma = s.Contains(',');
        string normalized;
        if (hasDot && hasComma)
        {
            var decimalSep = s.LastIndexOf('.') > s.LastIndexOf(',') ? '.' : ',';
            var thousandSep = decimalSep == '.' ? ',' : '.';
            normalized = s.Replace(thousandSep.ToString(), "").Replace(decimalSep, '.');
        }
        else if (hasDot || hasComma)
        {
            var sep = hasDot ? '.' : ',';
            var parts = s.Split(sep);
            var thousands = parts.Length > 2 || (parts[^1].Length == 3 && multiplier == 1);
            normalized = thousands ? s.Replace(sep.ToString(), "") : s.Replace(sep, '.');
        }
        else normalized = s;

        if (!decimal.TryParse(normalized, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var v)) return false;
        value = v * multiplier;
        return true;
    }

    public static PriceTier? Tier(string? raw) => Key(raw) switch
    {
        "" or "le" or "khach le" => PriceTier.Retail,
        "tho" => PriceTier.Worker,
        "nha thau" or "thau" or "cong trinh" => PriceTier.Contractor,
        "dai ly" or "si" or "dl" => PriceTier.Dealer,
        _ => null,
    };
}

/// <summary>Xem trước khi nhập: dòng hợp lệ, dòng lỗi, dòng trùng. Không ghi gì vào CSDL.</summary>
public sealed record PreviewImportQuery(ImportKind Kind, IReadOnlyList<SheetRow> Rows) : IQuery<ImportPreview>;

internal sealed class PreviewImportHandler(ImportPlanner planner) : IQueryHandler<PreviewImportQuery, ImportPreview>
{
    public async Task<ImportPreview> HandleAsync(PreviewImportQuery q, CancellationToken ct) =>
        new(q.Kind, (await planner.PlanAsync(q.Kind, q.Rows, ct)).Results, []);
}

public sealed record ImportDataCommand(ImportKind Kind, IReadOnlyList<SheetRow> Rows) : ICommand<ImportPreview>, IRequirePermission
{
    public Permission RequiredPermission => Permission.ImportData;
}

internal sealed class ImportDataHandler(
    ImportPlanner planner,
    IProductRepository products,
    IRepository<PriceEntry> prices,
    IRepository<Category> categories,
    IRepository<Brand> brands,
    IProductAdminReadService catalog,
    ICustomerRepository customers,
    ISupplierRepository suppliers,
    IDebtRepository debts,
    IStockRepository stock,
    IDocumentNumberGenerator numbers,
    ICurrentUser user,
    IStoreSettings settings,
    IClock clock) : ICommandHandler<ImportDataCommand, ImportPreview>
{
    public async Task<ImportPreview> HandleAsync(ImportDataCommand cmd, CancellationToken ct)
    {
        var plan = await planner.PlanAsync(cmd.Kind, cmd.Rows, ct);
        var now = clock.Now;
        var note = $"Chuyển từ Excel {now:dd/MM/yyyy}";
        var defaultDebtDays = (await settings.GetStoreAsync(ct)).DefaultCustomerDebtDays;

        switch (cmd.Kind)
        {
            case ImportKind.Products:
                var categoryIds = await planner.Lookup.CategoriesAsync(ct);
                var brandIds = await planner.Lookup.BrandsAsync(ct);
                var usedPrefixes = (await catalog.GetCategoryPrefixesAsync(ct)).ToHashSet();
                Guid? Named(string? name, Dictionary<string, Guid> map, Func<string, AggregateRoot> create, Action<AggregateRoot> add)
                {
                    if (string.IsNullOrWhiteSpace(name)) return null;
                    var key = ImportText.Key(name);
                    if (map.TryGetValue(key, out var id)) return id;
                    var entity = create(name.Trim());
                    add(entity);
                    map[key] = entity.Id;
                    return entity.Id;
                }
                foreach (var p in plan.Products)
                {
                    // Mã hàng 6 số: nhóm mới nhận đầu mã theo 2 số đầu của mã hàng đầu tiên (nếu đầu mã còn trống).
                    var prefix = Category.PrefixOf(p.Code);
                    var categoryId = Named(p.Category, categoryIds,
                        n => Category.Create(n, codePrefix: prefix is not null && usedPrefixes.Add(prefix) ? prefix : null),
                        e => categories.Add((Category)e));
                    var brandId = Named(p.Brand, brandIds, n => Brand.Create(n), e => brands.Add((Brand)e));
                    var product = Product.Create(p.Code, p.Name, p.Units[0].Name, categoryId, brandId);
                    product.UpdateInfo(p.Name, p.Aliases, null, categoryId, brandId, null);
                    product.SetMinStock(p.MinStock);
                    foreach (var u in p.Units.Skip(1)) product.AddUnit(u.Name, u.Factor);
                    foreach (var b in p.Barcodes) product.AddBarcode(b);
                    products.Add(product);
                    foreach (var u in p.Units)
                    {
                        var unitId = product.Units.Single(x => string.Equals(x.Name, u.Name, StringComparison.OrdinalIgnoreCase)).Id;
                        foreach (var (tier, price) in u.Prices)
                            prices.Add(PriceEntry.ForTier(product.Id, unitId, tier, new Money(price), now, user.UserId, note));
                    }
                }
                break;

            case ImportKind.Customers:
                foreach (var c in plan.Customers)
                {
                    var code = c.Code ?? await numbers.NextCodeAsync("KH", 4, ct);
                    var customer = Customer.Create(code, c.Name, c.Tier, c.Phone, c.Address);
                    customer.SetCreditTerms(new Money(c.Limit), c.Days ?? defaultDebtDays);
                    if (c.Note is { } n) customer.UpdateContact(c.Name, c.Phone, c.Address, n);
                    customers.Add(customer);
                    if (c.Debt > 0)
                        debts.Add(DebtItem.Open(PartyType.Customer, customer.Id, DebtSource.OpeningBalance, new DocumentInfo(null, "NỢ ĐẦU KỲ"),
                            now, new Money(c.Debt), c.Days ?? defaultDebtDays, null, note));
                }
                break;

            case ImportKind.Suppliers:
                foreach (var s in plan.Suppliers)
                {
                    var code = s.Code ?? await numbers.NextCodeAsync("NCC", 3, ct);
                    var supplier = Supplier.Create(code, s.Name, s.Phone, s.Address);
                    if (s.Note is { } n) supplier.UpdateContact(s.Name, s.Phone, s.Address, n);
                    suppliers.Add(supplier);
                    if (s.Debt > 0)
                        debts.Add(DebtItem.Open(PartyType.Supplier, supplier.Id, DebtSource.OpeningBalance, new DocumentInfo(null, "NỢ ĐẦU KỲ"),
                            now, new Money(s.Debt), null, null, note));
                }
                break;

            case ImportKind.OpeningStock:
                var items = await stock.GetOrCreateAsync(plan.Stock.Select(s => s.ProductId).Distinct(), ct);
                foreach (var s in plan.Stock)
                    stock.AddMovement(items[s.ProductId].Receive(new Quantity(s.BaseQuantity), s.CostPerBase, StockMovementType.OpeningBalance, now, null, note));
                break;
        }
        return new ImportPreview(cmd.Kind, plan.Results, []);
    }
}

internal sealed record PlannedUnit(string Name, decimal Factor, List<(PriceTier Tier, long Price)> Prices);
internal sealed record PlannedProduct(string Code, string Name, string? Category, string? Brand, string? Aliases, decimal MinStock, List<PlannedUnit> Units, List<string> Barcodes);
internal sealed record PlannedCustomer(string? Code, string Name, string? Phone, string? Address, PriceTier Tier, long Limit, int? Days, long Debt, string? Note);
internal sealed record PlannedSupplier(string? Code, string Name, string? Phone, string? Address, long Debt, string? Note);
internal sealed record PlannedStock(Guid ProductId, decimal BaseQuantity, decimal CostPerBase);

internal sealed class ImportPlan
{
    public List<ImportRowResult> Results { get; } = [];
    public List<PlannedProduct> Products { get; } = [];
    public List<PlannedCustomer> Customers { get; } = [];
    public List<PlannedSupplier> Suppliers { get; } = [];
    public List<PlannedStock> Stock { get; } = [];
}

/// <summary>Kiểm tra từng dòng và dựng kế hoạch nhập; dùng chung cho xem trước và nhập thật để kết quả khớp nhau.</summary>
internal sealed class ImportPlanner(IImportLookup lookup)
{
    public IImportLookup Lookup => lookup;

    public async Task<ImportPlan> PlanAsync(ImportKind kind, IReadOnlyList<SheetRow> rows, CancellationToken ct)
    {
        var plan = new ImportPlan();
        switch (kind)
        {
            case ImportKind.Products: await PlanProductsAsync(rows, plan, ct); break;
            case ImportKind.Customers: await PlanCustomersAsync(rows, plan, ct); break;
            case ImportKind.Suppliers: await PlanSuppliersAsync(rows, plan, ct); break;
            default: await PlanStockAsync(rows, plan, ct); break;
        }
        return plan;
    }

    private static long? Money(SheetRow row, string key, List<string> errors, string label)
    {
        var raw = row[key];
        if (raw is null) return null;
        if (!row.TryNumber(key, out var v) || v < 0) { errors.Add($"{label} \"{raw}\" không phải số hợp lệ"); return null; }
        return (long)Math.Round(v, MidpointRounding.AwayFromZero);
    }

    private async Task PlanProductsAsync(IReadOnlyList<SheetRow> rows, ImportPlan plan, CancellationToken ct)
    {
        var existing = await lookup.ProductCodesAsync(ct);
        var barcodes = await lookup.BarcodesAsync(ct);
        var byCode = new Dictionary<string, PlannedProduct>(StringComparer.OrdinalIgnoreCase);

        foreach (var row in rows)
        {
            var errors = new List<string>();
            var code = row["code"]?.ToUpperInvariant();
            var name = row["name"];
            var unitRaw = row["unit"];
            if (code is null) errors.Add("thiếu mã hàng");
            if (unitRaw is null) errors.Add("thiếu ĐVT");
            var unit = unitRaw is null ? "" : ImportText.Unit(unitRaw);
            decimal factor = 1;
            if (row["factor"] is { } f && (!row.TryNumber("factor", out factor) || factor <= 0)) errors.Add($"hệ số \"{f}\" không hợp lệ");

            var priceList = new List<(PriceTier, long)>();
            foreach (var (key, tier, label) in new[] { ("retail", PriceTier.Retail, "Giá lẻ"), ("worker", PriceTier.Worker, "Giá thợ"),
                         ("contractor", PriceTier.Contractor, "Giá nhà thầu"), ("dealer", PriceTier.Dealer, "Giá đại lý") })
                if (Money(row, key, errors, label) is { } price) priceList.Add((tier, price));

            if (code is not null && existing.Contains(code))
            {
                plan.Results.Add(new(row.RowNumber, RowStatus.Duplicate, $"{code} {name}", "mã hàng đã có trong phần mềm, bỏ qua"));
                continue;
            }

            var summary = $"{code} {name} · {unit}" + (factor != 1 ? $" = {factor:0.###}" : "") + (priceList.Count > 0 ? " · " + string.Join(", ", priceList.Select(p => $"{p.Item2:N0}")) : "");
            if (errors.Count > 0) { plan.Results.Add(new(row.RowNumber, RowStatus.Error, summary, string.Join("; ", errors))); continue; }

            if (!byCode.TryGetValue(code!, out var product))
            {
                if (name is null) { plan.Results.Add(new(row.RowNumber, RowStatus.Error, summary, "thiếu tên hàng")); continue; }
                if (factor != 1) { plan.Results.Add(new(row.RowNumber, RowStatus.Error, summary, "dòng đầu của mã hàng phải là đơn vị gốc (hệ số 1)")); continue; }
                decimal min = 0;
                if (row["minstock"] is not null) row.TryNumber("minstock", out min);
                product = new PlannedProduct(code!, name, row["category"], row["brand"], row["aliases"], min, [], []);
                byCode[code!] = product;
                plan.Products.Add(product);
            }
            else if (product.Units.Any(u => string.Equals(u.Name, unit, StringComparison.OrdinalIgnoreCase)))
            {
                plan.Results.Add(new(row.RowNumber, RowStatus.Duplicate, summary, $"đơn vị {unit} của {code} bị lặp")); continue;
            }
            else if (factor == 1)
            {
                plan.Results.Add(new(row.RowNumber, RowStatus.Error, summary, "đơn vị quy đổi cần hệ số khác 1")); continue;
            }

            product.Units.Add(new PlannedUnit(unit, factor, priceList));
            if (row["barcode"] is { } bc)
            {
                if (barcodes.Add(bc)) product.Barcodes.Add(bc);
                else { plan.Results.Add(new(row.RowNumber, RowStatus.Ok, summary, $"mã vạch {bc} đã dùng cho hàng khác, bỏ mã vạch")); continue; }
            }
            plan.Results.Add(new(row.RowNumber, RowStatus.Ok, summary, null));
        }
    }

    private async Task PlanCustomersAsync(IReadOnlyList<SheetRow> rows, ImportPlan plan, CancellationToken ct)
    {
        var (codes, phones, names) = await lookup.CustomersAsync(ct);
        foreach (var row in rows)
        {
            var errors = new List<string>();
            var name = row["name"];
            var code = row["code"]?.ToUpperInvariant();
            var phone = ImportText.Phone(row["phone"]);
            var tier = ImportText.Tier(row["tier"]);
            if (name is null) errors.Add("thiếu tên khách");
            if (tier is null) errors.Add($"nhóm khách \"{row["tier"]}\" không rõ (Lẻ/Thợ/Nhà thầu/Đại lý)");
            var limit = Money(row, "limit", errors, "Hạn mức") ?? 0;
            var debt = Money(row, "debt", errors, "Nợ đầu kỳ") ?? 0;
            int? days = null;
            if (row["days"] is { } d) { if (row.TryNumber("days", out var dd) && dd >= 0) days = (int)dd; else errors.Add($"số ngày nợ \"{d}\" không hợp lệ"); }

            var summary = $"{name} {phone}" + (debt > 0 ? $" · nợ {debt:N0}" : "");
            if (errors.Count > 0) { plan.Results.Add(new(row.RowNumber, RowStatus.Error, summary, string.Join("; ", errors))); continue; }
            if (code is not null && !codes.Add(code)) { plan.Results.Add(new(row.RowNumber, RowStatus.Duplicate, summary, $"mã {code} đã có")); continue; }
            if (phone is not null && !phones.Add(phone)) { plan.Results.Add(new(row.RowNumber, RowStatus.Duplicate, summary, $"số điện thoại {phone} đã có khách khác")); continue; }
            if (phone is null && !names.Add(ImportText.Key(name))) { plan.Results.Add(new(row.RowNumber, RowStatus.Duplicate, summary, "trùng tên với khách đã có (không có SĐT để phân biệt)")); continue; }

            // Khách nợ thì cần hạn mức ít nhất bằng số nợ để còn bán tiếp được
            var effectiveLimit = Math.Max(limit, debt);
            plan.Customers.Add(new PlannedCustomer(code, name!, phone, row["address"], tier!.Value, effectiveLimit, days, debt, row["note"]));
            plan.Results.Add(new(row.RowNumber, RowStatus.Ok, summary, limit < debt ? $"hạn mức nâng lên bằng số nợ {debt:N0}" : null));
        }
    }

    private async Task PlanSuppliersAsync(IReadOnlyList<SheetRow> rows, ImportPlan plan, CancellationToken ct)
    {
        var (codes, names) = await lookup.SuppliersAsync(ct);
        foreach (var row in rows)
        {
            var errors = new List<string>();
            var name = row["name"];
            var code = row["code"]?.ToUpperInvariant();
            if (name is null) errors.Add("thiếu tên nhà cung cấp");
            var debt = Money(row, "debt", errors, "Còn nợ") ?? 0;
            var summary = $"{name}" + (debt > 0 ? $" · phải trả {debt:N0}" : "");
            if (errors.Count > 0) { plan.Results.Add(new(row.RowNumber, RowStatus.Error, summary, string.Join("; ", errors))); continue; }
            if (code is not null && !codes.Add(code)) { plan.Results.Add(new(row.RowNumber, RowStatus.Duplicate, summary, $"mã {code} đã có")); continue; }
            if (!names.Add(ImportText.Key(name))) { plan.Results.Add(new(row.RowNumber, RowStatus.Duplicate, summary, "trùng tên nhà cung cấp đã có")); continue; }
            plan.Suppliers.Add(new PlannedSupplier(code, name!, ImportText.Phone(row["phone"]), row["address"], debt, row["note"]));
            plan.Results.Add(new(row.RowNumber, RowStatus.Ok, summary, null));
        }
    }

    private async Task PlanStockAsync(IReadOnlyList<SheetRow> rows, ImportPlan plan, CancellationToken ct)
    {
        var products = await lookup.ProductsByCodeAsync(ct);
        var withStock = await lookup.ProductsWithStockAsync(ct);
        var seen = new HashSet<Guid>();
        foreach (var row in rows)
        {
            var errors = new List<string>();
            var code = row["code"]?.ToUpperInvariant();
            var summary = $"{code} {row["name"]} · {row["qty"]} {row["unit"]}";
            if (code is null || !products.TryGetValue(code, out var product))
            { plan.Results.Add(new(row.RowNumber, RowStatus.Error, summary, $"không có mã hàng \"{code}\" (nhập danh mục hàng trước)")); continue; }

            var unitName = row["unit"] is { } u ? ImportText.Unit(u) : null;
            var unit = unitName is null ? product.Units.Values.First(x => x.Factor == 1) : product.Units.GetValueOrDefault(unitName);
            if (unitName is not null && unit == default) errors.Add($"mặt hàng không có đơn vị \"{unitName}\"");
            if (!row.TryNumber("qty", out var qty) || qty < 0) errors.Add($"tồn \"{row["qty"]}\" không hợp lệ");
            var cost = Money(row, "cost", errors, "Giá vốn") ?? 0;
            if (errors.Count > 0) { plan.Results.Add(new(row.RowNumber, RowStatus.Error, summary, string.Join("; ", errors))); continue; }
            if (withStock.Contains(product.Id) || !seen.Add(product.Id))
            { plan.Results.Add(new(row.RowNumber, RowStatus.Duplicate, summary, "mặt hàng đã có tồn kho, điều chỉnh bằng kiểm kho")); continue; }
            if (qty == 0) { plan.Results.Add(new(row.RowNumber, RowStatus.Ok, summary, "tồn 0, bỏ qua")); continue; }

            plan.Stock.Add(new PlannedStock(product.Id, qty * unit.Factor, cost / unit.Factor));
            plan.Results.Add(new(row.RowNumber, RowStatus.Ok, summary, cost == 0 ? "chưa có giá vốn, lãi gộp sẽ chưa đúng" : null));
        }
    }
}
