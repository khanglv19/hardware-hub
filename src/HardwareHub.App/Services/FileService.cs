using HardwareHub.Application.DataExchange;
using Windows.Storage.Pickers;

namespace HardwareHub.App.Services;

/// <summary>Chọn file Excel để nhập; lưu file xuất vào Documents\HardwareHub rồi mở bằng Excel.</summary>
public sealed class FileService
{
    public static string OutputFolder
    {
        get
        {
            var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "HardwareHub");
            Directory.CreateDirectory(dir);
            return dir;
        }
    }

    public async Task<string?> PickExcelAsync()
    {
        var picker = new FileOpenPicker { SuggestedStartLocation = PickerLocationId.DocumentsLibrary };
        picker.FileTypeFilter.Add(".xlsx");
        picker.FileTypeFilter.Add(".xlsm");
        var window = ((App)Microsoft.UI.Xaml.Application.Current).MainWindow ?? throw new InvalidOperationException("Cửa sổ chưa sẵn sàng.");
        WinRT.Interop.InitializeWithWindow.Initialize(picker, WinRT.Interop.WindowNative.GetWindowHandle(window));
        var file = await picker.PickSingleFileAsync();
        return file?.Path;
    }

    public string SaveAndOpen(ExportFile file)
    {
        var path = Path.Combine(OutputFolder, file.FileName);
        try { File.WriteAllBytes(path, file.Content); }
        catch (IOException)
        {
            // File cũ đang mở trong Excel: lưu tên khác
            path = Path.Combine(OutputFolder, $"{Path.GetFileNameWithoutExtension(file.FileName)}-{DateTime.Now:HHmmss}{Path.GetExtension(file.FileName)}");
            File.WriteAllBytes(path, file.Content);
        }
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(path) { UseShellExecute = true });
        return path;
    }
}
