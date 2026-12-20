using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HardwareHub.App.Services;
using HardwareHub.Application.Partners;
using HardwareHub.Domain.Pricing;
using static HardwareHub.App.ViewModels.Text;

namespace HardwareHub.App.ViewModels;

internal static class Text
{
    public static string? NullIfEmpty(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}

public sealed record TierOption(PriceTier Tier, string Name)
{
    public static readonly TierOption[] All =
    [
        new(PriceTier.Retail, "Lẻ"), new(PriceTier.Worker, "Thợ"),
        new(PriceTier.Contractor, "Nhà thầu"), new(PriceTier.Dealer, "Đại lý"),
    ];

    public static string NameOf(PriceTier tier) => All.First(t => t.Tier == tier).Name;
}

public sealed partial class CustomersViewModel(IUseCases useCases) : ViewModelBase
{
    public ObservableCollection<CustomerDto> Items { get; } = [];
    public ObservableCollection<CustomerProjectDto> Projects { get; } = [];
    public TierOption[] Tiers => TierOption.All;

    [ObservableProperty] public partial string SearchText { get; set; } = "";
    [ObservableProperty] public partial bool IncludeInactive { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEditingExisting))]
    public partial CustomerDto? Selected { get; set; }

    [ObservableProperty] public partial string Code { get; set; } = "";
    [ObservableProperty] public partial string Name { get; set; } = "";
    [ObservableProperty] public partial string Phone { get; set; } = "";
    [ObservableProperty] public partial string Address { get; set; } = "";
    [ObservableProperty] public partial TierOption Tier { get; set; } = TierOption.All[0];
    [ObservableProperty] public partial double CreditLimit { get; set; }
    [ObservableProperty] public partial double MaxDebtDays { get; set; } = 30;
    [ObservableProperty] public partial string Note { get; set; } = "";
    [ObservableProperty] public partial bool IsActive { get; set; } = true;
    [ObservableProperty] public partial string NewProjectName { get; set; } = "";
    [ObservableProperty] public partial string NewProjectAddress { get; set; } = "";

    public bool IsEditingExisting => Selected is not null;

    partial void OnSearchTextChanged(string value) => SearchCommand.Execute(null);
    partial void OnIncludeInactiveChanged(bool value) => SearchCommand.Execute(null);

    partial void OnSelectedChanged(CustomerDto? value)
    {
        Code = value?.Code ?? "";
        Name = value?.Name ?? "";
        Phone = value?.Phone ?? "";
        Address = value?.Address ?? "";
        Tier = TierOption.All.First(t => t.Tier == (value?.Tier ?? PriceTier.Retail));
        CreditLimit = value?.CreditLimit ?? 0;
        MaxDebtDays = value?.MaxDebtDays ?? 30;
        Note = value?.Note ?? "";
        IsActive = value?.IsActive ?? true;
        NewProjectName = NewProjectAddress = "";
        MarkClean();
        _ = LoadProjectsAsync();
    }

    protected override string ScreenName => "Khách hàng";
    protected override string? FormState => State(Code, Name, Phone, Address, Tier.Tier, CreditLimit, MaxDebtDays, Note, IsActive, NewProjectName, NewProjectAddress);

    private async Task LoadProjectsAsync()
    {
        Projects.Clear();
        if (Selected is { } c) foreach (var p in await useCases.QueryAsync(new GetCustomerProjectsQuery(c.Id))) Projects.Add(p);
    }

    [RelayCommand]
    private Task SearchAsync() => RunAsync(async () =>
    {
        var keep = Selected?.Id;
        var list = await useCases.QueryAsync(new SearchCustomersQuery(SearchText, IncludeInactive, 500));
        Items.Clear();
        foreach (var c in list) Items.Add(c);
        if (keep is { } id) Selected = Items.FirstOrDefault(i => i.Id == id);
    });

    [RelayCommand]
    private void New() { if (Selected is null) OnSelectedChanged(null); else Selected = null; }

    [RelayCommand]
    private Task SaveAsync() => RunAsync(async () =>
    {
        var id = await useCases.SendAsync(new SaveCustomerCommand(Selected?.Id, NullIfEmpty(Code), Name, NullIfEmpty(Phone), NullIfEmpty(Address), Tier.Tier,
            (long)CreditLimit, MaxDebtDays > 0 ? (int)MaxDebtDays : null, NullIfEmpty(Note), IsActive));
        await SearchAsync();
        Selected = Items.FirstOrDefault(i => i.Id == id) ?? await useCases.QueryAsync(new GetCustomerQuery(id));
        MarkClean();
        InfoMessage = "Đã lưu khách hàng.";
    });

    [RelayCommand]
    private Task AddProjectAsync() => RunAsync(async () =>
    {
        if (Selected is not { } c || string.IsNullOrWhiteSpace(NewProjectName)) return;
        await useCases.SendAsync(new AddCustomerProjectCommand(c.Id, NewProjectName, NewProjectAddress));
        NewProjectName = NewProjectAddress = "";
        MarkClean();
        await LoadProjectsAsync();
    });
}

public sealed partial class SuppliersViewModel(IUseCases useCases) : ViewModelBase
{
    public ObservableCollection<SupplierDto> Items { get; } = [];

    [ObservableProperty] public partial string SearchText { get; set; } = "";
    [ObservableProperty] public partial SupplierDto? Selected { get; set; }
    [ObservableProperty] public partial string Code { get; set; } = "";
    [ObservableProperty] public partial string Name { get; set; } = "";
    [ObservableProperty] public partial string Phone { get; set; } = "";
    [ObservableProperty] public partial string Address { get; set; } = "";
    [ObservableProperty] public partial string Note { get; set; } = "";
    [ObservableProperty] public partial bool IsActive { get; set; } = true;

    partial void OnSearchTextChanged(string value) => SearchCommand.Execute(null);

    partial void OnSelectedChanged(SupplierDto? value)
    {
        Code = value?.Code ?? "";
        Name = value?.Name ?? "";
        Phone = value?.Phone ?? "";
        Address = value?.Address ?? "";
        Note = value?.Note ?? "";
        IsActive = value?.IsActive ?? true;
        MarkClean();
    }

    protected override string ScreenName => "Nhà cung cấp";
    protected override string? FormState => State(Code, Name, Phone, Address, Note, IsActive);

    [RelayCommand]
    private Task SearchAsync() => RunAsync(async () =>
    {
        var keep = Selected?.Id;
        var list = await useCases.QueryAsync(new SearchSuppliersQuery(SearchText, true, 500));
        Items.Clear();
        foreach (var s in list) Items.Add(s);
        if (keep is { } id) Selected = Items.FirstOrDefault(i => i.Id == id);
    });

    [RelayCommand]
    private void New() { if (Selected is null) OnSelectedChanged(null); else Selected = null; }

    [RelayCommand]
    private Task SaveAsync() => RunAsync(async () =>
    {
        var id = await useCases.SendAsync(new SaveSupplierCommand(Selected?.Id, NullIfEmpty(Code), Name, NullIfEmpty(Phone), NullIfEmpty(Address), NullIfEmpty(Note), IsActive));
        await SearchAsync();
        Selected = Items.FirstOrDefault(i => i.Id == id);
        MarkClean();
        InfoMessage = "Đã lưu nhà cung cấp.";
    });
}
