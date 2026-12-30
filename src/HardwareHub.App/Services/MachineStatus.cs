using System.Drawing.Printing;
using System.Runtime.InteropServices;

namespace HardwareHub.App.Services;

/// <summary>
/// Tình trạng máy in và pin, đọc từ Windows. App mở toàn màn hình thì thanh taskbar bị che, nên thu ngân xem ở thanh trạng thái của app.
/// </summary>
public static class MachineStatus
{
    /// <summary>
    /// Máy in dùng được không, kèm lời giải thích ngắn. Chỉ biết tới mức driver báo cho Windows: nhiều máy in nhiệt không báo hết giấy.
    /// Máy in mạng có thể trả lời chậm nên phải gọi ở luồng nền.
    /// </summary>
    public static (bool Ready, string Text) Printer(string? name)
    {
        var settings = new PrinterSettings();
        if (!string.IsNullOrWhiteSpace(name)) settings.PrinterName = name;
        if (!settings.IsValid) return (false, string.IsNullOrWhiteSpace(name) ? "chưa cài" : "không tìm thấy");
        if (!OpenPrinter(settings.PrinterName, out var printer, IntPtr.Zero)) return (false, "không mở được");
        var buffer = IntPtr.Zero;
        try
        {
            GetPrinter(printer, 2, IntPtr.Zero, 0, out var size);
            if (size <= 0) return (false, "không đọc được");
            buffer = Marshal.AllocHGlobal(size);
            if (!GetPrinter(printer, 2, buffer, size, out _)) return (false, "không đọc được");
            // PRINTER_INFO_2: 13 con trỏ, rồi Attributes, Priority, DefaultPriority, StartTime, UntilTime, Status
            var fields = 13 * IntPtr.Size;
            var attributes = Marshal.ReadInt32(buffer, fields);
            var status = Marshal.ReadInt32(buffer, fields + 5 * sizeof(int));
            return (attributes, status) switch
            {
                _ when (attributes & WorkOffline) != 0 || (status & (Offline | NotAvailable)) != 0 => (false, "đang tắt hoặc mất kết nối"),
                _ when (status & (PaperOut | PaperProblem)) != 0 => (false, "hết giấy"),
                _ when (status & PaperJam) != 0 => (false, "kẹt giấy"),
                _ when (status & DoorOpen) != 0 => (false, "đang mở nắp"),
                _ when (status & (Error | UserIntervention)) != 0 => (false, "có lỗi"),
                _ => (true, "sẵn sàng"),
            };
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
            ClosePrinter(printer);
        }
    }

    /// <summary>Phần trăm pin và có đang cắm điện không; null = máy không có pin.</summary>
    public static (int Percent, bool PluggedIn)? Battery()
    {
        const byte noBattery = 128, unknown = 255;
        if (!GetSystemPowerStatus(out var power) || power.BatteryFlag == unknown || (power.BatteryFlag & noBattery) != 0 || power.BatteryLifePercent == unknown) return null;
        return (power.BatteryLifePercent, power.ACLineStatus == 1);
    }

    private const int WorkOffline = 0x400; // thuộc Attributes, các số dưới thuộc Status
    private const int Error = 0x2, PaperJam = 0x8, PaperOut = 0x10, PaperProblem = 0x40, Offline = 0x80, NotAvailable = 0x1000,
        UserIntervention = 0x100000, DoorOpen = 0x400000;

    [StructLayout(LayoutKind.Sequential)]
    private struct PowerStatus
    {
        public byte ACLineStatus;
        public byte BatteryFlag;
        public byte BatteryLifePercent;
        public byte SystemStatusFlag;
        public int BatteryLifeTime;
        public int BatteryFullLifeTime;
    }

    [DllImport("kernel32.dll")]
    private static extern bool GetSystemPowerStatus(out PowerStatus status);

    [DllImport("winspool.drv", EntryPoint = "OpenPrinterW", CharSet = CharSet.Unicode)]
    private static extern bool OpenPrinter(string name, out IntPtr printer, IntPtr defaults);

    [DllImport("winspool.drv", EntryPoint = "GetPrinterW", CharSet = CharSet.Unicode)]
    private static extern bool GetPrinter(IntPtr printer, int level, IntPtr buffer, int size, out int needed);

    [DllImport("winspool.drv")]
    private static extern bool ClosePrinter(IntPtr printer);
}
