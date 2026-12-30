using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using HardwareHub.App.Services;
using HardwareHub.Application.Documents;
using HardwareHub.Contracts;

namespace HardwareHub.App.ViewModels;

/// <summary>
/// Thanh dưới cùng của mọi màn hình: tài khoản, giờ mở ca, máy chủ, máy in, pin, ngày và giờ.
/// Không hiện doanh thu hay tiền trong két, vì kết toán là đếm mù.
/// </summary>
public sealed partial class StatusBarViewModel : ObservableObject
{
    private static readonly CultureInfo Vi = CultureInfo.GetCultureInfo("vi-VN");
    private static readonly TimeSpan ServerTimeout = TimeSpan.FromSeconds(3);

    private readonly HardwareHubClient _api;
    private readonly UserSession _session;
    private readonly PrintingOptions _printing;
    private bool _askingServer, _askingMachine;

    public StatusBarViewModel(HardwareHubClient api, UserSession session, PrintingOptions printing)
    {
        (_api, _session, _printing) = (api, session, printing);
        session.Changed += (_, _) => ShowSession();
        ShowSession();
        ShowTime(DateTime.Now);
    }

    [ObservableProperty] public partial string UserText { get; set; } = "";
    [ObservableProperty] public partial string ShiftText { get; set; } = "";
    /// <summary>Caps Lock đang bật thì dễ gõ sai mật khẩu.</summary>
    [ObservableProperty] public partial bool CapsLockOn { get; set; }
    [ObservableProperty] public partial string DateText { get; set; } = "";
    [ObservableProperty] public partial string TimeText { get; set; } = "";

    /// <summary>null = chưa hỏi lần nào.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ServerOk), nameof(ServerFailed), nameof(ServerText))]
    public partial bool? ServerAnswers { get; set; }
    public bool ServerOk => ServerAnswers == true;
    public bool ServerFailed => ServerAnswers == false;
    public string ServerText => ServerAnswers switch
    {
        true => "Máy chủ: đã kết nối",
        false => "Mất kết nối máy chủ, đang thử lại",
        null => "Máy chủ: đang kết nối",
    };

    [ObservableProperty] public partial bool PrinterOk { get; set; }
    [ObservableProperty] public partial bool PrinterFailed { get; set; }
    [ObservableProperty] public partial string PrinterText { get; set; } = "";

    /// <summary>Trống = máy không có pin.</summary>
    [ObservableProperty] public partial string BatteryText { get; set; } = "";
    [ObservableProperty] public partial bool BatteryLow { get; set; }

    private void ShowSession()
    {
        UserText = _session.IsAuthenticated ? _session.DisplayName : "Chưa đăng nhập";
        ShiftText = _session.ShiftOpenedAt is not { } at ? ""
            : at.Date == DateTime.Now.Date ? $"Ca mở từ {at:HH:mm}"
            : $"Ca mở từ {at:HH:mm} ngày {at:dd/MM}"; // ca hôm trước quên kết toán
    }

    public void ShowTime(DateTime now)
    {
        TimeText = now.ToString("HH:mm", Vi);
        var day = now.ToString("dddd", Vi);
        DateText = $"{char.ToUpper(day[0], Vi)}{day[1..]}, {Helpers.Format.Date(now)}";
    }

    /// <summary>Hỏi lại máy chủ. Lần trước chưa xong thì bỏ qua lần này.</summary>
    public async Task CheckServerAsync()
    {
        if (_askingServer) return;
        _askingServer = true;
        try
        {
            var answers = await _api.IsReachableAsync(ServerTimeout);
            if (ServerAnswers is { } before && before != answers)
                Serilog.Log.Warning("Máy chủ HardwareHub {State}", answers ? "đã kết nối lại" : "mất kết nối");
            ServerAnswers = answers;
        }
        finally { _askingServer = false; }
    }

    /// <summary>Xem lại máy in và pin. Tách khỏi việc hỏi máy chủ vì máy in mạng có thể trả lời rất chậm.</summary>
    public async Task CheckMachineAsync()
    {
        if (_askingMachine) return;
        _askingMachine = true;
        try
        {
            var name = _printing.DefaultInvoicePaper == PaperSize.K80 ? _printing.ReceiptPrinter : _printing.DocumentPrinter;
            var printer = await Task.Run(() => MachineStatus.Printer(name));
            (PrinterOk, PrinterFailed, PrinterText) = (printer.Ready, !printer.Ready, "Máy in: " + printer.Text);

            var battery = MachineStatus.Battery();
            BatteryText = battery is not { } b ? "" : $"Pin {b.Percent}%" + (b.PluggedIn ? " (cắm điện)" : "");
            BatteryLow = battery is { PluggedIn: false, Percent: <= 20 };
        }
        catch (Exception ex)
        {
            // Thanh trạng thái hỏng không được làm phiền việc bán hàng
            Serilog.Log.Warning(ex, "Chưa đọc được trạng thái máy in hoặc pin");
        }
        finally { _askingMachine = false; }
    }
}
