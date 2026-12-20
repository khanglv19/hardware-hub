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
    Driver = 16,   // Giao hàng
}

public enum Permission
{
    SellAtCounter,
    SellOnCredit,
    ApproveOverLimitDiscount,
    ApproveOverCreditLimit,
    CancelCompletedInvoice,
    ManageProducts,
    ChangePrices,
    ViewCostAndProfit,
    ReceiveGoods,
    CollectDebt,
    WriteOffDebt,
    ManageShift,
    ConfirmShift,
    AdjustStock,
    ViewReports,
    ImportData,
    ManageUsers,
    ApproveStockCount,
    ManageDeliveries,
    // Thêm sau: giữ đúng thứ tự vì quyền của từng người lưu theo số thứ tự
    ViewInvoices,
    ManageQuotations,
    ProcessReturns,
    ManageCustomers,
    ManageSuppliers,
    ManageSettings,  // Cài đặt cửa hàng, máy in
    ManageBackup,    // Sao lưu dữ liệu
    ViewAuditLog,    // Xem nhật ký thao tác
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
            Permission.ViewReports, Permission.ImportData, Permission.ManageDeliveries,
            Permission.ViewInvoices, Permission.ManageQuotations, Permission.ProcessReturns, Permission.ManageCustomers, Permission.ManageSuppliers,
        ],
        [Role.Cashier] =
        [
            Permission.SellAtCounter, Permission.SellOnCredit, Permission.CollectDebt, Permission.ManageShift, Permission.ManageDeliveries,
            Permission.ViewInvoices, Permission.ManageQuotations, Permission.ProcessReturns, Permission.ManageCustomers,
        ],
        [Role.Warehouse] = [Permission.ReceiveGoods, Permission.AdjustStock, Permission.ManageDeliveries, Permission.ManageSuppliers],
        [Role.Driver] = [Permission.ManageDeliveries],
    };

    public static bool Has(Role roles, Permission permission) =>
        Map.Where(kv => roles.HasFlag(kv.Key)).Any(kv => kv.Value.Contains(permission));

    /// <summary>Các quyền mẫu của vai trò (dùng khi admin chọn mẫu rồi tick thêm/bớt).</summary>
    public static IReadOnlyList<Permission> Of(Role roles) => Enum.GetValues<Permission>().Where(p => Has(roles, p)).ToList();

    public static long ToMask(IEnumerable<Permission> permissions) => permissions.Aggregate(0L, (m, p) => m | (1L << (int)p));

    public static IReadOnlyList<Permission> FromMask(long mask) => Enum.GetValues<Permission>().Where(p => (mask & (1L << (int)p)) != 0).ToList();
}
