using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HardwareHub.App.Helpers;
using HardwareHub.App.Services;
using HardwareHub.Application.Catalog;
using HardwareHub.Application.Pricing;
using HardwareHub.Domain.Pricing;

namespace HardwareHub.App.ViewModels;

/// <summary>Chương trình khuyến mãi: chọn mặt hàng, khoảng ngày, mức giảm (% hoặc đ/đơn vị gốc).</summary>
public sealed partial class PromotionsViewModel(IUseCases useCases) : ViewModelBase
{
    public ObservableCollection<PromotionDto> Promotions { get; } = [];
    public ObservableCollection<PromotionProductDto> Products { get; } = [];
    public ObservableCollection<ProductSearchItem> ProductSuggestions { get; } = [];
    public ObservableCollection<NamedItem> Categories { get; } = [];
    public string[] KindNames { get; } = ["Giảm theo %", "Giảm số tiền mỗi đơn vị gốc (đ/kg, đ/cái...)"];

    private Guid? _editingId;
    [ObservableProperty] public partial PromotionDto? Selected { get; set; }
    [ObservableProperty] public partial string Name { get; set; } = "";
    [ObservableProperty] public partial DateTimeOffset? StartDate { get; set; } = DateTimeOffset.Now.Date;
    [ObservableProperty] public partial DateTimeOffset? EndDate { get; set; } = DateTimeOffset.Now.Date.AddDays(7);
    [ObservableProperty] public partial int KindIndex { get; set; }
    [ObservableProperty] public partial double Value { get; set; } = double.NaN;
    [ObservableProperty] public partial bool IsActive { get; set; } = true;
    [ObservableProperty] public partial string ProductSearchText { get; set; } = "";
    [ObservableProperty] public partial NamedItem? SelectedCategory { get; set; }
    [ObservableProperty] public partial string EditorTitle { get; set; } = "Chương trình mới";

    public string ValueHeader => KindIndex == 0 ? "Giảm (%)" : "Giảm (đồng mỗi đơn vị gốc)";
    partial void OnKindIndexChanged(int value) => OnPropertyChanged(nameof(ValueHeader));

    partial void OnSelectedChanged(PromotionDto? value)
    {
        if (value is null) return;
        _editingId = value.Id;
        EditorTitle = "Sửa chương trình";
        Name = value.Name;
        StartDate = value.StartDate.ToDateTime(TimeOnly.MinValue);
        EndDate = value.EndDate.ToDateTime(TimeOnly.MinValue);
        KindIndex = value.Kind == PromotionKind.Percent ? 0 : 1;
        Value = (double)value.Value;
        IsActive = value.IsActive;
        Products.Clear();
        foreach (var p in value.Products) Products.Add(p);
        MarkClean();
    }

    protected override string ScreenName => "Khuyến mãi";
    protected override string? FormState => State(Name, StartDate?.Date, EndDate?.Date, KindIndex, Value, IsActive, Products.Select(p => p.ProductId));

    public async Task SuggestProductsAsync(string text)
    {
        ProductSuggestions.Clear();
        if (string.IsNullOrWhiteSpace(text)) return;
        foreach (var i in await useCases.QueryAsync(new SearchProductsQuery(text, Take: 15))) ProductSuggestions.Add(i);
    }

    [RelayCommand]
    private Task LoadAsync() => RunAsync(async () =>
    {
        var list = await useCases.QueryAsync(new ListPromotionsQuery());
        Promotions.Clear();
        foreach (var p in list) Promotions.Add(p);
        if (Categories.Count == 0)
        {
            var (cats, _) = await useCases.QueryAsync(new GetCatalogListsQuery());
            foreach (var c in cats) Categories.Add(c);
        }
    });

    public void AddProduct(ProductSearchItem item)
    {
        if (Products.All(p => p.ProductId != item.Id)) Products.Add(new PromotionProductDto(item.Id, item.Code, item.Name));
        ProductSearchText = "";
    }

    [RelayCommand]
    private void RemoveProduct(PromotionProductDto product) => Products.Remove(product);

    [RelayCommand]
    private Task AddCategoryAsync() => RunAsync(async () =>
    {
        if (SelectedCategory is null) { ErrorMessage = "Chọn nhóm hàng trước."; return; }
        var items = await useCases.QueryAsync(new GetCategoryProductsQuery(SelectedCategory.Id));
        foreach (var p in items.Where(p => Products.All(x => x.ProductId != p.ProductId))) Products.Add(p);
        InfoMessage = $"Đã thêm {items.Count} mặt hàng của nhóm {SelectedCategory.Name}.";
    });

    [RelayCommand]
    private void New()
    {
        _editingId = null;
        Selected = null;
        EditorTitle = "Chương trình mới";
        Name = "";
        StartDate = DateTimeOffset.Now.Date;
        EndDate = DateTimeOffset.Now.Date.AddDays(7);
        KindIndex = 0;
        Value = double.NaN;
        IsActive = true;
        Products.Clear();
        ErrorMessage = InfoMessage = null;
        MarkClean();
    }

    [RelayCommand]
    private Task SaveAsync() => RunAsync(async () =>
    {
        if (StartDate is not { } start || EndDate is not { } end) { ErrorMessage = "Chọn ngày bắt đầu và ngày kết thúc."; return; }
        if (double.IsNaN(Value)) { ErrorMessage = "Nhập mức giảm."; return; }
        var id = await useCases.SendAsync(new SavePromotionCommand(_editingId, Name, DateOnly.FromDateTime(start.Date), DateOnly.FromDateTime(end.Date),
            KindIndex == 0 ? PromotionKind.Percent : PromotionKind.AmountPerBaseUnit, (decimal)Value, IsActive,
            Products.Select(p => p.ProductId).ToList()));
        _editingId = id;
        var name = Name;
        await LoadAsync();
        Selected = Promotions.FirstOrDefault(p => p.Id == id);
        MarkClean();
        InfoMessage = $"Đã lưu chương trình {name}.";
    });
}
