using CommunityToolkit.Mvvm.ComponentModel;
using HardwareHub.Application.Abstractions;
using HardwareHub.Domain.Common;

namespace HardwareHub.App.ViewModels;

/// <summary>Bắt lỗi nghiệp vụ/phân quyền/kiểm tra dữ liệu và hiển thị thông báo tiếng Việt cho người dùng.</summary>
public abstract partial class ViewModelBase : ObservableObject
{
    [ObservableProperty] public partial bool IsBusy { get; set; }
    [ObservableProperty] public partial string? ErrorMessage { get; set; }
    [ObservableProperty] public partial string? InfoMessage { get; set; }

    protected async Task RunAsync(Func<Task> action)
    {
        ErrorMessage = null;
        InfoMessage = null;
        IsBusy = true;
        try
        {
            await action();
        }
        catch (Exception ex) when (ex is DomainException or ValidationException or ForbiddenException or NotFoundException)
        {
            ErrorMessage = ex.Message;
        }
        catch (Exception ex)
        {
            Serilog.Log.Error(ex, "Lỗi không mong muốn ở {ViewModel}", GetType().Name);
            ErrorMessage = "Có lỗi xảy ra, đã ghi vào nhật ký. Chi tiết: " + ex.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }
}
