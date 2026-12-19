using HardwareHub.Domain.Common;
using HardwareHub.Domain.Identity;

namespace HardwareHub.Domain.Tests.Identity;

public class UserPermissionTests
{
    [Fact]
    public void Admin_can_do_everything_and_others_follow_granted_features()
    {
        var admin = User.Create("admin", "Administrator", "hash", Role.Owner);
        Enum.GetValues<Permission>().ShouldAllBe(p => admin.Can(p));

        var cashier = User.Create("thu", "Thu ngân", "hash", Role.Cashier);
        cashier.Can(Permission.SellAtCounter).ShouldBeTrue(); // chưa cấp riêng: theo vai trò mẫu
        cashier.Can(Permission.ViewReports).ShouldBeFalse();

        cashier.GrantPermissions([Permission.SellAtCounter, Permission.ViewReports]);
        cashier.Can(Permission.ViewReports).ShouldBeTrue();
        cashier.Can(Permission.SellOnCredit).ShouldBeFalse();
        cashier.Permissions.ShouldBe([Permission.SellAtCounter, Permission.ViewReports]);
        cashier.Can(Permission.ManageUsers).ShouldBeFalse();

        cashier.Deactivate();
        cashier.Can(Permission.SellAtCounter).ShouldBeFalse();
        Should.Throw<DomainException>(() => cashier.GrantPermissions([]));
    }

    [Fact]
    public void Permission_mask_round_trips_including_newer_features()
    {
        Permission[] set = [Permission.SellAtCounter, Permission.ManageSuppliers, Permission.ProcessReturns];
        RolePermissions.FromMask(RolePermissions.ToMask(set)).OrderBy(p => p).ShouldBe(set.OrderBy(p => p));
    }
}
