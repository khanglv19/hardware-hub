using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HardwareHub.App.Helpers;
using HardwareHub.App.Services;
using HardwareHub.Application.Abstractions.Services;
using HardwareHub.Application.Cash;
using HardwareHub.Application.Documents;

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
/// Màn hình Kết toán (thay cho "Ca làm việc"): đếm số tờ từng mệnh giá, xem tiền lý thuyết và chênh lệch,
/// Lưu thì chốt ca và in phiếu kết toán, Hủy thì bỏ không lưu. Chế độ "Đếm dự phòng" chỉ đếm để đối chiếu
/// với tiền dự phòng chuẩn, không lưu gì.
/// </summary>
public sealed partial class CloseOutViewModel : ViewModelBase
{
    private readonly IUseCases _useCases;
    private readonly PrintService _printer;
    private readonly StoreOptions _store;
    private readonly UserSession _session;

    public CloseOutViewModel(IUseCases useCases, PrintService printer, StoreOptions store, UserSession session)
    {
        _useCases = useCases;
        _printer = printer;
        _store = store;
        _session = session;
        Rows = new(CashCounts.Denominations.Select(d => new CashCountRow(d, Recalculate)));
        FloatRows = new(CashCounts.Denominations.Select(d => new CashCountRow(d, Recalculate)));
    }

    public ObservableCollection<CashCountRow> Rows { get; }
    public ObservableCollection<CashCountRow> FloatRows { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsCloseOutMode), nameof(Title), nameof(ActiveRows))]
    public partial bool IsFloatMode { get; set; }

    public bool IsCloseOutMode => !IsFloatMode;
    public string Title => IsFloatMode ? "Đếm dự phòng" : "Kết toán";
    public ObservableCollection<CashCountRow> ActiveRows => IsFloatMode ? FloatRows : Rows;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasShift))]
    public partial CloseOutDto? Preview { get; set; }

    public bool HasShift => Preview is not null;

    public override string? UnfinishedWork =>
        Rows.Any(r => r.Count > 0) ? "Kết toán: đang đếm tiền, chưa lưu hoặc hủy"
        : IsFloatMode && FloatRows.Any(r => r.Count > 0) ? "Kết toán: đang đếm tiền dự phòng"
        : !string.IsNullOrWhiteSpace(ExpenseAmount) || !string.IsNullOrWhiteSpace(ExpenseNote) ? "Kết toán: khoản chi đang nhập chưa ghi"
        : base.UnfinishedWork;

    [ObservableProperty] public partial string ExpenseAmount { get; set; } = "";
    [ObservableProperty] public partial string ExpenseNote { get; set; } = "";

    /// <summary>Kết toán xong (đã lưu, đã in): màn hình đăng xuất để ca sau đăng nhập.</summary>
    public event Action? Completed;

    /// <summary>Hủy kết toán hoặc thoát đếm dự phòng: quay về bán hàng.</summary>
    public event Action? Exited;

    // ---------- Tổng ----------
    public long CountedTotal => Rows.Sum(r => r.Amount);
    public string CountedTotalText => Format.Money(CountedTotal);
    public long Variance => CountedTotal - (Preview?.ExpectedCash ?? 0);
    public string VarianceText => Signed(Variance);
    public long CashToHandIn => Math.Max(0, CountedTotal - (Preview?.Float ?? 0));
    public string CashToHandInText => Format.Money(CashToHandIn);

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
        OnPropertyChanged(nameof(Variance));
        OnPropertyChanged(nameof(VarianceText));
        OnPropertyChanged(nameof(CashToHandIn));
        OnPropertyChanged(nameof(CashToHandInText));
        OnPropertyChanged(nameof(FloatTotal));
        OnPropertyChanged(nameof(FloatTotalText));
        OnPropertyChanged(nameof(FloatDiffText));
        OnPropertyChanged(nameof(ActiveTotalText));
    }

    partial void OnIsFloatModeChanged(bool value) => Recalculate();
    partial void OnPreviewChanged(CloseOutDto? value) => Recalculate();

    public Task LoadAsync() => RunAsync(async () =>
    {
        await _useCases.SendAsync(new EnsureShiftOpenCommand());
        Preview = await _useCases.QueryAsync(new GetCloseOutQuery());
    });

    [RelayCommand]
    private void StartFloatCount()
    {
        foreach (var r in FloatRows) r.CountText = "";
        IsFloatMode = true;
        ErrorMessage = InfoMessage = null;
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
        if (Preview is null) { ErrorMessage = "Không có ca đang mở để kết toán."; return; }
        if (!await Dialogs.ConfirmAsync("Lưu kết toán",
                $"Tổng tiền đếm được {CountedTotalText}.\nLưu xong ca này được chốt, phiếu kết toán được xuất ra file PDF khổ A5.", "Lưu"))
            return;

        var result = await _useCases.SendAsync(new CloseOutShiftCommand(Rows.Select(r => r.ToLine()).ToList()));
        // Chưa có máy in: xuất phiếu kết toán ra PDF khổ A5 (lưu trong Documents\HardwareHub) và mở ra xem.
        var pdf = _printer.SavePdf(new CloseOutPrint(result, _session.DisplayName), PaperSize.A5, $"KetToan_{DateTime.Now:yyyyMMdd_HHmmss}");

        // Lưu xong vẫn ở màn hình kết toán: xóa số đã đếm, mở ca mới với tiền dự phòng.
        foreach (var r in Rows) r.CountText = "";
        Preview = null;
        await LoadAsync();
        InfoMessage = $"Đã kết toán ca, phiếu lưu tại {pdf}";
        Completed?.Invoke();
    });

    [RelayCommand]
    private Task RecordExpenseAsync() => RunAsync(async () =>
    {
        Format.TryParseMoney(ExpenseAmount, out var amount);
        await _useCases.SendAsync(new RecordExpenseCommand(amount, ExpenseNote));
        Preview = await _useCases.QueryAsync(new GetCloseOutQuery());
        ExpenseAmount = ExpenseNote = "";
        InfoMessage = $"Đã ghi khoản chi {Format.Money(amount)}.";
    });
}
