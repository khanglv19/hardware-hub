using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HardwareHub.App.Services;
using HardwareHub.Application.Catalog;
using HardwareHub.Domain.Pricing;

namespace HardwareHub.App.ViewModels;

public sealed partial class BulkPriceViewModel(IUseCases useCases) : ViewModelBase
{
    public ObservableCollection<NamedItem> Categories { get; } = [];
    public ObservableCollection<NamedItem> Brands { get; } = [];
    public ObservableCollection<PriceChangePreview> Preview { get; } = [];

    [ObservableProperty] public partial NamedItem? Category { get; set; }
    [ObservableProperty] public partial NamedItem? Brand { get; set; }
    [ObservableProperty] public partial string Text { get; set; } = "";
    [ObservableProperty] public partial bool ByPercent { get; set; }
    [ObservableProperty] public partial double Value { get; set; }
    [ObservableProperty] public partial double RoundTo { get; set; } = 100;
    [ObservableProperty] public partial bool Retail { get; set; } = true;
    [ObservableProperty] public partial bool Worker { get; set; } = true;
    [ObservableProperty] public partial bool Contractor { get; set; } = true;
    [ObservableProperty] public partial bool Dealer { get; set; } = true;
    [ObservableProperty] public partial string Reason { get; set; } = "";
    [ObservableProperty] public partial string Summary { get; set; } = "";

    public string ValueHeader => ByPercent ? "Tăng/giảm bao nhiêu % (giảm thì nhập số âm)" : "Tăng/giảm bao nhiêu đồng trên mỗi đơn vị gốc (vd 200 đ/kg)";
    partial void OnByPercentChanged(bool value) => OnPropertyChanged(nameof(ValueHeader));

    [RelayCommand]
    private Task InitAsync() => RunAsync(async () =>
    {
        var (categories, brands) = await useCases.QueryAsync(new GetCatalogListsQuery());
        Categories.Clear();
        foreach (var c in categories) Categories.Add(c);
        Brands.Clear();
        foreach (var b in brands) Brands.Add(b);
    });

    public override string? UnfinishedWork =>
        Preview.Count > 0 ? "Đổi giá hàng loạt: đã xem trước nhưng chưa áp dụng" : base.UnfinishedWork;

    [RelayCommand]
    private void ClearFilter() { Category = null; Brand = null; Text = ""; }

    [RelayCommand]
    private Task PreviewAsync() => RunAsync(async () =>
    {
        var tiers = new List<PriceTier>();
        if (Retail) tiers.Add(PriceTier.Retail);
        if (Worker) tiers.Add(PriceTier.Worker);
        if (Contractor) tiers.Add(PriceTier.Contractor);
        if (Dealer) tiers.Add(PriceTier.Dealer);
        var rows = await useCases.QueryAsync(new BulkPriceChangeQuery(Category?.Id, Brand?.Id, Text, tiers,
            ByPercent ? null : (long)Value, ByPercent ? (decimal)Value : null, Math.Max(1, (long)RoundTo)));
        Preview.Clear();
        foreach (var r in rows) Preview.Add(r);
        Summary = $"{rows.Select(r => r.ProductId).Distinct().Count()} mặt hàng, {rows.Count(r => r.NewPrice != r.OldPrice)} mức giá sẽ thay đổi.";
    });

    [RelayCommand]
    private Task ApplyAsync() => RunAsync(async () =>
    {
        if (Preview.Count == 0) { ErrorMessage = "Bấm Xem trước để kiểm tra giá mới trước khi áp dụng."; return; }
        if (!await Dialogs.ConfirmAsync("Đổi giá hàng loạt", $"{Summary} Áp dụng ngay từ bây giờ?", "Áp dụng")) return;
        var count = await useCases.SendAsync(new ApplyBulkPriceChangeCommand(Preview.ToList(), Reason));
        Preview.Clear();
        InfoMessage = $"Đã đổi {count} mức giá. Lịch sử giá cũ vẫn được giữ.";
    });
}
