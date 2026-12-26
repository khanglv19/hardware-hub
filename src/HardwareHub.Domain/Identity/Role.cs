namespace HardwareHub.Domain.Identity;

/// <summary>Một người có thể giữ nhiều vai trò (dì vừa là chủ vừa bán hàng).</summary>
[Flags]
public enum Role
{
    None = 0,
    Owner = 1,     // Quản trị (admin): toàn quyền, tạo người dùng và cấp quyền
    Manager = 2,   // Quản lý / người nhà
    Cashier = 4,   // Thu ngân / bán hàng
    Warehouse = 8, // Thủ kho / bốc xếp
}

/// <summary>Quyền lưu theo số bit của từng người dùng: giữ nguyên số, không đánh lại khi bỏ quyền.</summary>
public enum Permission
{
    SellAtCounter = 0,
    SellOnCredit = 1,
    ApproveOverLimitDiscount = 2, // Không còn dùng: quầy bán đúng giá hệ thống
    ApproveOverCreditLimit = 3,
    CancelCompletedInvoice = 4,
    ManageProducts = 5,
    ChangePrices = 6,
    ViewCostAndProfit = 7,
    ReceiveGoods = 8,
    CollectDebt = 9,
    WriteOffDebt = 10,
    ManageShift = 11,
    ConfirmShift = 12,
    AdjustStock = 13,
    ViewReports = 14,
    ImportData = 15,
    ManageUsers = 16,
    ApproveStockCount = 17,
    // 18: Giao hàng, 20: Báo giá (đã bỏ)
    ViewInvoices = 19,
    ProcessReturns = 21,
    ManageCustomers = 22,
    ManageSuppliers = 23,
    ManageSettings = 24,  // Cài đặt cửa hàng, máy in
    ManageBackup = 25,    // Sao lưu dữ liệu
    ViewAuditLog = 26,    // Xem nhật ký thao tác
}

/// <summary>Bảng phân quyền theo vai trò, đúng như mục "Vai trò người dùng và phân quyền" trong tài liệu nghiệp vụ.</summary>
public static class RolePermissions
{
    private static readonly Dictionary<Role, Permission[]> Map = new()
    {
        [Role.Owner] = Enum.GetValues<Permission>(),
        [Role.Manager] =
        [
            Permission.SellAtCounter, Permission.SellOnCredit, Permission.ManageProducts, Permission.ChangePrices,
            Permission.ReceiveGoods, Permission.CollectDebt, Permission.ManageShift, Permission.AdjustStock,
            Permission.ViewReports, Permission.ImportData,
            Permission.ViewInvoices, Permission.ProcessReturns, Permission.ManageCustomers, Permission.ManageSuppliers,
        ],
        [Role.Cashier] =
        [
            Permission.SellAtCounter, Permission.SellOnCredit, Permission.CollectDebt, Permission.ManageShift,
            Permission.ViewInvoices, Permission.ProcessReturns,
        ],
        [Role.Warehouse] = [Permission.ReceiveGoods, Permission.AdjustStock, Permission.ManageSuppliers],
    };

    public static bool Has(Role roles, Permission permission) =>
        Map.Where(kv => roles.HasFlag(kv.Key)).Any(kv => kv.Value.Contains(permission));

    /// <summary>Các quyền mẫu của vai trò (dùng khi admin chọn mẫu rồi tick thêm/bớt).</summary>
    public static IReadOnlyList<Permission> Of(Role roles) => Enum.GetValues<Permission>().Where(p => Has(roles, p)).ToList();

    public static long ToMask(IEnumerable<Permission> permissions) => permissions.Aggregate(0L, (m, p) => m | (1L << (int)p));

    public static IReadOnlyList<Permission> FromMask(long mask) => Enum.GetValues<Permission>().Where(p => (mask & (1L << (int)p)) != 0).ToList();
}
