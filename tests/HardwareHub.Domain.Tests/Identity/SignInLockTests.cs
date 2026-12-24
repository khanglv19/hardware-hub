using HardwareHub.Domain.Identity;

namespace HardwareHub.Domain.Tests.Identity;

public class SignInLockTests
{
    private static readonly DateTime Now = new(2026, 12, 24, 9, 0, 0);
    private static User NewUser() => User.Create("lan", "Lan", "hash", Role.Cashier);

    [Fact]
    public void Five_wrong_passwords_lock_the_account_for_fifteen_minutes()
    {
        var user = NewUser();
        for (var i = 0; i < 4; i++) user.RecordFailedSignIn(Now);
        user.IsLockedAt(Now).ShouldBeFalse();

        user.RecordFailedSignIn(Now);
        user.IsLockedAt(Now.AddMinutes(14)).ShouldBeTrue();
        user.IsLockedAt(Now.AddMinutes(15)).ShouldBeFalse();
    }

    [Fact]
    public void Counting_restarts_after_the_lock_ends_or_the_password_is_reset()
    {
        var user = NewUser();
        for (var i = 0; i < 5; i++) user.RecordFailedSignIn(Now);
        user.RecordFailedSignIn(Now.AddMinutes(20));
        user.IsLockedAt(Now.AddMinutes(20)).ShouldBeFalse();
        user.FailedSignIns.ShouldBe(1);

        for (var i = 0; i < 4; i++) user.RecordFailedSignIn(Now.AddMinutes(20));
        user.ChangePassword("new-hash");
        user.IsLockedAt(Now.AddMinutes(20)).ShouldBeFalse();
    }
}
