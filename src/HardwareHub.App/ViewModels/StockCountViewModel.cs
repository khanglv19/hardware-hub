using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HardwareHub.App.Helpers;
using HardwareHub.App.Services;
using HardwareHub.Application.Catalog;
using HardwareHub.Application.Documents;
using HardwareHub.Application.Inventory;
using HardwareHub.Domain.Inventory;

namespace HardwareHub.App.ViewModels;

public sealed partial class CountLineViewModel(StockCountLineDto line, bool showBook, Action changed) : ObservableObject
{
    public StockCountLineDto Line { get; } = line;
    public bool ShowBook { get; } = showBook;
    public string BookText => ShowBook ? Format.Quantity(Line.Snapshot) : "";

    /// <summary>NaN = chưa đếm.</summary>
    [ObservableProperty] public partial double Counted { get; set; } = line.Counted is { } c ? (double)c : double.NaN;
    [ObservableProperty] public partial string Note { get; set; } = line.Note ?? "";

    public bool IsDirty { get; private set; }
    public decimal? Variance => double.IsNaN(Counted) ? null : (decimal)Counted - Line.Snapshot;
    public string VarianceText => !ShowBook || Variance is not { } v || v == 0 ? "" : (v > 0 ? "+" : "") + Format.Quantity(v);

    partial void OnCountedChanged(double value)
    {
        IsDirty = true;
        OnPropertyChanged(nameof(VarianceText));
        changed();
    }

    partial void OnNoteChanged(string value) => IsDirty = true;

    public CountEntry ToEntry() => new(Line.Id, double.IsNaN(Counted) ? null : (decimal)Counted, Note);
}

