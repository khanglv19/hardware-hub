using CommunityToolkit.Mvvm.ComponentModel;
using HardwareHub.App.Services;
using HardwareHub.Application.Abstractions;
using HardwareHub.Application.Abstractions.Services;
using HardwareHub.Contracts;
using HardwareHub.Domain.Common;
using Microsoft.Extensions.DependencyInjection;

namespace HardwareHub.App.ViewModels;

/// <summary>Bắt lỗi nghiệp vụ/phân quyền/kiểm tra dữ liệu và hiển thị thông báo tiếng Việt cho người dùng.</summary>
public abstract partial class ViewModelBase : ObservableObject
{
    [ObservableProperty] public partial bool IsBusy { get; set; }
    [ObservableProperty] public partial string? ErrorMessage { get; set; }
    [ObservableProperty] public partial string? InfoMessage { get; set; }

    /// <summary>Việc đang làm dở (chưa lưu/chưa hoàn tất) trên màn hình này; có thì không cho đăng xuất. null = không có.</summary>
    public virtual string? UnfinishedWork =>
        IsBusy ? $"{ScreenName}: đang xử lý, chờ xong rồi đăng xuất"
        : FormState is { } now && _cleanState is { } clean && now != clean ? $"{ScreenName}: đang nhập dở, chưa lưu"
        : null;

    /// <summary>Tên màn hình hiện trong thông báo việc dở.</summary>
    protected virtual string ScreenName => "Màn hình đang mở";

    // Ô nhập của màn hình: khác lúc mới mở / vừa nạp / vừa lưu nghĩa là đang sửa dở.
    private string? _cleanState;

    /// <summary>Gộp giá trị các ô nhập của màn hình; null = màn hình không có form.</summary>
    protected virtual string? FormState => null;

    /// <summary>Ghi nhận form hiện tại là "sạch" (vừa nạp, vừa lưu, vừa làm mới).</summary>
    protected void MarkClean() => _cleanState = FormState;

    /// <summary>Gọi khi màn hình vừa mở: lấy trạng thái form ban đầu làm mốc nếu chưa có.</summary>
    public void EnsureBaseline() => _cleanState ??= FormState;

    protected static string State(params object?[] values) => string.Join('\u001f', values.Select(v => v switch
    {
        null => "",
        string s => s.Trim(),
        System.Collections.IEnumerable e => string.Join(',', e.Cast<object?>()),
        _ => Convert.ToString(v, System.Globalization.CultureInfo.InvariantCulture),
    }));

    protected static IDialogService Dialogs => App.Services.GetRequiredService<IDialogService>();

    protected Task RunAsync(Func<Task> action) => RunWithApprovalAsync(_ => action());

    /// <summary>
    /// Chạy thao tác; nếu Application báo cần chủ duyệt thì hỏi tài khoản chủ và chạy lại với thông tin duyệt.
    /// </summary>
    protected async Task RunWithApprovalAsync(Func<ApprovalCredentials?, Task> action)
    {
        ErrorMessage = null;
        InfoMessage = null;
        IsBusy = true;
        try
        {
            try
            {
                await action(null);
            }
            catch (ApprovalRequiredException ex)
            {
                var credentials = await Dialogs.AskApprovalAsync(ex.Message);
                if (credentials is null) { ErrorMessage = ex.Message; return; }
                await action(credentials);
            }
        }
        catch (Exception ex) when (ex is DomainException or ValidationException or ForbiddenException or NotFoundException or ApprovalRequiredException)
        {
            ErrorMessage = ex.Message;
        }
        catch (ServerUnavailableException ex)
        {
            Serilog.Log.Warning(ex, "Không gọi được máy chủ ở {ViewModel}", GetType().Name);
            ErrorMessage = ex.Message;
        }
        catch (SessionExpiredException ex)
        {
            // Giỏ hàng và đơn treo nằm ở máy chủ nên đăng nhập lại là thấy tiếp
            ErrorMessage = ex.Message;
            Views.ShellPage.Current?.ReturnToLogin();
        }
        catch (Microsoft.EntityFrameworkCore.DbUpdateConcurrencyException)
        {
            ErrorMessage = "Dữ liệu vừa được người khác sửa. Hãy tải lại rồi thử lại.";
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
