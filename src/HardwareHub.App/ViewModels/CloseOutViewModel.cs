using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HardwareHub.App.Helpers;
using HardwareHub.App.Services;
using HardwareHub.Application.Abstractions.Services;
using HardwareHub.Application.Cash;
using HardwareHub.Application.Documents;
using HardwareHub.Contracts;

namespace HardwareHub.App.ViewModels;

/// <summary>Một dòng đếm tiền: mệnh giá, số tờ, thành tiền.</summary>
public sealed partial class CashCountRow(long denomination, Action changed) : ObservableObject
{
    public long Denomination { get; } = denomination;
    public string Label => Format.Money(Denomination);

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Count), nameof(AmountText))]
    public partial string CountText { get; set; } = "";

    public int Count => int.TryParse(CountText.Trim(), out var c) && c > 0 ? c : 0;
    public long Amount => Denomination * Count;
    public string AmountText => Count == 0 ? "" : Format.Money(Amount);

    partial void OnCountTextChanged(string value) => changed();

    public void Add(int delta)
    {
        var next = Math.Max(0, Count + delta);
        CountText = next == 0 ? "" : next.ToString();
    }

    public CashCountLine ToLine() => new(Denomination, Count);
}

/// <summary>
/// Màn hình Kết toán: đếm mù, chỉ thấy số tiền mình đếm; doanh thu và chênh lệch chỉ có trên phiếu sau khi lưu.
/// Lưu thì chốt ca và in phiếu kết toán, Hủy thì bỏ không lưu. Chế độ "Đếm dự phòng" chỉ đếm để đối chiếu
/// với tiền dự phòng chuẩn, không lưu gì. Chi vặt trong ca ghi ở <see cref="Expenses"/>, mở từ màn hình này.
/// </summary>
public sealed partial class CloseOutViewModel : ViewModelBase
{
    private readonly HardwareHubClient _api;
    private readonly RetryKey _saveKey = new();
    private readonly PrintService _printer;
    private readonly StoreOptions _store;
    private readonly UserSession _session;

    public CloseOutViewModel(HardwareHubClient api, PrintService printer, StoreOptions store, UserSession session)
    {
        _api = api;
        _printer = printer;
        _store = store;
        _session = session;
        Rows = new(CashCounts.Denominations.Select(d => new CashCountRow(d, Recalculate)));
        FloatRows = new(CashCounts.Denominations.Select(d => new CashCountRow(d, Recalculate)));
        Expenses = new ExpensesViewModel(api);
        Expenses.Closed += () => IsExpenseMode = false;
    }

    public ObservableCollection<CashCountRow> Rows { get; }
    public ObservableCollection<CashCountRow> FloatRows { get; }
    public ExpensesViewModel Expenses { get; }

