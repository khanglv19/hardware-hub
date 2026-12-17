using System.Globalization;

namespace HardwareHub.App.Helpers;

/// <summary>Hàm định dạng dùng trực tiếp trong x:Bind.</summary>
public static class Format
{
    private static readonly CultureInfo Vi = CultureInfo.GetCultureInfo("vi-VN");

    public static string Money(long amount) => amount.ToString("N0", Vi) + "đ";
    public static string MoneyOrBlank(long amount) => amount == 0 ? "" : Money(amount);
    public static string MoneyOrDash(long? amount) => amount is { } a ? Money(a) : "—";
    public static string Quantity(decimal value) => value.ToString("#,0.###", Vi);
    public static string Tier(HardwareHub.Domain.Pricing.PriceTier tier) => HardwareHub.App.ViewModels.TierOption.NameOf(tier);
    public static string InvoiceStatus(HardwareHub.Domain.Sales.SalesInvoiceStatus status) => status switch
    {
        HardwareHub.Domain.Sales.SalesInvoiceStatus.Completed => "Hoàn tất",
        HardwareHub.Domain.Sales.SalesInvoiceStatus.Cancelled => "Đã hủy",
        HardwareHub.Domain.Sales.SalesInvoiceStatus.OnHold => "Đang giữ",
        _ => "Nháp",
    };
    public static string RowStatus(HardwareHub.Application.DataExchange.RowStatus status) => status switch
    {
        HardwareHub.Application.DataExchange.RowStatus.Ok => "Hợp lệ",
        HardwareHub.Application.DataExchange.RowStatus.Duplicate => "Trùng",
        _ => "Lỗi",
    };
    public static bool Not(bool value) => !value;
    public static string AwaitingDelivery(decimal q) => q > 0 ? $" (chờ giao {Quantity(q)})" : "";
    public static string DeliveryStatus(HardwareHub.Domain.Sales.DeliveryStatus s) => s switch
    {
        HardwareHub.Domain.Sales.DeliveryStatus.Planned => "Đang soạn",
        HardwareHub.Domain.Sales.DeliveryStatus.Dispatched => "Đang giao",
        HardwareHub.Domain.Sales.DeliveryStatus.Delivered => "Đã giao",
        _ => "Đã hủy",
    };
    public static string QuotationCustomer(string? customer, string? contact) =>
        contact is { Length: > 0 } ? $"{customer} · {contact}" : customer ?? "";
    public static string QuotationState(HardwareHub.Application.Sales.QuotationState state, System.DateOnly validUntil, string? invoice) => state switch
    {
        HardwareHub.Application.Sales.QuotationState.Open => $"Còn hạn đến {validUntil:dd/MM}",
        HardwareHub.Application.Sales.QuotationState.Expired => $"Hết hạn {validUntil:dd/MM}",
        HardwareHub.Application.Sales.QuotationState.Converted => "Đã chuyển " + invoice,
        _ => "Đã hủy",
    };
    public static string StockCountLine(System.DateTime started, HardwareHub.Domain.Inventory.StockCountStatus status, int counted, int lines, int variances) =>
        $"{DateTime(started)} · " + status switch
        {
            HardwareHub.Domain.Inventory.StockCountStatus.Counting => $"đang đếm {counted}/{lines}",
            HardwareHub.Domain.Inventory.StockCountStatus.Approved => $"đã duyệt, {variances} mặt hàng lệch",
            _ => "đã hủy",
        };
    public static Microsoft.UI.Xaml.Visibility Visible(bool value) => value ? Microsoft.UI.Xaml.Visibility.Visible : Microsoft.UI.Xaml.Visibility.Collapsed;
    public static Microsoft.UI.Xaml.Visibility Collapsed(bool value) => Visible(!value);
    public static string RefundMethod(HardwareHub.Domain.Sales.RefundMethod method, bool supplier) => method switch
    {
        HardwareHub.Domain.Sales.RefundMethod.Cash => supplier ? "NCC trả tiền mặt" : "Hoàn tiền mặt",
        HardwareHub.Domain.Sales.RefundMethod.BankTransfer => supplier ? "NCC chuyển khoản" : "Hoàn chuyển khoản",
        _ => supplier ? "Trừ nợ NCC" : "Trừ công nợ",
    };
    public static string Percent(double value) => value.ToString("0.0%", Vi);
    public static string Day(System.DateOnly value) => value.ToString("dd/MM/yyyy", Vi);
    public static string FileSize(long bytes) => bytes >= 1_048_576 ? $"{bytes / 1_048_576.0:0.0} MB" : $"{bytes / 1024.0:0} KB";
    public static string Days(int? days) => days is { } d ? $"{d} ngày" : "—";
    public static string Date(System.DateTime? value) => value?.ToString("dd/MM/yyyy", Vi) ?? "";
    public static string DateTime(System.DateTime value) => value.ToString("dd/MM/yyyy HH:mm", Vi);

    public static bool TryParseMoney(string? text, out long amount)
    {
        var digits = new string((text ?? "").Where(char.IsDigit).ToArray());
        return long.TryParse(digits, out amount);
    }
}
