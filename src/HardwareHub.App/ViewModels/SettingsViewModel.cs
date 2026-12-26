using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HardwareHub.App.Services;
using HardwareHub.Application.Abstractions.Services;
using HardwareHub.Application.Behaviors;
using HardwareHub.Application.Documents;
using HardwareHub.Application.Identity;
using HardwareHub.Application.Settings;
using HardwareHub.Contracts;
using HardwareHub.Domain.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace HardwareHub.App.ViewModels;

public sealed record RoleOption(Role Role, string Name, string Description);

/// <summary>Một tính năng admin tick để cho người dùng được dùng.</summary>
public sealed partial class PermissionItem(Permission permission, string name) : ObservableObject
{
    public Permission Permission { get; } = permission;
    public string Name { get; } = name;
    [ObservableProperty] public partial bool IsChecked { get; set; }
    [ObservableProperty] public partial bool IsEnabled { get; set; } = true;
}

public sealed record PermissionGroup(string Name, PermissionItem[] Items);

public sealed partial class UserRow(UserDto user) : ObservableObject
{
    public UserDto User { get; } = user;
    public string RolesText => User.IsAdmin ? "Quản trị (admin), toàn quyền" : $"{User.Permissions.Count} tính năng";
    public string StatusText => User.IsActive ? "" : "Đã khóa";
}

public sealed partial class SettingsViewModel(IUseCases useCases, HardwareHubClient api, SettingsService settings, UserSession session, IServiceScopeFactory scopes) : ViewModelBase
{
    public static readonly RoleOption[] RoleOptions =
    [
        new(Role.Owner, "Quản trị (admin)", "Mọi quyền"),
        new(Role.Manager, "Quản lý", "Nhập hàng, sửa giá, kiểm kho, thu nợ, xem báo cáo"),
        new(Role.Cashier, "Thu ngân", "Bán hàng, ghi nợ trong hạn mức, thu nợ, chốt ca"),
        new(Role.Warehouse, "Thủ kho", "Nhập hàng, kiểm kho"),
    ];

    public ObservableCollection<UserRow> Users { get; } = [];

    /// <summary>Các tính năng theo nhóm; admin tick để cấp cho từng người (kể cả các tab Cài đặt).</summary>
    public PermissionGroup[] PermissionGroupsLeft { get; } =
    new PermissionGroup[]
    {
        new("Bán hàng", [P(Permission.SellAtCounter, "Bán hàng tại quầy"), P(Permission.SellOnCredit, "Bán ghi nợ"),
            P(Permission.ViewInvoices, "Xem hóa đơn"), P(Permission.ProcessReturns, "Trả hàng"),
            P(Permission.ManageShift, "Kết toán")]),
        new("Hàng hóa và kho", [P(Permission.ManageProducts, "Hàng hóa (thêm, sửa)"), P(Permission.ChangePrices, "Sửa giá bán, khuyến mãi"),
            P(Permission.ReceiveGoods, "Nhập hàng"), P(Permission.AdjustStock, "Kiểm kho"), P(Permission.ApproveStockCount, "Duyệt phiếu kiểm kho")]),
        new("Hệ thống (Cài đặt)", [P(Permission.ManageSettings, "Cài đặt cửa hàng, máy in"), P(Permission.ManageBackup, "Sao lưu dữ liệu"),
            P(Permission.ManageUsers, "Người dùng và phân quyền"), P(Permission.ViewAuditLog, "Nhật ký thao tác")]),
    };

    public PermissionGroup[] PermissionGroupsRight { get; } =
    new PermissionGroup[]
    {
        new("Khách hàng và công nợ", [P(Permission.ManageCustomers, "Khách hàng"), P(Permission.ManageSuppliers, "Nhà cung cấp"),
            P(Permission.CollectDebt, "Công nợ, thu nợ"), P(Permission.WriteOffDebt, "Xóa nợ khó đòi")]),
        new("Quản lý", [P(Permission.ViewReports, "Báo cáo"), P(Permission.ViewCostAndProfit, "Xem giá vốn, tiền lãi"),
            P(Permission.ImportData, "Nhập/xuất Excel"), P(Permission.ApproveOverLimitDiscount, "Duyệt giảm giá vượt ngưỡng"),
            P(Permission.ApproveOverCreditLimit, "Duyệt bán vượt hạn mức nợ"), P(Permission.CancelCompletedInvoice, "Hủy hóa đơn đã bán"),
            P(Permission.ConfirmShift, "Xác nhận kết toán")]),
    };

    private static PermissionItem P(Permission p, string name) => new(p, name);

    private IEnumerable<PermissionItem> AllPermissionItems => PermissionGroupsLeft.Concat(PermissionGroupsRight).SelectMany(g => g.Items);

    private void ShowPermissions(IEnumerable<Permission> granted, bool admin)
    {
        var set = granted.ToHashSet();
        foreach (var i in AllPermissionItems) { i.IsChecked = admin || set.Contains(i.Permission); i.IsEnabled = !admin; }
    }

    partial void OnRoleOwnerChanged(bool value) =>
        ShowPermissions(value ? [] : AllPermissionItems.Where(i => i.IsChecked).Select(i => i.Permission), value);

