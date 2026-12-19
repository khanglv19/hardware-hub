using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HardwareHub.App.Helpers;
using HardwareHub.App.Services;
using HardwareHub.Application.Abstractions.Services;
using HardwareHub.Application.Behaviors;
using HardwareHub.Application.Documents;
using HardwareHub.Application.Identity;
using HardwareHub.Domain.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace HardwareHub.App.ViewModels;

public sealed record RoleOption(Role Role, string Name, string Description);

public sealed partial class UserRow(UserDto user) : ObservableObject
{
    public UserDto User { get; } = user;
    public string RolesText => string.Join(", ", SettingsViewModel.RoleOptions.Where(r => User.Roles.HasFlag(r.Role)).Select(r => r.Name));
    public string StatusText => User.IsActive ? "" : "Đã khóa";
}

public sealed partial class SettingsViewModel(IUseCases useCases, SettingsService settings, UserSession session, IServiceScopeFactory scopes) : ViewModelBase
{
    public static readonly RoleOption[] RoleOptions =
    [
        new(Role.Owner, "Chủ cửa hàng", "Mọi quyền"),
        new(Role.Manager, "Quản lý", "Nhập hàng, sửa giá, kiểm kho, thu nợ, xem báo cáo"),
        new(Role.Cashier, "Thu ngân", "Bán hàng, ghi nợ trong hạn mức, thu nợ, chốt ca"),
        new(Role.Warehouse, "Thủ kho", "Nhập hàng, kiểm kho"),
        new(Role.Driver, "Giao hàng", "Xem phiếu giao"),
    ];

    public ObservableCollection<UserRow> Users { get; } = [];
    public ObservableCollection<AuditEntryDto> Audit { get; } = [];
    public ObservableCollection<BackupInfo> Backups { get; } = [];
    public string[] Printers { get; } = ["(máy in mặc định)", .. PrintService.InstalledPrinters()];

    public bool IsOwner => session.Can(Permission.ManageUsers);

    // Cửa hàng
    [ObservableProperty] public partial string StoreName { get; set; } = settings.Store.Name;
    [ObservableProperty] public partial string StoreAddress { get; set; } = settings.Store.Address ?? "";
    [ObservableProperty] public partial string StorePhone { get; set; } = settings.Store.Phone ?? "";
    [ObservableProperty] public partial string BankInfo { get; set; } = settings.Store.BankInfo ?? "";
    [ObservableProperty] public partial string InvoiceFooter { get; set; } = settings.Store.InvoiceFooter;
    [ObservableProperty] public partial bool AllowNegativeStock { get; set; } = settings.Store.AllowNegativeStock;
    [ObservableProperty] public partial double RoundingUnit { get; set; } = settings.Store.RoundingUnit;
    [ObservableProperty] public partial double DefaultDebtDays { get; set; } = settings.Store.DefaultCustomerDebtDays;
    [ObservableProperty] public partial double CashFloat { get; set; } = settings.Store.CashFloat;
    [ObservableProperty] public partial string ReceiptPrinter { get; set; } = settings.Printing.ReceiptPrinter ?? "(máy in mặc định)";
    [ObservableProperty] public partial string DocumentPrinter { get; set; } = settings.Printing.DocumentPrinter ?? "(máy in mặc định)";
    [ObservableProperty] public partial bool DefaultA5 { get; set; } = settings.Printing.DefaultInvoicePaper == PaperSize.A5;

    // Sao lưu
    [ObservableProperty] public partial string BackupFolder { get; set; } = settings.Backup.Folder;
    [ObservableProperty] public partial double BackupKeepDays { get; set; } = settings.Backup.KeepDays;
    [ObservableProperty] public partial double BackupIntervalHours { get; set; } = settings.Backup.IntervalHours;

