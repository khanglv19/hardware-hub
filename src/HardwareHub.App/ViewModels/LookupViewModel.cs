using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HardwareHub.App.Helpers;
using HardwareHub.Application.Catalog;
using HardwareHub.Contracts;
using HardwareHub.Domain.Pricing;

namespace HardwareHub.App.ViewModels;

/// <summary>Một hàng trong danh sách tìm được.</summary>
public sealed record LookupItem(Guid Id, string Code, string Name, string Category, string PriceText, string OnHandText)
{
    /// <summary>Lời phần mềm đọc màn hình đọc cho cả dòng.</summary>
    public override string ToString() => $"{Name}, mã {Code}, {PriceText}, {StockText}";
    public string StockText => "Tồn " + OnHandText;
}

/// <summary>Một đơn vị bán của hàng đang xem.</summary>
public sealed record LookupUnitRow(string Unit, string FactorText, string PriceText, string RegularText);

/// <summary>Một dòng thông tin của hàng đang xem: "Vị trí trong kho" - "Kệ 3".</summary>
public sealed record LookupFact(string Label, string Value);

/// <summary>
/// Tra cứu hàng: tìm theo tên, tên gọi khác, mã 6 số hoặc mã vạch, lọc theo nhóm, rồi xem mọi thông tin của món đang chọn.
/// Chỉ để xem, không đưa hàng vào giỏ. Giá vốn không có ở đây vì máy chủ không gửi xuống quầy.
/// </summary>
public sealed partial class LookupViewModel(HardwareHubClient api) : ViewModelBase
{
    private const int PageSize = 50;
    private const int FullPageSize = 200; // máy chủ cho tối đa 200 hàng mỗi lần
    private static readonly NamedItem AllCategories = new(Guid.Empty, "Tất cả nhóm hàng");

    // Mỗi lần tìm lấy một số mới; kết quả về mà số đã cũ thì bỏ, vì người dùng đã gõ tiếp
    private int _search;
    /// <summary>Đang tự thay ô tìm hoặc danh sách, không phải người dùng gõ hay chọn.</summary>
    private bool _loading;
    private (string Text, Guid? Category) _shown = ("", null);

    public ObservableCollection<LookupItem> Items { get; } = [];
    public ObservableCollection<NamedItem> Categories { get; } = [AllCategories];
    public ObservableCollection<LookupUnitRow> Units { get; } = [];
    public ObservableCollection<LookupFact> Facts { get; } = [];

