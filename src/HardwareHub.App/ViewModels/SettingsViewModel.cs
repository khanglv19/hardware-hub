using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HardwareHub.App.Services;
using HardwareHub.Application.Documents;
using HardwareHub.Contracts;

namespace HardwareHub.App.ViewModels;

/// <summary>Máy in của máy này và đổi mật khẩu của mình. Cài đặt cửa hàng, sao lưu, người dùng nằm trên web quản trị.</summary>
public sealed partial class SettingsViewModel(HardwareHubClient api, SettingsService settings) : ViewModelBase
{
    private const string DefaultPrinter = "(máy in mặc định)";

    public string[] Printers { get; } = [DefaultPrinter, .. PrintService.InstalledPrinters()];

    [ObservableProperty] public partial string ReceiptPrinter { get; set; } = settings.Printing.ReceiptPrinter ?? DefaultPrinter;
    [ObservableProperty] public partial string DocumentPrinter { get; set; } = settings.Printing.DocumentPrinter ?? DefaultPrinter;
    [ObservableProperty] public partial bool DefaultA5 { get; set; } = settings.Printing.DefaultInvoicePaper == PaperSize.A5;

    [ObservableProperty] public partial string CurrentPassword { get; set; } = "";
    [ObservableProperty] public partial string NewPassword { get; set; } = "";

    protected override string ScreenName => "Cài đặt";
    protected override string? FormState => State(ReceiptPrinter, DocumentPrinter, DefaultA5, CurrentPassword, NewPassword);

    [RelayCommand]
    private Task SavePrintersAsync() => RunAsync(() =>
    {
        var p = settings.Printing;
        p.ReceiptPrinter = Chosen(ReceiptPrinter);
        p.DocumentPrinter = Chosen(DocumentPrinter);
        p.DefaultInvoicePaper = DefaultA5 ? PaperSize.A5 : PaperSize.K80;
        settings.SavePrinting();
        MarkClean();
        InfoMessage = "Đã lưu máy in.";
        return Task.CompletedTask;
    });

    [RelayCommand]
    private Task ChangePasswordAsync() => RunAsync(async () =>
    {
        await api.ChangePasswordAsync(CurrentPassword, NewPassword);
        CurrentPassword = NewPassword = "";
        InfoMessage = "Đã đổi mật khẩu.";
    });

    private static string? Chosen(string? printer) => printer is null or DefaultPrinter ? null : printer;
}
