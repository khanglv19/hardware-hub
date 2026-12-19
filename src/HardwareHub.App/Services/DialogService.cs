using HardwareHub.Application.Abstractions.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace HardwareHub.App.Services;

/// <summary>Hộp thoại dùng chung: xác nhận, nhập lý do, và chủ cửa hàng nhập tài khoản để duyệt.</summary>
public interface IDialogService
{
    Task<ApprovalCredentials?> AskApprovalAsync(string reason);
    Task<bool> ConfirmAsync(string title, string message, string primary = "Đồng ý");
    Task<string?> AskTextAsync(string title, string label, string? initial = null);
    Task ShowAsync(string title, string message);
}

internal sealed class DialogService : IDialogService
{
    private static XamlRoot Root => ((App)Microsoft.UI.Xaml.Application.Current).MainXamlRoot
                                     ?? throw new InvalidOperationException("Cửa sổ chưa sẵn sàng.");

    public async Task<ApprovalCredentials?> AskApprovalAsync(string reason)
    {
        var user = new TextBox { Header = "Tài khoản quản trị (admin)" };
        var pass = new PasswordBox { Header = "Mật khẩu" };
        var panel = new StackPanel { Spacing = 8, Width = 340 };
        panel.Children.Add(new TextBlock { Text = reason, TextWrapping = TextWrapping.Wrap });
        panel.Children.Add(user);
        panel.Children.Add(pass);

        var dialog = new ContentDialog
        {
            XamlRoot = Root, Title = "Cần quản trị (admin) duyệt", Content = panel,
            PrimaryButtonText = "Duyệt", CloseButtonText = "Hủy", DefaultButton = ContentDialogButton.Primary,
        };
        return await dialog.ShowAsync() == ContentDialogResult.Primary
            ? new ApprovalCredentials(user.Text, pass.Password)
            : null;
    }

    public async Task<bool> ConfirmAsync(string title, string message, string primary = "Đồng ý")
    {
        var dialog = new ContentDialog
        {
            XamlRoot = Root, Title = title, Content = new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap },
            PrimaryButtonText = primary, CloseButtonText = "Thôi", DefaultButton = ContentDialogButton.Primary,
        };
        return await dialog.ShowAsync() == ContentDialogResult.Primary;
    }

    public async Task<string?> AskTextAsync(string title, string label, string? initial = null)
    {
        var box = new TextBox { Header = label, Text = initial ?? "", Width = 360, AcceptsReturn = false };
        var dialog = new ContentDialog
        {
            XamlRoot = Root, Title = title, Content = box,
            PrimaryButtonText = "Đồng ý", CloseButtonText = "Thôi", DefaultButton = ContentDialogButton.Primary,
        };
        return await dialog.ShowAsync() == ContentDialogResult.Primary ? box.Text : null;
    }

    public async Task ShowAsync(string title, string message)
    {
        var dialog = new ContentDialog
        {
            XamlRoot = Root, Title = title, Content = new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap },
            CloseButtonText = "Đóng",
        };
        await dialog.ShowAsync();
    }
}
