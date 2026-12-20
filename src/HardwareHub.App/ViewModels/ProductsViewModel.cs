using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HardwareHub.App.Helpers;
using HardwareHub.App.Services;
using HardwareHub.Application.Catalog;
using HardwareHub.Domain.Identity;
using HardwareHub.Domain.Pricing;

namespace HardwareHub.App.ViewModels;

/// <summary>Một đơn vị tính cùng 4 mức giá của nó (một dòng trong bảng giá).</summary>
public sealed partial class UnitPriceRow : ObservableObject
{
    public Guid? Id { get; init; }
    public bool IsBase { get; init; }
    public bool IsNew => Id is null;
    public bool CanEditFactor => !IsBase;

    [ObservableProperty] public partial string Name { get; set; } = "";
    [ObservableProperty] public partial double Factor { get; set; } = 1;
    [ObservableProperty] public partial double Retail { get; set; } = double.NaN;
    [ObservableProperty] public partial double Worker { get; set; } = double.NaN;
    [ObservableProperty] public partial double Contractor { get; set; } = double.NaN;
    [ObservableProperty] public partial double Dealer { get; set; } = double.NaN;

    public IEnumerable<(PriceTier Tier, long Price)> Prices()
    {
        foreach (var (tier, value) in new[] { (PriceTier.Retail, Retail), (PriceTier.Worker, Worker), (PriceTier.Contractor, Contractor), (PriceTier.Dealer, Dealer) })
            if (!double.IsNaN(value) && value >= 0) yield return (tier, (long)value);
    }

    public void SetPrice(PriceTier tier, long price)
    {
        switch (tier)
        {
            case PriceTier.Retail: Retail = price; break;
            case PriceTier.Worker: Worker = price; break;
            case PriceTier.Contractor: Contractor = price; break;
            case PriceTier.Dealer: Dealer = price; break;
        }
    }
}

public sealed partial class ProductsViewModel(IUseCases useCases, UserSession session) : ViewModelBase
{
    private CancellationTokenSource? _searchCts;

    public ObservableCollection<ProductSearchItem> Items { get; } = [];
    public ObservableCollection<UnitPriceRow> Units { get; } = [];
    public ObservableCollection<PriceHistoryDto> History { get; } = [];
    public ObservableCollection<NamedItem> Categories { get; } = [];
    public ObservableCollection<NamedItem> Brands { get; } = [];

    public bool CanChangePrices => session.Can(Permission.ChangePrices);
    public bool CanViewCost => session.Can(Permission.ViewCostAndProfit);

