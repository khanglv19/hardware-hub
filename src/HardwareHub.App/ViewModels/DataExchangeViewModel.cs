using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HardwareHub.App.Services;
using HardwareHub.Application.DataExchange;

namespace HardwareHub.App.ViewModels;

public sealed record ImportKindOption(ImportKind Kind, string Name, string Hint);

public sealed record ExportOption(ExportKind Kind, string Name);

public sealed partial class DataExchangeViewModel(IUseCases useCases, ISpreadsheetService excel, FileService files) : ViewModelBase
{
    private IReadOnlyList<SheetRow> _rows = [];

    public ImportKindOption[] Kinds { get; } =
    [
        new(ImportKind.Products, "Danh mục hàng và bảng giá", "Mỗi đơn vị tính một dòng; dòng đầu của mỗi mã là đơn vị gốc (hệ số 1). Nhập danh mục trước rồi mới nhập tồn đầu."),
        new(ImportKind.Customers, "Khách hàng và nợ đầu kỳ", "Chỉ cần số còn nợ cuối cùng. Khách có nợ được đặt hạn mức tối thiểu bằng số nợ."),
        new(ImportKind.Suppliers, "Nhà cung cấp và nợ phải trả", "Số tiền cửa hàng còn nợ từng nhà cung cấp tại ngày chuyển đổi."),
        new(ImportKind.OpeningStock, "Tồn kho đầu kỳ", "Lấy cột tồn cuối sau khi kiểm kho thực tế. Mỗi mặt hàng chỉ nhập tồn đầu một lần."),
    ];

    public ExportOption[] Exports { get; } =
    [
        new(ExportKind.PriceList, "Bảng giá hiện hành (gửi thợ)"),
        new(ExportKind.Stock, "Tồn kho hôm nay"),
        new(ExportKind.Receivables, "Công nợ phải thu khách"),
        new(ExportKind.Payables, "Công nợ phải trả NCC"),
        new(ExportKind.Invoices, "Danh sách hóa đơn (theo kỳ)"),
        new(ExportKind.SalesReport, "Doanh thu theo ngày và mặt hàng (theo kỳ)"),
    ];

