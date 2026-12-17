namespace HardwareHub.Domain.Identity;

/// <summary>Một người có thể giữ nhiều vai trò (dì vừa là chủ vừa bán hàng).</summary>
[Flags]
public enum Role
{
    None = 0,
    Owner = 1,     // Chủ cửa hàng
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
        ],
        [Role.Cashier] = [Permission.SellAtCounter, Permission.SellOnCredit, Permission.CollectDebt, Permission.ManageShift],
        [Role.Warehouse] = [Permission.ReceiveGoods, Permission.AdjustStock],
        [Role.Driver] = [],
    };

    public static bool Has(Role roles, Permission permission) =>
        Map.Where(kv => roles.HasFlag(kv.Key)).Any(kv => kv.Value.Contains(permission));
}
