using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HardwareHub.App.Helpers;
using HardwareHub.App.Services;
using HardwareHub.Application.Cash;

namespace HardwareHub.App.ViewModels;

public sealed partial class ShiftViewModel(IUseCases useCases) : ViewModelBase
{
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasOpenShift), nameof(HasNoShift))]
    public partial ShiftSummary? Current { get; set; }

    [ObservableProperty] public partial string OpeningCash { get; set; } = "";
    [ObservableProperty] public partial string CountedCash { get; set; } = "";
    [ObservableProperty] public partial string VarianceNote { get; set; } = "";
    [ObservableProperty] public partial string ExpenseAmount { get; set; } = "";
    [ObservableProperty] public partial string ExpenseNote { get; set; } = "";

    public bool HasOpenShift => Current is not null;
    public bool HasNoShift => Current is null;

    public Task LoadAsync() => RunAsync(async () => Current = await useCases.QueryAsync(new GetCurrentShiftQuery()));

    [RelayCommand]
    private Task OpenAsync() => RunAsync(async () =>
    {
        Format.TryParseMoney(OpeningCash, out var cash);
        await useCases.SendAsync(new OpenShiftCommand(cash));
        Current = await useCases.QueryAsync(new GetCurrentShiftQuery());
        InfoMessage = "Đã mở ca.";
    });

    [RelayCommand]
    private Task RecordExpenseAsync() => RunAsync(async () =>
    {
        Format.TryParseMoney(ExpenseAmount, out var amount);
        await useCases.SendAsync(new RecordExpenseCommand(amount, ExpenseNote));
        Current = await useCases.QueryAsync(new GetCurrentShiftQuery());
        ExpenseAmount = ExpenseNote = "";
    });

    [RelayCommand]
    private Task CloseAsync() => RunAsync(async () =>
    {
        Format.TryParseMoney(CountedCash, out var counted);
        var closed = await useCases.SendAsync(new CloseShiftCommand(counted, VarianceNote));
        InfoMessage = $"Đã chốt ca. Lý thuyết {Format.Money(closed.ExpectedCash)}, đếm được {Format.Money(counted)}, lệch {Format.Money(closed.Variance ?? 0)}.";
        Current = null;
        CountedCash = VarianceNote = "";
    });
}