    [ObservableProperty] public partial string SearchText { get; set; } = "";
    [ObservableProperty] public partial NamedItem? Category { get; set; } = AllCategories;
    [ObservableProperty] public partial LookupItem? Selected { get; set; }
    [ObservableProperty] public partial bool HasMore { get; set; }
    /// <summary>Đang sổ bảng toàn bộ hàng ra hết màn hình, thay cho danh sách ngắn và khung thông tin.</summary>
    [ObservableProperty] public partial bool ShowingAll { get; set; }
    [ObservableProperty] public partial string CountText { get; set; } = "";
    /// <summary>Lời nhắn khi danh sách trống.</summary>
    [ObservableProperty] public partial string? EmptyText { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasInfo), nameof(HasManyUnits), nameof(IsDiscontinued))]
    public partial ProductInfoDto? Info { get; set; }
    [ObservableProperty] public partial string PriceText { get; set; } = "";
    [ObservableProperty] public partial string PriceNote { get; set; } = "";
    [ObservableProperty] public partial string? PromotionText { get; set; }
    [ObservableProperty] public partial string StockText { get; set; } = "";
    [ObservableProperty] public partial string StockNote { get; set; } = "";

    public bool HasInfo => Info is not null;
    public bool HasManyUnits => Info is { Units.Count: > 1 };
    public bool IsDiscontinued => Info is { IsDiscontinued: true };

    partial void OnSearchTextChanged(string value) { if (!_loading) _ = SearchSoonAsync(); }
    partial void OnCategoryChanged(NamedItem? value) { if (!_loading) _ = SearchAsync(openFirst: false); }

    partial void OnShowingAllChanged(bool value)
    {
        if (!value) return;
        _loading = true;
        SearchText = "";
        Category = AllCategories;
        _loading = false;
        _ = SearchAsync(openFirst: false);
    }

    partial void OnSelectedChanged(LookupItem? value)
    {
        if (value is not null) _ = RunAsync(() => ShowAsync(value.Id));
        else if (!_loading) Info = null;
    }

    /// <summary>Chọn một món trong bảng toàn bộ hàng: thu bảng lại để xem thông tin của món đó.</summary>
    public void Open(LookupItem item)
    {
        Selected = item;
        ShowingAll = false;
    }

    /// <summary>Mở màn hình: hiện sẵn danh sách hàng để lướt xem khi chưa biết tìm gì.</summary>
    public async Task LoadAsync()
    {
        await RunAsync(async () =>
        {
            var categories = await api.GetCategoriesAsync();
            foreach (var c in categories) Categories.Add(c);
        });
        if (ErrorMessage is null) await SearchAsync(openFirst: false);
    }

    /// <summary>Đang gõ thì chờ một nhịp rồi mới tìm, để không hỏi máy chủ theo từng chữ.</summary>
    private async Task SearchSoonAsync()
    {
        var search = ++_search;
        await Task.Delay(250);
        if (search == _search) await SearchAsync(openFirst: false);
    }

    /// <summary>Enter, máy quét hoặc camera: tìm ngay và mở món đầu tiên.</summary>
    [RelayCommand]
    private Task SubmitAsync(string? text)
    {
        if (text is not null)
        {
            _loading = true;
            SearchText = text;
            _loading = false;
        }
        return SearchAsync(openFirst: SearchText.Trim().Length > 0);
    }

    private Task SearchAsync(bool openFirst) => RunAsync(async () =>
    {
        var search = ++_search;
        var text = SearchText.Trim();
        var category = Category is { } c && c.Id != Guid.Empty ? c.Id : (Guid?)null;
        var pageSize = ShowingAll ? FullPageSize : PageSize;
        var found = await api.LookupProductsAsync(text, category, take: pageSize);
        if (search != _search) return;

        var keep = Selected?.Id;
        _shown = (text, category);
        _loading = true;
        Selected = null;
        Items.Clear();
        foreach (var p in found) Items.Add(ToItem(p));
        _loading = false;
        HasMore = found.Count == pageSize;
        CountText = "";
        EmptyText = found.Count > 0 ? null
            : category is not null ? $"Không có hàng nào khớp trong nhóm này. Chọn \"{AllCategories.Name}\" để tìm hết."
            : text.Length > 0 ? $"Không có hàng nào khớp \"{text}\". Thử gõ ít chữ hơn, không cần dấu."
            : "Chưa có mặt hàng nào.";

        // Đúng mã, hoặc chỉ còn một món, thì mở luôn; không thì giữ món đang xem nếu vẫn còn trong danh sách
        Selected = Items.FirstOrDefault(i => string.Equals(i.Code, text, StringComparison.OrdinalIgnoreCase))
            ?? (Items.Count == 1 || openFirst ? Items.FirstOrDefault() : null)
            ?? Items.FirstOrDefault(i => i.Id == keep);
        if (Selected is null) Info = null;
        if (openFirst && Selected is not null) ShowingAll = false;

        // Bảng toàn bộ hàng: tải tiếp cho tới hết. Gõ tìm tiếp hoặc thu bảng lại thì dừng.
        while (ShowingAll && HasMore)
        {
            var more = await api.LookupProductsAsync(text, category, Items.Count, FullPageSize);
            if (search != _search) return;
            foreach (var p in more) Items.Add(ToItem(p));
            HasMore = more.Count == FullPageSize;
        }
        CountText = $"{Format.Quantity(Items.Count)} mặt hàng.";
    });

    [RelayCommand]
    private Task LoadMoreAsync() => RunAsync(async () =>
    {
        var search = _search;
        var found = await api.LookupProductsAsync(_shown.Text, _shown.Category, Items.Count, PageSize);
        if (search != _search) return;
        foreach (var p in found) Items.Add(ToItem(p));
        HasMore = found.Count == PageSize;
    });

    private static LookupItem ToItem(ProductPrices match)
    {
        var p = match.Product;
        var unit = p.Units.FirstOrDefault(u => match.Prices.ContainsKey(u.Id));
        return new(p.Id, p.Code, p.Name, p.Category ?? "",
            unit is null ? "chưa có giá" : $"{Format.Money(match.Prices[unit.Id].Price)}/{unit.Name}",
            $"{Format.Quantity(p.OnHand)} {p.BaseUnit}" + (p.IsDiscontinued ? " · Ngừng bán" : ""));
    }

    private async Task ShowAsync(Guid id)
    {
        var p = await api.GetProductInfoAsync(id);
        if (Selected?.Id != id) return; // đã chọn món khác trong lúc chờ

        Units.Clear();
        foreach (var u in p.Units)
            Units.Add(new(u.Name, u.IsBase ? "" : $"= {Format.Quantity(u.Factor)} {p.BaseUnit}",
                u.Price is { } price ? Format.Money(price.Price) : "chưa có giá",
                u.Price is { Source: PriceSource.Promotion } promo ? $"giá thường {Format.Money(promo.RegularPrice)}" : ""));

        var main = p.Units.FirstOrDefault(u => u.Price is not null);
        PriceText = main is null ? "Chưa có" : Format.Money(main.Price!.Price);
        PriceNote = main is null ? "chưa đặt giá bán" : $"mỗi {main.Name}";
        PromotionText = main?.Price is { Source: PriceSource.Promotion } sale
            ? $"Đang khuyến mãi \"{sale.PromotionName}\" đến hết {sale.PromotionEnds:dd/MM/yyyy}, giá thường {Format.Money(sale.RegularPrice)}." : null;
        StockText = Format.Quantity(p.OnHand);
        StockNote = p.BaseUnit + (p.OnHand <= 0 ? ", hết hàng" : p.OnHand <= p.MinStock ? ", sắp hết" : "");

        Facts.Clear();
        Add("Mã vạch", string.Join(", ", p.Barcodes));
        Add("Tên gọi khác", p.Aliases);
        Add("Nhóm hàng", p.Category);
        Add("Thương hiệu", p.Brand);
        Add("Quy cách", p.Specification);
        Add("Vị trí trong kho", p.Location);
        Add("Tồn tối thiểu", p.MinStock > 0 ? $"{Format.Quantity(p.MinStock)} {p.BaseUnit}" : null);
        Add("Cách bán", (p.SoldByWeight, p.AllowCutting) switch
        {
            (true, true) => "Bán theo cân, cho cắt lẻ",
            (true, false) => "Bán theo cân",
            (false, true) => "Cho cắt lẻ",
            _ => "Bán nguyên theo đơn vị",
        });
        Info = p;

        void Add(string label, string? value) => Facts.Add(new(label, string.IsNullOrWhiteSpace(value) ? "chưa ghi" : value));
    }
}