    /// <summary>Tick nhanh theo mẫu của một vai trò, rồi admin bớt/thêm từng tính năng.</summary>
    [RelayCommand]
    private void ApplyPreset(string role)
    {
        _presetRole = Enum.Parse<Role>(role);
        RoleOwner = false;
        ShowPermissions(RolePermissions.Of(_presetRole), false);
    }

    private Role _presetRole = Role.Cashier;
    public ObservableCollection<AuditEntryDto> Audit { get; } = [];
    public ObservableCollection<BackupInfo> Backups { get; } = [];
    public string[] Printers { get; } = ["(máy in mặc định)", .. PrintService.InstalledPrinters()];

    // Mỗi tab Cài đặt chỉ hiện khi admin đã cấp quyền; ai cũng đổi được mật khẩu của mình
    public bool IsOwner => session.Can(Permission.ManageSettings);
    public bool CanBackup => session.Can(Permission.ManageBackup);
    public bool CanManageUsers => session.Can(Permission.ManageUsers);
    public bool CanViewAudit => session.Can(Permission.ViewAuditLog);

    // Cửa hàng
    [ObservableProperty] public partial string StoreName { get; set; } = "";
    [ObservableProperty] public partial string StoreAddress { get; set; } = "";
    [ObservableProperty] public partial string StorePhone { get; set; } = "";
    [ObservableProperty] public partial string BankInfo { get; set; } = "";
    [ObservableProperty] public partial string InvoiceFooter { get; set; } = "";
    [ObservableProperty] public partial bool AllowNegativeStock { get; set; }
    [ObservableProperty] public partial double RoundingUnit { get; set; }
    [ObservableProperty] public partial double PriceUnitAbove { get; set; }
    [ObservableProperty] public partial double PriceUnitBelow { get; set; }
    [ObservableProperty] public partial double DefaultDebtDays { get; set; }
    [ObservableProperty] public partial double CashFloat { get; set; }
    [ObservableProperty] public partial string ReceiptPrinter { get; set; } = settings.Printing.ReceiptPrinter ?? "(máy in mặc định)";
    [ObservableProperty] public partial string DocumentPrinter { get; set; } = settings.Printing.DocumentPrinter ?? "(máy in mặc định)";
    [ObservableProperty] public partial bool DefaultA5 { get; set; } = settings.Printing.DefaultInvoicePaper == PaperSize.A5;

    // Sao lưu
    [ObservableProperty] public partial string BackupFolder { get; set; } = "";
    [ObservableProperty] public partial double BackupKeepDays { get; set; }
    [ObservableProperty] public partial double BackupIntervalHours { get; set; }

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

