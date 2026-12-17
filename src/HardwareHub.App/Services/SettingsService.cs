using System.Text.Json;
using System.Text.Json.Nodes;
using HardwareHub.Application.Abstractions.Services;

namespace HardwareHub.App.Services;

/// <summary>
/// Cài đặt người dùng sửa trong app (thông tin cửa hàng, máy in, sao lưu), lưu ở %LOCALAPPDATA%\HardwareHub\settings.json
/// và đè lên appsettings.json khi khởi động. Sửa xong có hiệu lực ngay vì cập nhật thẳng các đối tượng cấu hình đang dùng.
/// </summary>
public sealed class SettingsService(StoreOptions store, PrintingOptions printing, BackupOptions backup)
{
    public static string FilePath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HardwareHub", "settings.json");

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public StoreOptions Store => store;
    public PrintingOptions Printing => printing;
    public BackupOptions Backup => backup;

    public void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        var root = new JsonObject
        {
            [StoreOptions.Section] = JsonSerializer.SerializeToNode(store, Json),
            [PrintingOptions.Section] = JsonSerializer.SerializeToNode(printing, Json),
            [BackupOptions.Section] = JsonSerializer.SerializeToNode(backup, Json),
        };
        File.WriteAllText(FilePath, root.ToJsonString(Json));
    }
}
