using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HardwareHub.App.Helpers;
using HardwareHub.App.Services;
using HardwareHub.Application.Catalog;
using HardwareHub.Application.Sales;
using HardwareHub.Domain.Pricing;

namespace HardwareHub.App.ViewModels;

/// <summary>Một đơn vị bán của hàng đang tra: giá bán và giá sau khuyến mãi (giá lẻ cho khách lẻ).</summary>
public sealed record PriceLookupRow(string Unit, string RegularText, string FinalText, string PromotionText, bool HasPromotion);

/// <summary>Tra cứu hàng: quét mã vạch hoặc nhập mã 6 số, xem giá bán, giá sau khuyến mãi và tồn kho.</summary>
public sealed partial class PriceLookupViewModel(IUseCases useCases) : ViewModelBase
{
    public ObservableCollection<PriceLookupRow> Rows { get; } = [];

    [ObservableProperty] public partial string Code { get; set; } = "";
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasProduct))]
    public partial ProductSearchItem? Product { get; set; }
    [ObservableProperty] public partial string StockText { get; set; } = "";

    public bool HasProduct => Product is not null;

    [RelayCommand]
    private Task LookupAsync(string? code) => RunAsync(async () =>
    {
        var text = (code ?? Code).Trim();
        Code = "";
        if (text.Length == 0) return;
        var match = await useCases.QueryAsync(new FindProductByScanQuery(text));
        if (match is null) { Product = null; Rows.Clear(); ErrorMessage = $"Không có hàng mã {text}."; return; }

        var p = match.Product;
        var prices = await useCases.QueryAsync(new GetSalePricesQuery(null, p.Units.Select(u => u.Id).ToList()));
        Rows.Clear();
        foreach (var u in p.Units.OrderBy(u => u.Factor))
        {
            if (!prices.TryGetValue(u.Id, out var sp)) { Rows.Add(new(u.Name, "chưa có giá", "", "", false)); continue; }
            var promo = sp.Source == PriceSource.Promotion;
            Rows.Add(new(u.Name, Format.Money(promo ? sp.RegularPrice : sp.Price), Format.Money(sp.Price),
                promo ? $"{sp.PromotionName} (đến hết {sp.PromotionEnds:dd/MM/yyyy})" : "không có khuyến mãi", promo));
        }
        Product = p;
        StockText = $"Tồn kho: {Format.Quantity(p.OnHand)} {p.BaseUnit}" +
                    (p.AwaitingDelivery > 0 ? $" (chờ giao {Format.Quantity(p.AwaitingDelivery)}, còn bán được {Format.Quantity(p.Available)})" : "");
    });
}
