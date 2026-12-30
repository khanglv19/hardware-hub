#if DEBUG
using System.Net.Http.Json;
using System.Runtime.InteropServices.WindowsRuntime;
using HardwareHub.App.Helpers;
using HardwareHub.App.Services;
using HardwareHub.App.ViewModels;
using HardwareHub.Application.Catalog;
using HardwareHub.Application.Sales;
using HardwareHub.Contracts;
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
            // Bài thử có bán hàng thật: không bao giờ chạy với máy chủ đang dùng (cổng mặc định)
            var server = new Uri(Services.GetRequiredService<IConfiguration>()["Api:BaseUrl"]!);
            if (server.Port == 5180)
                throw new InvalidOperationException("Mở API trên CSDL thử ở cổng khác 5180, đặt Api__BaseUrl trỏ tới đó rồi mới chạy --smoke.");

            var api = Services.GetRequiredService<HardwareHubClient>();
            for (var i = 0; ; i++)
            {
                try { await api.IsSetupRequiredAsync(); break; }
                catch (ServerUnavailableException) when (i < 30) { await Task.Delay(1000); }
            }
            var status = Services.GetRequiredService<StatusBarViewModel>();
            // Thanh trạng thái tự hỏi máy chủ và máy in từ lúc cửa sổ mở, chỉ cần đợi có câu trả lời
            for (var i = 0; i < 40 && (status.ServerAnswers is null || status.PrinterText.Length == 0); i++) await Task.Delay(500);
            Check(status is { UserText: "Chưa đăng nhập", ServerOk: true } && status.PrinterText.StartsWith("Máy in: ") && status.TimeText.Length == 5
                && status.DateText.EndsWith(DateTime.Now.ToString("dd/MM/yyyy", System.Globalization.CultureInfo.InvariantCulture)), "thanh trạng thái khi chưa đăng nhập");
            Services.GetRequiredService<UserSession>().SignIn(await api.IsSetupRequiredAsync()
                ? await api.CreateOwnerAsync(new CreateOwnerRequest(SmokeUser, "Kiểm thử", SmokePassword))
                : await api.SignInAsync(SmokeUser, SmokePassword));
            Services.GetRequiredService<SettingsService>().Apply(await api.GetStoreAsync());
            if (await api.ScanAsync(SmokeCode) is null) await CreateProductAsync(server);

            var window = (MainWindow)_window!;
            Check(window.IsFullScreen, "app mở toàn màn hình");
            window.SetFullScreen(false);
            Check(!window.IsFullScreen, "thu lại thành cửa sổ");
            window.SetFullScreen(true);
            window.ShowLogin();
            await Task.Delay(1500);
            await SaveScreenshotAsync("Login");
            ((Views.LoginPage)window.RootFrame.Content).ShowKeyboard(true);
            await Task.Delay(500);
            await SaveScreenshotAsync("Login-ban-phim");
            ((Views.LoginPage)window.RootFrame.Content).ShowKeyboard(false);
            window.RootFrame.Navigate(typeof(Views.ShellPage));
            await Task.Delay(2500);
            Check(Microsoft.UI.Xaml.Input.FocusManager.GetFocusedElement(window.RootFrame.XamlRoot) is Microsoft.UI.Xaml.Controls.TextBox { Name: "ScanBox" }, "vào bán hàng là quét được ngay");
            CheckReturnLines();
            await SellOnceAsync(Services.GetRequiredService<PosViewModel>());

            Check(status.UserText != "Chưa đăng nhập", "thanh trạng thái hiện tên tài khoản");

            var shell = (Views.ShellPage)window.RootFrame.Content;
            foreach (var tag in shell.MenuTags)
            {
                shell.Select(tag);
                await Task.Delay(1500);
                if (shell.CurrentPage is Views.LookupPage lookup) await CheckLookupAsync(lookup.ViewModel);
                if (shell.CurrentPage is Views.CloseOutPage closeOut) await CheckExpensesAsync(closeOut.ViewModel);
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

    /// <summary>Tạo mặt hàng bằng lệnh của web quản trị, vì app ở quầy không có việc này.</summary>
    private static async Task CreateProductAsync(Uri server)
    {
        using var web = new HttpClient { BaseAddress = server };
        using var session = await web.PostAsJsonAsync("api/v1/session", new { username = SmokeUser, password = SmokePassword });
        session.EnsureSuccessStatusCode();
        var token = (await session.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>()).GetProperty("token").GetString();
        web.DefaultRequestHeaders.Authorization = new("Bearer", token);
        using var created = await web.PostAsJsonAsync("api/v1/products", new
        {
            code = SmokeCode, name = "Bóng đèn LED 9W", baseUnit = "cái", units = Array.Empty<object>(), barcodes = Array.Empty<string>(),
            prices = new[] { new { unitName = "cái", tier = "Retail", price = 45_030 } },
        });
        created.EnsureSuccessStatusCode();
    }

    /// <summary>Quét 2 cái, sửa thành 4, quét lại rồi bỏ, treo đơn, mở lại, thanh toán tiền mặt.</summary>
    private async Task SellOnceAsync(PosViewModel pos)
    {
        await pos.SubmitScanCommand.ExecuteAsync(SmokeCode);
        Expect(pos, pos.Lines.Count == 0 && pos.HasScanned && pos.CartLineCount == 1 && pos is { Subtotal: 0, Total: 0 }, "hàng vừa quét chờ ở khung dưới");
        await SaveScreenshotAsync("Pos-vua-quet");
        pos.Scanned!.QuantityText = "2";
        await pos.SubmitQuantityCommand.ExecuteAsync(null);
        Expect(pos, pos.Total == 90_000 && !pos.HasScanned && pos.Lines is [{ Quantity: 2 }], "Enter thì hàng lên danh sách");
        pos.Lines[0].Quantity = 4;
        await Task.Delay(1000);
        Expect(pos, pos.Total == 180_000, "sửa số lượng trong giỏ");

        await pos.SubmitScanCommand.ExecuteAsync(SmokeCode);
        Expect(pos, pos is { Subtotal: 180_000, Total: 180_000 } && pos.Lines is [{ Quantity: 4, AmountText: var amount }] && amount == Format.Money(180_000), "quét lại hàng đã có trong danh sách");
        await SaveScreenshotAsync("Pos-gio-hang");
        pos.Lines[0].Quantity = 3;
        await Task.Delay(1000);
        Expect(pos, pos.Total == 135_000 && pos.HasScanned && pos.Lines is [{ Quantity: 3 }], "sửa danh sách khi còn hàng chờ");
        pos.Scanned!.QuantityText = SmokeCode; // máy quét gõ mã vào ô số lượng
        await pos.SubmitQuantityCommand.ExecuteAsync(null);
        Expect(pos, pos.Total == 180_000 && pos.HasScanned && pos.Lines is [{ Quantity: 4 }], "quét tiếp thì hàng chờ lên danh sách");
        await pos.RemoveLineCommand.ExecuteAsync(pos.Lines[0]);
        Expect(pos, pos.Total == 0 && pos.HasScanned && pos.Lines.Count == 0, "xóa dòng khi còn hàng chờ");
        await pos.DiscardScannedCommand.ExecuteAsync(null);
        Expect(pos, pos.Total == 0 && !pos.HasScanned && pos.CartLineCount == 0, "bỏ hàng vừa quét");
        pos.ProductSearchText = "4*" + SmokeCode;
        await pos.SubmitProductSearchCommand.ExecuteAsync(null);
        Expect(pos, pos.Total == 0 && pos.Lines.Count == 0 && pos.Scanned?.QuantityText == "4", "tìm theo tên cũng chờ ở khung dưới");
        Expect(pos, (await pos.GetOpenOrdersAsync()).Count == 1, "tắt app phải bị chặn khi còn giỏ hàng");

        await pos.HoldOrderCommand.ExecuteAsync(null);
        Expect(pos, pos.Lines.Count == 0 && pos.HeldOrders is [{ ShortNumber.Length: 4 } held] && held.Label.StartsWith(held.ShortNumber + " · "), "treo đơn");
        await pos.ResumeOrderCommand.ExecuteAsync(pos.HeldOrders[0]);
        Expect(pos, pos.Lines.Count == 1 && pos.HeldOrders.Count == 0 && pos.Total == 180_000, "mở lại đơn treo");

        await pos.OpenPaymentCommand.ExecuteAsync(null);
        pos.PayExactCommand.Execute(null);
        await Task.Delay(500);
        await SaveScreenshotAsync("Pos-thanh-toan");
        pos.PrintAfterCheckout = false;
        await pos.CheckoutCommand.ExecuteAsync(null);
        Expect(pos, pos.LastResult is { Total: 180_000, Debt: 0 } && pos.Lines.Count == 0, "thanh toán");
        Expect(pos, (await pos.GetOpenOrdersAsync()).Count == 0, "hết đơn thì tắt app được");
    }

    /// <summary>Không nhớ mã thì gõ một phần tên, không dấu, là ra mã và thông tin hàng.</summary>
    private async Task CheckLookupAsync(LookupViewModel lookup)
    {
        Check(lookup.Items.Count > 0, "tra cứu hiện sẵn danh sách hàng");
        lookup.SearchText = "khong co mon nay";
        await Task.Delay(1000);
        Check(lookup is { Items.Count: 0, HasInfo: false, EmptyText: not null }, "gõ tên không có thì báo không tìm thấy");
        lookup.ShowingAll = true;
        await Task.Delay(2000);
        Check(lookup is { SearchText: "", HasMore: false, CountText: var count } && count == $"{Format.Quantity(lookup.Items.Count)} mặt hàng." && lookup.Items.Any(i => i.Code == SmokeCode),
            "sổ ra bảng toàn bộ hàng");
        await SaveScreenshotAsync("Tra-cuu-toan-bo-hang");
        lookup.Open(lookup.Items[0]);
        await Task.Delay(1000);
        Check(!lookup.ShowingAll && lookup.Info?.Code == lookup.Items[0].Code, "chọn một món trong bảng thì thu lại và hiện thông tin");
        await lookup.SubmitCommand.ExecuteAsync("bong den 9w");
        await Task.Delay(1000);
        Check(lookup.Info is { Code: SmokeCode } && lookup is { PriceText: "45.000đ", Selected: not null } && lookup.Facts.Count > 0, "tìm theo tên ra mã và thông tin hàng");
    }

    /// <summary>Đang đếm tiền thì nhớ ra khoản chi: ghi, hủy khoản gõ nhầm, quay lại đếm tiếp mà số tờ còn nguyên.</summary>
    private async Task CheckExpensesAsync(CloseOutViewModel closeOut)
    {
        closeOut.Rows[0].CountText = "3";
        var expenses = closeOut.Expenses;
        await closeOut.OpenExpensesCommand.ExecuteAsync(null);
        Check(closeOut.IsExpenseMode && expenses is { ErrorMessage: null, UnfinishedWork: null }, "mở chi vặt");
        await expenses.RecordCommand.ExecuteAsync(null);
        Check(expenses is { Items.Count: 0, ErrorMessage: not null }, "chi vặt thiếu số tiền và nội dung thì không ghi");
        foreach (var key in new[] { "5", "00", "00", "00", "back" }) expenses.TypeAmount(key);
        expenses.Note = "Tiền xăng";
        Check(expenses is { AmountText: "500.000", UnfinishedWork: not null }, "phím số tách hàng nghìn, khoản chi chưa ghi thì chưa cho đăng xuất");
        await expenses.RecordCommand.ExecuteAsync(null);
        expenses.TypeAmount("30");
        expenses.TypeAmount("00");
        expenses.TypeAmount("0");
        expenses.Note = "Ăn uống";
        await expenses.RecordCommand.ExecuteAsync(null);
        Check(expenses is { AmountText: "", Note: "", TotalText: "530.000đ", Items: [{ Note: "Ăn uống" }, { Note: "Tiền xăng" }] }, "ghi hai khoản chi");
        await expenses.CancelAsync(expenses.Items[1], "Gõ dư một số 0");
        Check(expenses is { ErrorMessage: null, TotalText: "30.000đ", Items: [_, { CancelReason: "Gõ dư một số 0" }] }, "hủy khoản ghi nhầm");
        await Task.Delay(500);
        await SaveScreenshotAsync("Chi-vat");
        await expenses.CloseCommand.ExecuteAsync(null);
        Check(!closeOut.IsExpenseMode && closeOut.CountedTotal == 1_500_000, "về kết toán vẫn còn số tờ đã đếm");
        closeOut.Rows[0].CountText = "";
        await Task.Delay(500);
    }

    /// <summary>Phiếu trả hàng: xóa trống ô số không làm sập app, đổi đơn vị thì đổi giá theo.</summary>
    private static void CheckReturnLines()
    {
        var sold = new ReturnLineViewModel(new ReturnableLineDto(Guid.NewGuid(), Guid.NewGuid(), "Hàng thử", "cái", 5, 0, 5, 45_000), () => { }) { Quantity = 2, Damaged = 1 };
        sold.Quantity = double.NaN;
        Check(sold is { Quantity: 0, Damaged: 0, Amount: 0 }, "xóa trống số lượng trả");

        var piece = new ProductUnitDto(Guid.NewGuid(), "cái", 1, true, 45_480) { CounterPrice = 45_500 };
        var box = new ProductUnitDto(Guid.NewGuid(), "thùng", 10, false, 400_300) { CounterPrice = 400_000 };
        var free = new FreeReturnLineViewModel(new ProductSearchItem(Guid.NewGuid(), "T1", "Hàng thử", "cái", 0, false, new[] { piece, box }), () => { });
        Check(free.UnitPrice == 45_500, "trả không hóa đơn lấy đúng giá quầy");
        free.SelectedUnit = box;
        Check(free.Amount == 400_000, "đổi đơn vị trả thì đổi giá");
        free.Quantity = double.NaN;
        Check(free.Amount == 0, "xóa trống số lượng trả không hóa đơn");
    }

    private static void Check(bool ok, string step)
    {
        if (!ok) throw new InvalidOperationException($"Bước \"{step}\" sai.");
        Log.Information("SMOKE ok {Step}", step);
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
        // Nền cửa sổ (Mica) không vào hình, chỗ trống sẽ thành đen: tô nền sáng phía sau
        const int background = 243;
        for (var i = 0; i < pixels.Length; i += 4)
        {
            var behind = background * (255 - pixels[i + 3]) / 255;
            for (var c = 0; c < 3; c++) pixels[i + c] = (byte)Math.Min(255, pixels[i + c] + behind);
        }
        await using var file = File.Create(Path.Combine(folder, name + ".png"));
        var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, file.AsRandomAccessStream());
        encoder.SetPixelData(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Ignore, (uint)bitmap.PixelWidth, (uint)bitmap.PixelHeight, 96, 96, pixels);
        await encoder.FlushAsync();
    }
}
#endif