    // Người dùng đang sửa
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(UserFormTitle))]
    public partial UserRow? SelectedUser { get; set; }

    [ObservableProperty] public partial string Username { get; set; } = "";
    [ObservableProperty] public partial string DisplayName { get; set; } = "";
    [ObservableProperty] public partial string Password { get; set; } = "";
    [ObservableProperty] public partial double MaxDiscount { get; set; } = 5;
    [ObservableProperty] public partial bool UserActive { get; set; } = true;
    [ObservableProperty] public partial bool RoleOwner { get; set; }
    [ObservableProperty] public partial bool RoleManager { get; set; }
    [ObservableProperty] public partial bool RoleCashier { get; set; } = true;
    [ObservableProperty] public partial bool RoleWarehouse { get; set; }
    [ObservableProperty] public partial bool RoleDriver { get; set; }

    public string UserFormTitle => SelectedUser is null ? "Thêm người dùng" : "Sửa: " + SelectedUser.User.DisplayName;

    // Nhật ký
    [ObservableProperty] public partial DateTimeOffset AuditFrom { get; set; } = new(DateTime.Today.AddDays(-7));
    [ObservableProperty] public partial DateTimeOffset AuditTo { get; set; } = new(DateTime.Today);
    [ObservableProperty] public partial string AuditText { get; set; } = "";

    // Đổi mật khẩu của mình
    [ObservableProperty] public partial string CurrentPassword { get; set; } = "";
    [ObservableProperty] public partial string NewPassword { get; set; } = "";

    partial void OnSelectedUserChanged(UserRow? value)
    {
        var u = value?.User;
        Username = u?.Username ?? "";
        DisplayName = u?.DisplayName ?? "";
        Password = "";
        MaxDiscount = (double)(u?.MaxDiscountPercent ?? 5);
        UserActive = u?.IsActive ?? true;
        var roles = u?.Roles ?? Role.Cashier;
        RoleOwner = roles.HasFlag(Role.Owner);
        RoleManager = roles.HasFlag(Role.Manager);
        RoleCashier = roles.HasFlag(Role.Cashier);
        RoleWarehouse = roles.HasFlag(Role.Warehouse);
        RoleDriver = roles.HasFlag(Role.Driver);
    }

    [RelayCommand]
    private Task LoadAsync() => RunAsync(async () =>
    {
        LoadBackups();
        if (!IsOwner) return;
        await LoadUsersAsync();
        await SearchAuditAsync();
    });

    private async Task LoadUsersAsync()
    {
        var keep = SelectedUser?.User.Id;
        Users.Clear();
        foreach (var u in await useCases.QueryAsync(new ListUsersQuery())) Users.Add(new UserRow(u));
        SelectedUser = Users.FirstOrDefault(u => u.User.Id == keep);
    }

    private void LoadBackups()
    {
        using var scope = scopes.CreateScope();
        Backups.Clear();
        foreach (var b in scope.ServiceProvider.GetRequiredService<IBackupService>().List().Take(30)) Backups.Add(b);
    }

    [RelayCommand]
    private Task SaveStoreAsync() => RunAsync(() =>
    {
        if (!IsOwner) { ErrorMessage = "Chỉ chủ cửa hàng được sửa cài đặt."; return Task.CompletedTask; }
        var s = settings.Store;
        s.Name = string.IsNullOrWhiteSpace(StoreName) ? "Cửa hàng" : StoreName.Trim();
        s.Address = Empty(StoreAddress);
        s.Phone = Empty(StorePhone);
        s.BankInfo = Empty(BankInfo);
        s.InvoiceFooter = InvoiceFooter.Trim();
        s.AllowNegativeStock = AllowNegativeStock;
        s.RoundingUnit = Math.Max(1, (long)RoundingUnit);
        s.DefaultCustomerDebtDays = Math.Max(0, (int)DefaultDebtDays);
        s.CashFloat = double.IsNaN(CashFloat) ? 0 : Math.Max(0, (long)CashFloat);
        var p = settings.Printing;
        p.ReceiptPrinter = ReceiptPrinter.StartsWith('(') ? null : ReceiptPrinter;
        p.DocumentPrinter = DocumentPrinter.StartsWith('(') ? null : DocumentPrinter;
        p.DefaultInvoicePaper = DefaultA5 ? PaperSize.A5 : PaperSize.K80;
        var b = settings.Backup;
        b.Folder = string.IsNullOrWhiteSpace(BackupFolder) ? @"C:\HardwareHub\Backup" : BackupFolder.Trim();
        b.KeepDays = Math.Max(1, (int)BackupKeepDays);
        b.IntervalHours = Math.Max(1, (int)BackupIntervalHours);
        settings.Save();
        InfoMessage = "Đã lưu cài đặt.";
        return Task.CompletedTask;
    });

    [RelayCommand]
    private Task BackupNowAsync() => RunAsync(async () =>
    {
        await using var scope = scopes.CreateAsyncScope();
        var info = await scope.ServiceProvider.GetRequiredService<IBackupService>().BackupAsync(default);
        LoadBackups();
        InfoMessage = $"Đã sao lưu: {info.Path} ({info.SizeBytes / 1024:N0} KB).";
    });

    [RelayCommand]
    private void OpenBackupFolder()
    {
        Directory.CreateDirectory(settings.Backup.Folder);
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(settings.Backup.Folder) { UseShellExecute = true });
    }

    [RelayCommand]
    private void NewUser() => SelectedUser = null;

    [RelayCommand]
    private Task SaveUserAsync() => RunAsync(async () =>
    {
        var roles = Role.None;
        if (RoleOwner) roles |= Role.Owner;
        if (RoleManager) roles |= Role.Manager;
        if (RoleCashier) roles |= Role.Cashier;
        if (RoleWarehouse) roles |= Role.Warehouse;
        if (RoleDriver) roles |= Role.Driver;
        var id = await useCases.SendAsync(new SaveUserCommand(SelectedUser?.User.Id, Username, DisplayName, roles, (decimal)MaxDiscount, UserActive,
            string.IsNullOrEmpty(Password) ? null : Password));
        Password = "";
        await LoadUsersAsync();
        SelectedUser = Users.FirstOrDefault(u => u.User.Id == id);
        InfoMessage = "Đã lưu người dùng.";
    });

    [RelayCommand]
    private Task SearchAuditAsync() => RunAsync(async () =>
    {
        Audit.Clear();
        foreach (var a in await useCases.QueryAsync(new SearchAuditQuery(DateOnly.FromDateTime(AuditFrom.Date), DateOnly.FromDateTime(AuditTo.Date), Empty(AuditText))))
            Audit.Add(a);
    });

    [RelayCommand]
    private Task ChangePasswordAsync() => RunAsync(async () =>
    {
        await useCases.SendAsync(new ChangeOwnPasswordCommand(CurrentPassword, NewPassword));
        CurrentPassword = NewPassword = "";
        InfoMessage = "Đã đổi mật khẩu.";
    });

    private static string? Empty(string s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}