    public string UserListTitle => $"Danh sách người dùng ({Users.Count})";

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
        _presetRole = roles & ~Role.Owner;
        if (_presetRole == Role.None) _presetRole = Role.Cashier;
        RoleOwner = roles.HasFlag(Role.Owner);
        ShowPermissions(u?.Permissions ?? RolePermissions.Of(Role.Cashier), RoleOwner);
        MarkClean();
    }

    protected override string ScreenName => "Cài đặt";
    protected override string? FormState => State(
        StoreName, StoreAddress, StorePhone, BankInfo, InvoiceFooter, AllowNegativeStock, RoundingUnit, PriceUnitAbove, PriceUnitBelow, DefaultDebtDays, CashFloat,
        ReceiptPrinter, DocumentPrinter, DefaultA5, BackupFolder, BackupKeepDays, BackupIntervalHours,
        Username, DisplayName, Password, UserActive, RoleOwner, AllPermissionItems.Where(i => i.IsChecked).Select(i => i.Permission),
        CurrentPassword, NewPassword);

    [RelayCommand]
    private Task LoadAsync() => RunAsync(async () =>
    {
        if (IsOwner) await LoadStoreAsync();
        if (CanBackup) await LoadBackupsAsync();
        if (CanManageUsers) await LoadUsersAsync();
        if (CanViewAudit) await SearchAuditAsync();
    });

    private async Task LoadUsersAsync()
    {
        var keep = SelectedUser?.User.Id;
        Users.Clear();
        foreach (var u in await useCases.QueryAsync(new ListUsersQuery())) Users.Add(new UserRow(u));
        OnPropertyChanged(nameof(UserListTitle));
        SelectedUser = Users.FirstOrDefault(u => u.User.Id == keep);
        // Chưa chọn ai: khung bên phải là form thêm người mới, tick sẵn quyền thu ngân
        if (SelectedUser is null) OnSelectedUserChanged(null);
    }

    /// <summary>Cài đặt đang lưu trong CSDL; phần không hiện trên màn hình này được giữ nguyên khi lưu.</summary>
    private StoreSettingsDto? _saved;

    private async Task LoadStoreAsync()
    {
        _saved = await useCases.QueryAsync(new GetStoreSettingsQuery());
        var (s, b) = _saved;
        StoreName = s.Name;
        StoreAddress = s.Address ?? "";
        StorePhone = s.Phone ?? "";
        BankInfo = s.BankInfo ?? "";
        InvoiceFooter = s.InvoiceFooter;
        AllowNegativeStock = s.AllowNegativeStock;
        RoundingUnit = s.RoundingUnit;
        PriceUnitAbove = s.PriceUnitAbove;
        PriceUnitBelow = s.PriceUnitBelow;
        DefaultDebtDays = s.DefaultCustomerDebtDays;
        CashFloat = s.CashFloat;
        BackupFolder = b.Folder;
        BackupKeepDays = b.KeepDays;
        BackupIntervalHours = b.IntervalHours;
        MarkClean();
    }

    private async Task LoadBackupsAsync()
    {
        await using var scope = scopes.CreateAsyncScope();
        var list = await scope.ServiceProvider.GetRequiredService<IBackupService>().ListAsync(default);
        Backups.Clear();
        foreach (var b in list.Take(30)) Backups.Add(b);
    }

    [RelayCommand]
    private Task SaveStoreAsync() => RunAsync(async () =>
    {
        if (!IsOwner) { ErrorMessage = "Chưa được admin cấp quyền sửa cài đặt."; return; }
        if (_saved is not var (s, b)) { ErrorMessage = "Chưa tải được cài đặt. Mở lại màn hình này rồi thử lại."; return; }
        s.Name = string.IsNullOrWhiteSpace(StoreName) ? "Cửa hàng" : StoreName.Trim();
        s.Address = Empty(StoreAddress);
        s.Phone = Empty(StorePhone);
        s.BankInfo = Empty(BankInfo);
        s.InvoiceFooter = InvoiceFooter.Trim();
        s.AllowNegativeStock = AllowNegativeStock;
        s.RoundingUnit = Math.Max(1, (long)RoundingUnit);
        s.PriceUnitAbove = Math.Max(1, (long)PriceUnitAbove);
        s.PriceUnitBelow = Math.Max(1, (long)PriceUnitBelow);
        s.DefaultCustomerDebtDays = Math.Max(0, (int)DefaultDebtDays);
        s.CashFloat = double.IsNaN(CashFloat) ? 0 : Math.Max(0, (long)CashFloat);
        var p = settings.Printing;
        p.ReceiptPrinter = ReceiptPrinter.StartsWith('(') ? null : ReceiptPrinter;
        p.DocumentPrinter = DocumentPrinter.StartsWith('(') ? null : DocumentPrinter;
        p.DefaultInvoicePaper = DefaultA5 ? PaperSize.A5 : PaperSize.K80;
        b.Folder = string.IsNullOrWhiteSpace(BackupFolder) ? @"C:\HardwareHub\Backup" : BackupFolder.Trim();
        b.KeepDays = Math.Max(1, (int)BackupKeepDays);
        b.IntervalHours = Math.Max(1, (int)BackupIntervalHours);
        await useCases.SendAsync(new SaveStoreSettingsCommand(s, b));
        settings.SavePrinting();
        settings.Apply(await api.GetStoreAsync());
        MarkClean();
        InfoMessage = "Đã lưu cài đặt.";
    });

    [RelayCommand]
    private Task BackupNowAsync() => RunAsync(async () =>
    {
        if (!CanBackup) { ErrorMessage = "Chưa được admin cấp quyền sao lưu."; return; }
        await using var scope = scopes.CreateAsyncScope();
        var info = await scope.ServiceProvider.GetRequiredService<IBackupService>().BackupAsync(default);
        await LoadBackupsAsync();
        InfoMessage = $"Đã sao lưu: {info.Path} ({info.SizeBytes / 1024:N0} KB).";
    });

    [RelayCommand]
    private Task OpenBackupFolderAsync() => RunAsync(async () =>
    {
        var folder = (await useCases.QueryAsync(new GetStoreSettingsQuery())).Backup.Folder;
        Directory.CreateDirectory(folder);
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(folder) { UseShellExecute = true });
    });

    [RelayCommand]
    private void NewUser()
    {
        // Luôn xóa trắng form, kể cả khi đang ở form thêm mới (SelectedUser đã null thì không có sự kiện đổi)
        if (SelectedUser is null) OnSelectedUserChanged(null); else SelectedUser = null;
        ErrorMessage = null;
    }

    [RelayCommand]
    private Task SaveUserAsync() => RunAsync(async () =>
    {
        var roles = RoleOwner ? Role.Owner | _presetRole : _presetRole;
        var granted = RoleOwner ? null : AllPermissionItems.Where(i => i.IsChecked).Select(i => i.Permission).ToList();
        if (granted is { Count: 0 }) { ErrorMessage = "Tick ít nhất một tính năng người này được dùng."; return; }
        var id = await useCases.SendAsync(new SaveUserCommand(SelectedUser?.User.Id, Username, DisplayName, roles, (decimal)MaxDiscount, UserActive,
            string.IsNullOrEmpty(Password) ? null : Password, granted));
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
        await api.ChangePasswordAsync(CurrentPassword, NewPassword);
        CurrentPassword = NewPassword = "";
        InfoMessage = "Đã đổi mật khẩu.";
    });

    private static string? Empty(string s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}
