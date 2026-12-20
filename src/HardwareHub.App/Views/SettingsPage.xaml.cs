using HardwareHub.App.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace HardwareHub.App.Views;

public sealed partial class SettingsPage : Page
{
    public SettingsViewModel ViewModel { get; } = App.Services.GetRequiredService<SettingsViewModel>();

    public SettingsPage()
    {
        InitializeComponent();
        // Chỉ giữ các tab được admin cấp quyền; tab Đổi mật khẩu luôn có
        if (!ViewModel.IsOwner) Tabs.Items.Remove(StoreTab);
        if (!ViewModel.CanBackup) Tabs.Items.Remove(BackupTab);
        if (!ViewModel.CanManageUsers) Tabs.Items.Remove(UsersTab);
        if (!ViewModel.CanViewAudit) Tabs.Items.Remove(AuditTab);
    }

    protected override async void OnNavigatedTo(NavigationEventArgs e) => await ViewModel.LoadCommand.ExecuteAsync(null);
}
