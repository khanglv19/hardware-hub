using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HardwareHub.App.Helpers;
using HardwareHub.App.Services;
using HardwareHub.Application.DataExchange;
using HardwareHub.Application.Reports;
using HardwareHub.Domain.Debts;

namespace HardwareHub.App.ViewModels;

public sealed record Tile(string Title, string Value, string? Note = null);

public sealed partial class ReportsViewModel(IUseCases useCases, FileService files) : ViewModelBase
{
    public ObservableCollection<Tile> Tiles { get; } = [];
    public ObservableCollection<SalesDayRow> Days { get; } = [];
    public ObservableCollection<ProductSalesRow> Products { get; } = [];
    public ObservableCollection<StockRow> Stock { get; } = [];
    public ObservableCollection<DebtAgingRow> Aging { get; } = [];

    [ObservableProperty] public partial DateTimeOffset From { get; set; } = new(new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1));
    [ObservableProperty] public partial DateTimeOffset To { get; set; } = new(DateTime.Today);
    [ObservableProperty] public partial string SalesSummary { get; set; } = "";
    [ObservableProperty] public partial string StockSearch { get; set; } = "";
    [ObservableProperty] public partial bool OnlyLowStock { get; set; } // mặc định xem tồn của mọi mặt hàng
    [ObservableProperty] public partial string StockSummary { get; set; } = "";
    [ObservableProperty] public partial bool AgingSuppliers { get; set; }
    [ObservableProperty] public partial string AgingSummary { get; set; } = "";

    partial void OnOnlyLowStockChanged(bool value) => LoadStockCommand.Execute(null);
    partial void OnAgingSuppliersChanged(bool value) => LoadAgingCommand.Execute(null);

    [RelayCommand]
    private Task LoadAllAsync() => RunAsync(async () =>
    {
        await DashboardAsync();
        await SalesAsync();
        await StockAsync();
        await AgingAsync();
    });

    private async Task DashboardAsync()
    {
        var d = await useCases.QueryAsync(new DashboardQuery());
        Tiles.Clear();
        Tiles.Add(new("Doanh thu hôm nay", Format.Money(d.TodayRevenue), $"{d.TodayInvoices} hóa đơn"));
        if (d.IncludesCost) Tiles.Add(new("Lãi gộp hôm nay", Format.Money(d.TodayGrossProfit)));
        Tiles.Add(new("Doanh thu tháng này", Format.Money(d.MonthRevenue), d.IncludesCost ? "lãi gộp " + Format.Money(d.MonthGrossProfit) : null));
        Tiles.Add(new("Khách đang nợ", Format.Money(d.Receivables), d.OverdueReceivables > 0 ? "quá hạn " + Format.Money(d.OverdueReceivables) : "không có nợ quá hạn"));
        Tiles.Add(new("Nợ nhà cung cấp", Format.Money(d.Payables)));
        Tiles.Add(new("Hàng sắp hết", d.LowStockCount.ToString(), d.NegativeStockCount > 0 ? $"{d.NegativeStockCount} mặt hàng tồn âm, cần nhập bù" : null));
        if (d.IncludesCost) Tiles.Add(new("Giá trị tồn kho", Format.Money(d.StockValue)));
    }

    [RelayCommand]
    private Task LoadSalesAsync() => RunAsync(SalesAsync);

    private async Task SalesAsync()
    {
        var r = await useCases.QueryAsync(new SalesReportQuery(DateOnly.FromDateTime(From.Date), DateOnly.FromDateTime(To.Date)));
        Days.Clear();
        foreach (var d in r.Days) Days.Add(d);
        Products.Clear();
        foreach (var p in r.Products.Take(200)) Products.Add(p);
        SalesSummary = $"Doanh thu {Format.Money(r.Revenue)} · {r.Days.Sum(d => d.Invoices)} hóa đơn"
            + (r.IncludesCost ? $" · giá vốn {Format.Money(r.Cost)} · lãi gộp {Format.Money(r.GrossProfit)} ({Format.Percent(r.Margin)})" : "")
            + $" · chi vặt {Format.Money(r.CashExpenses)}" + (r.CancelledInvoices > 0 ? $" · {r.CancelledInvoices} hóa đơn hủy" : "");
    }

    [RelayCommand]
    private Task LoadStockAsync() => RunAsync(StockAsync);

    private async Task StockAsync()
    {
        var rows = await useCases.QueryAsync(new StockReportQuery(StockSearch, null, OnlyLowStock));
        Stock.Clear();
        foreach (var s in rows) Stock.Add(s);
        StockSummary = $"{rows.Count} mặt hàng" + (rows.Any(r => r.Value > 0) ? $" · giá trị {Format.Money(rows.Sum(r => r.Value))}" : "");
    }

    [RelayCommand]
    private Task LoadAgingAsync() => RunAsync(AgingAsync);

    private async Task AgingAsync()
    {
        var rows = await useCases.QueryAsync(new DebtAgingQuery(AgingSuppliers ? PartyType.Supplier : PartyType.Customer));
        Aging.Clear();
        foreach (var a in rows) Aging.Add(a);
        AgingSummary = $"{rows.Count} {(AgingSuppliers ? "nhà cung cấp" : "khách")} · tổng {Format.Money(rows.Sum(r => r.Total))} · trên 90 ngày {Format.Money(rows.Sum(r => r.Over90))}";
    }

    [RelayCommand]
    private Task ExportSalesAsync() => RunAsync(async () =>
        files.SaveAndOpen(await useCases.QueryAsync(new ExportQuery(ExportKind.SalesReport, DateOnly.FromDateTime(From.Date), DateOnly.FromDateTime(To.Date)))));

    [RelayCommand]
    private Task ExportStockAsync() => RunAsync(async () => files.SaveAndOpen(await useCases.QueryAsync(new ExportQuery(ExportKind.Stock))));

    [RelayCommand]
    private Task ExportAgingAsync() => RunAsync(async () =>
        files.SaveAndOpen(await useCases.QueryAsync(new ExportQuery(AgingSuppliers ? ExportKind.Payables : ExportKind.Receivables))));
}