    /// <summary>Đang ghi chi vặt; số tờ đã đếm ở kết toán vẫn giữ.</summary>
    [ObservableProperty] public partial bool IsExpenseMode { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsCloseOutMode), nameof(Title), nameof(ActiveRows))]
    public partial bool IsFloatMode { get; set; }

    public bool IsCloseOutMode => !IsFloatMode;
    public string Title => IsFloatMode ? "Đếm dự phòng" : "Kết toán";
    public ObservableCollection<CashCountRow> ActiveRows => IsFloatMode ? FloatRows : Rows;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasShift))]
    public partial OpenShiftDto? Shift { get; set; }

    public bool HasShift => Shift is not null;

    public override string? UnfinishedWork =>
        Rows.Any(r => r.Count > 0) ? "Kết toán: đang đếm tiền, chưa lưu hoặc hủy"
        : IsFloatMode && FloatRows.Any(r => r.Count > 0) ? "Kết toán: đang đếm tiền dự phòng"
        : Expenses.UnfinishedWork ?? base.UnfinishedWork;

    /// <summary>Hủy kết toán hoặc thoát đếm dự phòng: quay về bán hàng.</summary>
    public event Action? Exited;

    // ---------- Tổng ----------
    public long CountedTotal => Rows.Sum(r => r.Amount);
    public string CountedTotalText => Format.Money(CountedTotal);

    public long FloatTotal => FloatRows.Sum(r => r.Amount);
    public string FloatTotalText => Format.Money(FloatTotal);
    public long FloatStandard => _store.CashFloat;
    public string FloatStandardText => Format.Money(FloatStandard);
    public string FloatDiffText => FloatTotal == FloatStandard ? "Đủ" : FloatTotal > FloatStandard
        ? "Dư " + Format.Money(FloatTotal - FloatStandard)
        : "Thiếu " + Format.Money(FloatStandard - FloatTotal);

    public string ActiveTotalText => IsFloatMode ? FloatTotalText : CountedTotalText;

    private static string Signed(long v) => v > 0 ? "+" + Format.Money(v) : Format.Money(v);

    private void Recalculate()
    {
        OnPropertyChanged(nameof(CountedTotal));
        OnPropertyChanged(nameof(CountedTotalText));
        OnPropertyChanged(nameof(FloatTotal));
        OnPropertyChanged(nameof(FloatTotalText));
        OnPropertyChanged(nameof(FloatDiffText));
        OnPropertyChanged(nameof(ActiveTotalText));
    }

    partial void OnIsFloatModeChanged(bool value) => Recalculate();

    public Task LoadAsync() => RunAsync(async () => Shift = await _api.EnsureShiftAsync());

    [RelayCommand]
    private void StartFloatCount()
    {
        foreach (var r in FloatRows) r.CountText = "";
        IsFloatMode = true;
        ErrorMessage = InfoMessage = null;
    }

    [RelayCommand]
    private Task OpenExpensesAsync()
    {
        ErrorMessage = InfoMessage = null;
        IsExpenseMode = true;
        return Expenses.LoadAsync();
    }

    /// <summary>Thoát đếm dự phòng về bán hàng.</summary>
    [RelayCommand]
    private void ExitFloatCount()
    {
        IsFloatMode = false;
        Exited?.Invoke();
    }

    /// <summary>Từ đếm dự phòng quay lại màn hình kết toán (giữ số đã đếm ở kết toán).</summary>
    [RelayCommand]
    private void BackToCloseOut() => IsFloatMode = false;

    [RelayCommand]
    private void Cancel()
    {
        foreach (var r in Rows) r.CountText = "";
        ErrorMessage = InfoMessage = null;
        Exited?.Invoke();
    }

    [RelayCommand]
    private Task SaveAsync() => RunAsync(async () =>
    {
        if (Shift is null) { ErrorMessage = "Không có ca đang mở để kết toán."; return; }
        if (!await Dialogs.ConfirmAsync("Lưu kết toán",
                $"Tổng tiền đếm được {CountedTotalText}.\nLưu xong ca này được chốt, phiếu kết toán được xuất ra file PDF khổ A5.", "Lưu"))
            return;

        var result = await _saveKey.SendAsync(key => _api.CloseShiftAsync(Rows.Select(r => r.ToLine()).ToList(), key));
        // Chưa có máy in: xuất phiếu kết toán ra PDF khổ A5 (lưu trong Documents\HardwareHub) và mở ra xem.
        // Ca đã chốt ở máy chủ nên xuất phiếu lỗi thì chỉ báo, vẫn phải sang ca mới.
        string? pdf = null, pdfError = null;
        try { pdf = _printer.SavePdf(new CloseOutPrint(result, _session.DisplayName), PaperSize.A5, $"KetToan_{DateTime.Now:yyyyMMdd_HHmmss}"); }
        catch (Exception ex)
        {
            Serilog.Log.Error(ex, "Không xuất được phiếu kết toán");
            pdfError = "Đã kết toán nhưng xuất phiếu PDF lỗi: " + ex.Message;
        }

        // Lưu xong vẫn ở màn hình kết toán: xóa số đã đếm, mở ca mới với tiền dự phòng.
        foreach (var r in Rows) r.CountText = "";
        Shift = null;
        await LoadAsync();
        InfoMessage = $"Đã kết toán ca. {(result.Variance is { } v and not 0 ? "Chênh lệch " + Signed(v) : "Tiền khớp")}."
            + (pdf is null ? "" : $" Phiếu lưu tại {pdf}");
        ErrorMessage = pdfError;
    });
}