    [ObservableProperty] public partial string SearchText { get; set; } = "";
    [ObservableProperty] public partial bool IncludeDiscontinued { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsNew), nameof(EditorTitle))]
    public partial ProductSearchItem? Selected { get; set; }

    [ObservableProperty] public partial bool IsEditorOpen { get; set; }
    [ObservableProperty] public partial string Code { get; set; } = "";
    [ObservableProperty] public partial string Name { get; set; } = "";
    [ObservableProperty] public partial string BaseUnit { get; set; } = "";
    [ObservableProperty] public partial string Aliases { get; set; } = "";
    [ObservableProperty] public partial string Specification { get; set; } = "";
    [ObservableProperty] public partial NamedItem? Category { get; set; }
    [ObservableProperty] public partial NamedItem? Brand { get; set; }
    [ObservableProperty] public partial double MinStock { get; set; }
    [ObservableProperty] public partial string Location { get; set; } = "";
    [ObservableProperty] public partial bool SoldByWeight { get; set; }
    [ObservableProperty] public partial bool AllowCutting { get; set; }
    [ObservableProperty] public partial bool IsDiscontinued { get; set; }
    [ObservableProperty] public partial string Barcodes { get; set; } = "";
    [ObservableProperty] public partial string PriceReason { get; set; } = "";
    [ObservableProperty] public partial string StockText { get; set; } = "";
    [ObservableProperty] public partial string NewUnitName { get; set; } = "";
    [ObservableProperty] public partial double NewUnitFactor { get; set; }

    public bool IsNew => Selected is null;
    public string EditorTitle => Selected is null ? "Thêm mặt hàng mới" : "Sửa: " + Selected.Name;

    partial void OnSearchTextChanged(string value)
    {
        _searchCts?.Cancel();
        _searchCts = new CancellationTokenSource();
        var token = _searchCts.Token;
        _ = Task.Delay(250, token).ContinueWith(_ => SearchCommand.ExecuteAsync(null),
            token, TaskContinuationOptions.OnlyOnRanToCompletion, TaskScheduler.FromCurrentSynchronizationContext());
    }

    partial void OnIncludeDiscontinuedChanged(bool value) => SearchCommand.Execute(null);

    partial void OnSelectedChanged(ProductSearchItem? value)
    {
        if (value is not null) _ = RunAsync(() => LoadAsync(value.Id));
    }

    [RelayCommand]
    private Task InitAsync() => RunAsync(async () =>
    {
        await LoadListsAsync();
        await SearchAsync();
    });

    private async Task LoadListsAsync()
    {
        var (categories, brands) = await useCases.QueryAsync(new GetCatalogListsQuery());
        Categories.Clear();
        foreach (var c in categories) Categories.Add(c);
        Brands.Clear();
        foreach (var b in brands) Brands.Add(b);
    }

    [RelayCommand]
    private Task SearchAsync() => RunAsync(async () =>
    {
        var result = await useCases.QueryAsync(new SearchProductsQuery(SearchText, 200, IncludeDiscontinued));
        Items.Clear();
        foreach (var item in result) Items.Add(item);
    });

    private async Task LoadAsync(Guid id)
    {
        var d = await useCases.QueryAsync(new GetProductDetailQuery(id));
        if (d is null) return;
        Code = d.Code;
        Name = d.Name;
        BaseUnit = d.Units.Single(u => u.IsBase).Name;
        Aliases = d.Aliases ?? "";
        Specification = d.Specification ?? "";
        Category = Categories.FirstOrDefault(c => c.Id == d.CategoryId);
        Brand = Brands.FirstOrDefault(b => b.Id == d.BrandId);
        MinStock = (double)d.MinStock;
        Location = d.Location ?? "";
        SoldByWeight = d.SoldByWeight;
        AllowCutting = d.AllowCutting;
        IsDiscontinued = d.IsDiscontinued;
        Barcodes = string.Join(", ", d.Barcodes);
        PriceReason = "";
        StockText = $"Tồn {Format.Quantity(d.OnHand)} {BaseUnit}" + (CanViewCost ? $" · giá vốn bình quân {Format.Money((long)d.AverageCost)}/{BaseUnit}" : "");

        Units.Clear();
        foreach (var u in d.Units)
        {
            var row = new UnitPriceRow { Id = u.Id, IsBase = u.IsBase, Name = u.Name, Factor = (double)u.Factor };
            foreach (var p in d.Prices.Where(p => p.ProductUnitId == u.Id)) row.SetPrice(p.Tier, p.Price);
            Units.Add(row);
        }

        History.Clear();
        foreach (var h in await useCases.QueryAsync(new GetPriceHistoryQuery(id))) History.Add(h);
        IsEditorOpen = true;
        MarkClean();
    }

    protected override string ScreenName => "Hàng hóa";
    protected override string? FormState => State(Code, Name, BaseUnit, Aliases, Specification, Category?.Id, Brand?.Id, MinStock, Location,
        SoldByWeight, AllowCutting, IsDiscontinued, Barcodes, PriceReason, NewUnitName, NewUnitFactor,
        Units.Select(u => State(u.Name, u.Factor, u.Retail, u.Worker, u.Contractor, u.Dealer)));

    [RelayCommand]
    private void New()
    {
        Selected = null;
        Code = Name = BaseUnit = Aliases = Specification = Location = Barcodes = PriceReason = StockText = "";
        Category = null;
        Brand = null;
        MinStock = 0;
        SoldByWeight = AllowCutting = IsDiscontinued = false;
        Units.Clear();
        History.Clear();
        Units.Add(new UnitPriceRow { IsBase = true, Name = "", Factor = 1 });
        IsEditorOpen = true;
        MarkClean();
    }

    partial void OnBaseUnitChanged(string value)
    {
        if (IsNew && Units.FirstOrDefault(u => u.IsBase) is { } b) b.Name = value;
    }

    [RelayCommand]
    private void AddUnit()
    {
        if (string.IsNullOrWhiteSpace(NewUnitName) || NewUnitFactor <= 0) { ErrorMessage = "Nhập tên đơn vị và hệ số quy đổi (vd: 1 cây = 7,21 kg)."; return; }
        Units.Add(new UnitPriceRow { Name = NewUnitName.Trim(), Factor = NewUnitFactor });
        NewUnitName = "";
        NewUnitFactor = 0;
    }

    [RelayCommand]
    private Task AddCategoryAsync() => RunAsync(async () =>
    {
        var name = await Dialogs.AskTextAsync("Thêm nhóm hàng", "Tên nhóm (vd: Thép xây dựng, Ống nước, Dây điện)");
        if (string.IsNullOrWhiteSpace(name)) return;
        var id = await useCases.SendAsync(new AddCategoryCommand(name));
        await LoadListsAsync();
        Category = Categories.FirstOrDefault(c => c.Id == id);
    });

    [RelayCommand]
    private Task AddBrandAsync() => RunAsync(async () =>
    {
        var name = await Dialogs.AskTextAsync("Thêm thương hiệu", "Tên thương hiệu (vd: Hòa Phát, Bình Minh, Cadivi)");
        if (string.IsNullOrWhiteSpace(name)) return;
        var id = await useCases.SendAsync(new AddBrandCommand(name));
        await LoadListsAsync();
        Brand = Brands.FirstOrDefault(b => b.Id == id);
    });

    [RelayCommand]
    private Task SaveAsync() => RunAsync(async () =>
    {
        var barcodes = Barcodes.Split([',', ';', ' '], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
        Guid id;
        if (IsNew)
        {
            id = await useCases.SendAsync(new CreateProductCommand(Code, Name, BaseUnit,
                Units.Where(u => !u.IsBase).Select(u => new UnitInput(u.Name, (decimal)u.Factor)).ToList(),
                CanChangePrices ? Units.SelectMany(u => u.Prices().Select(p => new PriceInput(u.Name, p.Tier, p.Price))).ToList() : [],
                barcodes, Category?.Id, Brand?.Id, Empty(Aliases), Empty(Specification), SoldByWeight, AllowCutting, (decimal)MinStock));
            var created = await useCases.QueryAsync(new GetProductDetailQuery(id));
            InfoMessage = $"Đã thêm {created?.Code} {Name}.";
        }
        else
        {
            id = Selected!.Id;
            await useCases.SendAsync(new UpdateProductCommand(id, Name, Empty(Aliases), Empty(Specification), Category?.Id, Brand?.Id,
                (decimal)MinStock, Empty(Location), SoldByWeight, AllowCutting, IsDiscontinued,
                Units.Select(u => new UnitEdit(u.Id, u.Name, (decimal)u.Factor)).ToList(), barcodes));

            var changed = 0;
            if (CanChangePrices)
            {
                // Đơn vị mới vừa thêm có Id sau khi lưu: lấy lại để ghép giá theo tên đơn vị.
                var detail = await useCases.QueryAsync(new GetProductDetailQuery(id));
                var unitIds = detail!.Units.ToDictionary(u => u.Name, u => u.Id, StringComparer.OrdinalIgnoreCase);
                var changes = Units.SelectMany(u => u.Prices().Select(p => new PriceChange(unitIds[u.Name], p.Tier, p.Price))).ToList();
                changed = await useCases.SendAsync(new SetProductPricesCommand(id, changes, Empty(PriceReason)));
            }
            InfoMessage = changed > 0 ? $"Đã lưu, đổi {changed} mức giá." : "Đã lưu.";
        }
        var info = InfoMessage;
        await SearchAsync();
        Selected = Items.FirstOrDefault(i => i.Id == id);
        if (Selected is null) await LoadAsync(id);
        InfoMessage = info;
    });

    private static string? Empty(string s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}