    public ObservableCollection<ImportRowResult> Results { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Hint))]
    public partial ImportKindOption Kind { get; set; } = null!;

    [ObservableProperty] public partial string FileName { get; set; } = "";
    [ObservableProperty] public partial string Summary { get; set; } = "";
    [ObservableProperty] public partial bool CanImport { get; set; }
    [ObservableProperty] public partial bool ShowOnlyProblems { get; set; }
    [ObservableProperty] public partial DateTimeOffset From { get; set; } = new(new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1));
    [ObservableProperty] public partial DateTimeOffset To { get; set; } = new(DateTime.Today);

    public string Hint => Kind?.Hint ?? "";

    public void Init() => Kind ??= Kinds[0];

    partial void OnKindChanged(ImportKindOption value) => Reset();
    partial void OnShowOnlyProblemsChanged(bool value) => _ = PreviewAsync();

    public override string? UnfinishedWork =>
        _rows.Count > 0 ? "Nhập/xuất Excel: đã chọn file nhưng chưa nhập" : base.UnfinishedWork;

    private void Reset()
    {
        _rows = [];
        Results.Clear();
        FileName = Summary = "";
        CanImport = false;
    }

    [RelayCommand]
    private Task TemplateAsync() => RunAsync(async () => files.SaveAndOpen(await useCases.QueryAsync(new GetImportTemplateQuery(Kind.Kind))));

    [RelayCommand]
    private Task PickAsync() => RunAsync(async () =>
    {
        var path = await files.PickExcelAsync();
        if (path is null) return;
        Reset();
        SheetData data;
        try
        {
            await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            data = excel.Read(stream, ImportTemplates.For(Kind.Kind));
        }
        catch (IOException ex) { ErrorMessage = "Không mở được file (đóng Excel rồi thử lại): " + ex.Message; return; }

        FileName = Path.GetFileName(path);
        if (data.MissingColumns.Count > 0)
        {
            ErrorMessage = $"File thiếu cột bắt buộc: {string.Join(", ", data.MissingColumns)}. Đổi tên tiêu đề cột cho khớp file mẫu."
                         + (data.UnknownHeaders.Count > 0 ? $" Các cột đang có: {string.Join(", ", data.UnknownHeaders)}." : "");
            return;
        }
        _rows = data.Rows;
        await PreviewAsync();
        if (data.UnknownHeaders.Count > 0) InfoMessage = $"Bỏ qua các cột không dùng: {string.Join(", ", data.UnknownHeaders)}.";
    });

    private async Task PreviewAsync()
    {
        if (_rows.Count == 0) return;
        var preview = await useCases.QueryAsync(new PreviewImportQuery(Kind.Kind, _rows));
        Show(preview);
        CanImport = preview.Valid > 0;
    }

    private void Show(ImportPreview preview)
    {
        Results.Clear();
        foreach (var r in preview.Rows.Where(r => !ShowOnlyProblems || r.Status != RowStatus.Ok || r.Message is not null)) Results.Add(r);
        Summary = $"{preview.Rows.Count} dòng: {preview.Valid} hợp lệ, {preview.Rows.Count(r => r.Status == RowStatus.Error)} lỗi, {preview.Rows.Count(r => r.Status == RowStatus.Duplicate)} trùng (bỏ qua).";
    }

    [RelayCommand]
    private Task ImportAsync() => RunAsync(async () =>
    {
        if (!await Dialogs.ConfirmAsync("Nhập dữ liệu", $"{Summary}\nChỉ nhập các dòng hợp lệ. Tiếp tục?", "Nhập")) return;
        var result = await useCases.SendAsync(new ImportDataCommand(Kind.Kind, _rows));
        _rows = [];
        CanImport = false;
        Results.Clear();
        InfoMessage = $"Đã nhập {result.Valid} dòng {Kind.Name.ToLowerInvariant()}.";
        Summary = "";
    });

    /// <summary>Nạp bộ dữ liệu mẫu (hàng hóa, bảng giá, nhà cung cấp, tồn đầu kỳ) qua đúng luồng nhập Excel. Mã đã có thì bỏ qua.</summary>
    [RelayCommand]
    private Task LoadSampleDataAsync() => RunAsync(async () =>
    {
        if (!await Dialogs.ConfirmAsync("Nạp dữ liệu mẫu",
                $"Thêm {SampleData.ProductCount} mặt hàng mẫu (11 nhóm, mã 6 số theo nhóm) kèm bảng giá 4 nhóm khách và tồn đầu kỳ, "
                + $"cùng {SampleData.Suppliers.Count} nhà cung cấp mẫu và số còn nợ. Hàng hoặc nhà cung cấp đã có thì bỏ qua. Tiếp tục?", "Nạp")) return;
        var products = await useCases.SendAsync(new ImportDataCommand(ImportKind.Products, SampleData.ProductRows()));
        var suppliers = await useCases.SendAsync(new ImportDataCommand(ImportKind.Suppliers, SampleData.SupplierRows()));
        var stock = await useCases.SendAsync(new ImportDataCommand(ImportKind.OpeningStock, SampleData.OpeningStockRows()));
        InfoMessage = $"Đã nạp dữ liệu mẫu: {products.Rows.Count(r => r.Status == RowStatus.Ok)} dòng hàng và đơn vị, "
                    + $"{suppliers.Valid} nhà cung cấp, {stock.Rows.Count(r => r.Status == RowStatus.Ok && r.Message is null)} mặt hàng có tồn đầu kỳ.";
    });

    [RelayCommand]
    private Task ExportAsync(ExportOption option) => RunAsync(async () =>
    {
        var file = await useCases.QueryAsync(new ExportQuery(option.Kind, DateOnly.FromDateTime(From.Date), DateOnly.FromDateTime(To.Date)));
        var path = files.SaveAndOpen(file);
        InfoMessage = "Đã lưu " + path;
    });
}