public sealed partial class StockCountViewModel(IUseCases useCases, PrintService printer, UserSession session) : ViewModelBase
{
    public ObservableCollection<StockCountListItem> Counts { get; } = [];
    public ObservableCollection<CountLineViewModel> Lines { get; } = [];
    public ObservableCollection<NamedItem> Categories { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasCount), nameof(IsCounting))]
    public partial StockCountDto? Current { get; set; }

    [ObservableProperty] public partial StockCountListItem? SelectedCount { get; set; }
    [ObservableProperty] public partial string NewScope { get; set; } = "";
    [ObservableProperty] public partial NamedItem? NewCategory { get; set; }
    [ObservableProperty] public partial string NewSearch { get; set; } = "";
    [ObservableProperty] public partial bool NewOnlyInStock { get; set; }
    /// <summary>Người đếm không nên thấy số sổ sách; chủ/quản lý bật lên để xem chênh lệch.</summary>
    [ObservableProperty] public partial bool ShowBook { get; set; }
    [ObservableProperty] public partial string Filter { get; set; } = "";
    [ObservableProperty] public partial string ApproveNote { get; set; } = "";
    [ObservableProperty] public partial string Progress { get; set; } = "";

    public bool HasCount => Current is not null;
    public bool IsCounting => Current?.Status == StockCountStatus.Counting;
    public bool CanSeeValue => session.Can(Domain.Identity.Permission.ViewCostAndProfit);

    async partial void OnSelectedCountChanged(StockCountListItem? value)
    {
        if (value is not null && value.Id != Current?.Id) await OpenAsync(value.Id);
    }

    partial void OnShowBookChanged(bool value)
    {
        // Đổi chế độ hiện số sổ sách: giữ số đang nhập
        var typed = _all.Where(l => l.IsDirty).ToDictionary(l => l.Line.Id, l => (l.Counted, l.Note));
        Rebuild();
        foreach (var vm in _all)
            if (typed.TryGetValue(vm.Line.Id, out var t)) { vm.Counted = t.Counted; vm.Note = t.Note; }
    }

    partial void OnFilterChanged(string value) => ApplyFilter();

    [RelayCommand]
    private Task LoadAsync() => RunAsync(async () =>
    {
        var (categories, _) = await useCases.QueryAsync(new GetCatalogListsQuery());
        Categories.Clear();
        foreach (var c in categories) Categories.Add(c);
        await LoadListAsync();
    });

    private async Task LoadListAsync()
    {
        Counts.Clear();
        foreach (var c in await useCases.QueryAsync(new ListStockCountsQuery())) Counts.Add(c);
    }

    private Task OpenAsync(Guid id) => RunAsync(async () =>
    {
        await SaveDirtyAsync();
        Current = await useCases.QueryAsync(new GetStockCountQuery(id));
        ShowBook = Current.Status != StockCountStatus.Counting;
        Rebuild();
    });

    private readonly List<CountLineViewModel> _all = [];

    public override string? UnfinishedWork =>
        _all.Any(l => l.IsDirty) ? "Kiểm kho: số đếm chưa lưu" : base.UnfinishedWork;

    /// <summary>Tạo lại các dòng từ phiếu (bỏ số đang gõ dở) — gọi sau khi mở hoặc tải lại phiếu.</summary>
    private void Rebuild()
    {
        _all.Clear();
        if (Current is not null)
            foreach (var l in Current.Lines) _all.Add(new CountLineViewModel(l, ShowBook, UpdateProgress));
        ApplyFilter();
    }

    private void ApplyFilter()
    {
        Lines.Clear();
        var terms = SearchTerms(Filter);
        foreach (var vm in _all.Where(v => terms.All(t => (v.Line.Code + " " + v.Line.Name).Contains(t, StringComparison.OrdinalIgnoreCase))))
            Lines.Add(vm);
        UpdateProgress();
    }

    private static string[] SearchTerms(string text) => text.Split(' ', StringSplitOptions.RemoveEmptyEntries);

    private void UpdateProgress()
    {
        if (Current is null) { Progress = ""; return; }
        var counted = _all.Count(l => !double.IsNaN(l.Counted));
        Progress = $"{Current.Number} · {Current.Scope} · đã đếm {counted}/{Current.Lines.Count} mặt hàng"
                   + (ShowBook && CanSeeValue && Current.Status != StockCountStatus.Counting
                       ? $" · thừa {Format.Money(Current.Surplus)} · thiếu {Format.Money(-Current.Shortage)}" : "");
    }

    [RelayCommand]
    private Task StartAsync() => RunAsync(async () =>
    {
        var id = await useCases.SendAsync(new StartStockCountCommand(Empty(NewScope) ?? NewCategory?.Name, NewCategory?.Id, Empty(NewSearch), NewOnlyInStock));
        NewScope = NewSearch = "";
        await LoadListAsync();
        SelectedCount = Counts.FirstOrDefault(c => c.Id == id);
        InfoMessage = "Đã chụp số tồn. In phiếu đếm cho người đếm, rồi nhập số đếm vào đây.";
    });

    private async Task SaveDirtyAsync()
    {
        if (Current is not { Status: StockCountStatus.Counting }) return;
        var dirty = _all.Where(l => l.IsDirty).Select(l => l.ToEntry()).ToList();
        if (dirty.Count == 0) return;
        await useCases.SendAsync(new RecordStockCountsCommand(Current.Id, dirty));
    }

    [RelayCommand]
    private Task SaveAsync() => RunAsync(async () =>
    {
        if (Current is null) return;
        await SaveDirtyAsync();
        await ReloadAsync();
        InfoMessage = "Đã lưu số đếm.";
    });

    private async Task ReloadAsync()
    {
        Current = await useCases.QueryAsync(new GetStockCountQuery(Current!.Id));
        Rebuild();
        await LoadListAsync();
        SelectedCount = Counts.FirstOrDefault(c => c.Id == Current.Id);
    }

    [RelayCommand]
    private Task ApproveAsync() => RunWithApprovalAsync(async approval =>
    {
        if (Current is null) return;
        await SaveDirtyAsync();
        if (!await Dialogs.ConfirmAsync("Duyệt kiểm kho",
                "Tồn kho của các mặt hàng đã đếm sẽ được điều chỉnh theo chênh lệch. Mặt hàng chưa đếm giữ nguyên. Không hoàn tác được.", "Duyệt"))
            return;
        var changed = await useCases.SendAsync(new ApproveStockCountCommand(Current.Id, Empty(ApproveNote), approval));
        ApproveNote = "";
        ShowBook = true;
        await ReloadAsync();
        InfoMessage = $"Đã duyệt, điều chỉnh {changed} mặt hàng.";
    });

    [RelayCommand]
    private Task CancelCountAsync() => RunAsync(async () =>
    {
        if (Current is null || !await Dialogs.ConfirmAsync("Hủy phiếu kiểm", "Bỏ phiếu kiểm này, không điều chỉnh tồn kho?", "Hủy phiếu")) return;
        await useCases.SendAsync(new CancelStockCountCommand(Current.Id));
        await ReloadAsync();
    });

    [RelayCommand]
    private Task PrintSheetAsync() => RunAsync(async () =>
    {
        if (Current is null) return;
        await printer.PrintAsync(new StockCountPrint(Current, false), PaperSize.A4, Current.Number);
    });

    [RelayCommand]
    private Task PdfAsync() => RunAsync(async () =>
    {
        if (Current is null) return;
        await SaveDirtyAsync();
        var fresh = await useCases.QueryAsync(new GetStockCountQuery(Current.Id));
        printer.SavePdf(new StockCountPrint(fresh, fresh.Status != StockCountStatus.Counting || ShowBook), PaperSize.A4, fresh.Number);
    });

    private static string? Empty(string s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}
