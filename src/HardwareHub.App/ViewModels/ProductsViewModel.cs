using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HardwareHub.App.Helpers;
using HardwareHub.App.Services;
using HardwareHub.Application.Catalog;
using HardwareHub.Domain.Pricing;

namespace HardwareHub.App.ViewModels;

public sealed partial class ProductsViewModel(IUseCases useCases) : ViewModelBase
{
    private CancellationTokenSource? _searchCts;

    public ObservableCollection<ProductSearchItem> Items { get; } = [];

    [ObservableProperty] public partial string SearchText { get; set; } = "";

    // Form thêm nhanh mặt hàng
    [ObservableProperty] public partial string NewCode { get; set; } = "";
    [ObservableProperty] public partial string NewName { get; set; } = "";
    [ObservableProperty] public partial string NewBaseUnit { get; set; } = "";
    [ObservableProperty] public partial string NewRetailPrice { get; set; } = "";
    [ObservableProperty] public partial string NewAltUnit { get; set; } = "";
    [ObservableProperty] public partial string NewAltFactor { get; set; } = "";
    [ObservableProperty] public partial string NewAltPrice { get; set; } = "";

    /// <summary>Tìm khi gõ, chờ 250 ms để không truy vấn theo từng phím.</summary>
    partial void OnSearchTextChanged(string value)
    {
        _searchCts?.Cancel();
        _searchCts = new CancellationTokenSource();
        var token = _searchCts.Token;
        _ = Task.Delay(250, token).ContinueWith(_ => SearchCommand.ExecuteAsync(null),
            token, TaskContinuationOptions.OnlyOnRanToCompletion, TaskScheduler.FromCurrentSynchronizationContext());
    }

    [RelayCommand]
    private Task SearchAsync() => RunAsync(async () =>
    {
        var result = await useCases.QueryAsync(new SearchProductsQuery(SearchText, Take: 100));
        Items.Clear();
        foreach (var item in result) Items.Add(item);
    });

    [RelayCommand]
    private Task CreateAsync() => RunAsync(async () =>
    {
        var units = new List<UnitInput>();
        var prices = new List<PriceInput>();

        if (Format.TryParseMoney(NewRetailPrice, out var retail))
            prices.Add(new PriceInput(NewBaseUnit, PriceTier.Retail, retail));

        if (!string.IsNullOrWhiteSpace(NewAltUnit) && decimal.TryParse(NewAltFactor, out var factor))
        {
            units.Add(new UnitInput(NewAltUnit, factor));
            if (Format.TryParseMoney(NewAltPrice, out var altPrice))
                prices.Add(new PriceInput(NewAltUnit, PriceTier.Retail, altPrice));
        }

        await useCases.SendAsync(new CreateProductCommand(NewCode, NewName, NewBaseUnit, units, prices, []));
        InfoMessage = $"Đã thêm {NewName}.";
        SearchText = NewCode;
        NewCode = NewName = NewBaseUnit = NewRetailPrice = NewAltUnit = NewAltFactor = NewAltPrice = "";
    });
}
