#if DEBUG
using System.Runtime.InteropServices.WindowsRuntime;
using HardwareHub.App.Services;
using HardwareHub.App.ViewModels;
using HardwareHub.Application.Catalog;
using HardwareHub.Contracts;
using HardwareHub.Domain.Pricing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml.Media.Imaging;
using Serilog;
using Windows.Graphics.Imaging;

namespace HardwareHub.App;

/// <summary>
/// Chỉ bản Debug, chạy bằng <c>--smoke</c> trên CSDL thử: đăng nhập, bán một đơn qua máy chủ, mở lần lượt mọi màn hình
/// để bắt lỗi XAML/binding lúc chạy, chụp hình từng màn hình rồi thoát.
/// </summary>
public partial class App
{
    private const string SmokeUser = "smoke", SmokePassword = "smoke-123", SmokeCode = "SMOKE1";

    private async Task SmokeTestAsync()
    {
        try
        {
            // Bài thử có bán hàng thật: không bao giờ chạy trên CSDL đang dùng
            var database = new System.Data.Common.DbConnectionStringBuilder
                { ConnectionString = Services.GetRequiredService<IConfiguration>().GetConnectionString("HardwareHub") }["Database"] as string;
            if (string.Equals(database, "HardwareHub", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Đặt ConnectionStrings__HardwareHub trỏ tới CSDL thử cho cả API và app rồi mới chạy --smoke.");

            var api = Services.GetRequiredService<HardwareHubClient>();
            for (var i = 0; ; i++)
            {
                try { await api.IsSetupRequiredAsync(); break; }
                catch (ServerUnavailableException) when (i < 30) { await Task.Delay(1000); }
            }
            Services.GetRequiredService<UserSession>().SignIn(await api.IsSetupRequiredAsync()
                ? await api.CreateOwnerAsync(new CreateOwnerRequest(SmokeUser, "Kiểm thử", SmokePassword))
                : await api.SignInAsync(SmokeUser, SmokePassword));
            Services.GetRequiredService<SettingsService>().Apply(await api.GetStoreAsync());
            if (await api.ScanAsync(SmokeCode) is null)
                await Services.GetRequiredService<IUseCases>().SendAsync(new CreateProductCommand(SmokeCode, "Bóng đèn LED 9W", "cái", [],
                    new PriceInput[] { new("cái", PriceTier.Retail, 45_480) }, new string[] { }));

            var window = (MainWindow)_window!;
            window.ShowLogin();
            await Task.Delay(1500);
            await SaveScreenshotAsync("Login");
            window.RootFrame.Navigate(typeof(Views.ShellPage));
            await Task.Delay(2500);
            await SellOnceAsync(Services.GetRequiredService<PosViewModel>());

            var shell = (Views.ShellPage)window.RootFrame.Content;
            foreach (var tag in shell.MenuTags)
            {
                shell.Select(tag);
                await Task.Delay(1500);
                await SaveScreenshotAsync(tag);
                Log.Information("SMOKE ok {Page}", tag);
            }
            Log.Information("SMOKE done");
        }
        catch (Exception ex)
        {
            Log.Fatal(ex, "SMOKE fail");
        }
        Services.GetRequiredService<UserSession>().SignOut();
        await Log.CloseAndFlushAsync();
        Exit();
    }

    /// <summary>Quét 2 cái, sửa thành 4, treo đơn, mở lại, thanh toán tiền mặt.</summary>
    private async Task SellOnceAsync(PosViewModel pos)
    {
        await pos.SubmitScanCommand.ExecuteAsync(SmokeCode);
        pos.Scanned!.QuantityText = "2";
        await pos.SubmitQuantityCommand.ExecuteAsync(null);
        Expect(pos, pos.Total == 90_000, "quét và sửa số lượng");
        pos.Lines[0].Quantity = 4;
        await Task.Delay(1000);
        Expect(pos, pos.Total == 180_000, "sửa số lượng trong giỏ");
        await SaveScreenshotAsync("Pos-gio-hang");
        Expect(pos, (await pos.GetOpenOrdersAsync()).Count == 1, "tắt app phải bị chặn khi còn giỏ hàng");

        await pos.HoldOrderCommand.ExecuteAsync(null);
        Expect(pos, pos.Lines.Count == 0 && pos.HeldOrders.Count == 1, "treo đơn");
        await pos.ResumeOrderCommand.ExecuteAsync(pos.HeldOrders[0]);
        Expect(pos, pos.Lines.Count == 1 && pos.HeldOrders.Count == 0, "mở lại đơn treo");

        await pos.OpenPaymentCommand.ExecuteAsync(null);
        pos.PayExactCommand.Execute(null);
        await Task.Delay(500);
        await SaveScreenshotAsync("Pos-thanh-toan");
        pos.PrintAfterCheckout = false;
        await pos.CheckoutCommand.ExecuteAsync(null);
        Expect(pos, pos.LastResult is { Total: 180_000, Debt: 0 } && pos.Lines.Count == 0, "thanh toán");
        Expect(pos, (await pos.GetOpenOrdersAsync()).Count == 0, "hết đơn thì tắt app được");
    }

    private static void Expect(PosViewModel pos, bool ok, string step)
    {
        if (!ok) throw new InvalidOperationException($"Bước \"{step}\" sai. {pos.ErrorMessage}");
        Log.Information("SMOKE ok {Step}", step);
    }

    /// <summary>Lưu hình cửa sổ vào thư mục tạm HardwareHub-smoke.</summary>
    private async Task SaveScreenshotAsync(string name)
    {
        var folder = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "HardwareHub-smoke")).FullName;
        var bitmap = new RenderTargetBitmap();
        await bitmap.RenderAsync(_window!.Content);
        var pixels = (await bitmap.GetPixelsAsync()).ToArray();
        await using var file = File.Create(Path.Combine(folder, name + ".png"));
        var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, file.AsRandomAccessStream());
        encoder.SetPixelData(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Ignore, (uint)bitmap.PixelWidth, (uint)bitmap.PixelHeight, 96, 96, pixels);
        await encoder.FlushAsync();
    }
}
#endif
