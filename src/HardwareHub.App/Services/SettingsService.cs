using System.Text.Json;
using System.Text.Json.Nodes;
using HardwareHub.Application.Abstractions.Services;
using HardwareHub.Contracts;

namespace HardwareHub.App.Services;

/// <summary>
/// Máy in và khổ giấy là cài đặt riêng của từng máy, lưu ở %LOCALAPPDATA%\HardwareHub\settings.json.
/// Cài đặt cửa hàng và sao lưu nằm ở máy chủ; app chỉ giữ một bản để in chứng từ.
/// </summary>
public sealed class SettingsService(StoreOptions store, PrintingOptions printing)
{
    public static string FilePath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HardwareHub", "settings.json");

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    /// <summary>Thông tin cửa hàng để in chứng từ, tiền dự phòng để đối chiếu và mức làm tròn tổng đơn.</summary>
    public StoreOptions Store => store;
    public PrintingOptions Printing => printing;

    public void Apply(StoreProfile profile)
    {
        store.Name = profile.Name;
        store.Address = profile.Address;
        store.Phone = profile.Phone;
        store.BankInfo = profile.BankInfo;
        store.InvoiceFooter = profile.InvoiceFooter;
        store.CashFloat = profile.CashFloat;
        store.RoundingUnit = profile.RoundingUnit;
    }

    /// <summary>Ghi phần máy in, giữ nguyên các mục khác đang có trong file.</summary>
    public void SavePrinting()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        var root = File.Exists(FilePath) ? JsonNode.Parse(File.ReadAllText(FilePath)) as JsonObject ?? new JsonObject() : new JsonObject();
        root[PrintingOptions.Section] = JsonSerializer.SerializeToNode(printing, Json);
        File.WriteAllText(FilePath, root.ToJsonString(Json));
    }
}
