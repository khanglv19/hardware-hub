using HardwareHub.Application.Abstractions.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace HardwareHub.App.Services;

/// <summary>Hộp thoại dùng chung: xác nhận, nhập lý do, và chủ cửa hàng nhập tài khoản để duyệt.</summary>
public interface IDialogService
{
    Task<ApprovalCredentials?> AskApprovalAsync(string reason);
    Task<bool> ConfirmAsync(string title, string message, string primary = "Đồng ý");
    /// <summary>Hỏi lý do, đã điền sẵn lý do thường gặp để chỉ cần bấm một nút. null = không làm nữa.</summary>
    Task<string?> AskReasonAsync(string title, string message, string suggested, string primary);
    /// <summary>Thêm nhanh khách mua nợ: chỉ tên và số điện thoại.</summary>
    Task<(string Name, string Phone)?> AskCustomerAsync(string? initial);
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

    public async Task<string?> AskReasonAsync(string title, string message, string suggested, string primary)
    {
        var reason = new TextBox { Header = "Lý do", Text = suggested, MaxLength = 200 };
        var panel = new StackPanel { Spacing = 12, Width = 340 };
        panel.Children.Add(new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap });
        panel.Children.Add(reason);
        var dialog = new ContentDialog
        {
            XamlRoot = Root, Title = title, Content = panel,
            PrimaryButtonText = primary, CloseButtonText = "Thôi", DefaultButton = ContentDialogButton.Primary,
        };
        return await dialog.ShowAsync() == ContentDialogResult.Primary ? reason.Text : null;
    }

    public async Task<(string Name, string Phone)?> AskCustomerAsync(string? initial)
    {
        // Đang tìm bằng số điện thoại thì điền sẵn vào ô số điện thoại
        var isPhone = !string.IsNullOrWhiteSpace(initial) && initial.All(c => char.IsDigit(c) || c is ' ' or '.' or '+');
        var name = new TextBox { Header = "Tên khách", Text = isPhone ? "" : initial ?? "" };
        var phone = new TextBox { Header = "Số điện thoại", Text = isPhone ? initial ?? "" : "" };
        var panel = new StackPanel { Spacing = 8, Width = 340 };
        panel.Children.Add(name);
        panel.Children.Add(phone);
        panel.Children.Add(new TextBlock { Text = "Khách mới chưa được mua nợ cho tới khi quản trị đặt hạn mức.", TextWrapping = TextWrapping.Wrap });
        var dialog = new ContentDialog
        {
            XamlRoot = Root, Title = "Thêm khách mới", Content = panel,
            PrimaryButtonText = "Thêm", CloseButtonText = "Hủy", DefaultButton = ContentDialogButton.Primary,
        };
        return await dialog.ShowAsync() == ContentDialogResult.Primary ? (name.Text, phone.Text) : null;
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
