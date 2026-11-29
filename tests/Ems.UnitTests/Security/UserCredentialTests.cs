using Ems.Modules.Security.Domain;
using Ems.Modules.Security.Domain.Users;

namespace Ems.UnitTests.Security;

/// <summary>
/// KT-01 (chốt 2026-11-22): chính sách mật khẩu tài khoản EMS – độ mạnh, khóa tăng dần 5/10/15/30/60 phút rồi cảnh báo và khóa vĩnh viễn,
/// buộc đổi lần đầu, hết hạn 180 ngày và báo trước 15 ngày.
/// </summary>
public sealed class UserCredentialTests
{
    private static readonly DateTimeOffset T0 = new(2026, 11, 22, 1, 0, 0, TimeSpan.Zero);

    private static UserCredential New() => UserCredential.Issue(Guid.NewGuid(), Guid.NewGuid(), "hash", T0);

    [Theory]
    [InlineData("Abc!234", "TooShort")]       // 7 ký tự
    [InlineData("abcdef!1", "NoUppercase")]
    [InlineData("Abcdefg1", "NoSpecial")]
    [InlineData("Abcdefg!", null)]
    [InlineData("Mật-Khẩu1", null)]           // dấu gạch là ký tự đặc biệt, chữ hoa có dấu vẫn tính
    public void Password_strength_follows_the_policy(string password, string? expected)
    {
        var error = UserCredential.CheckStrength(password);
        var name = error is null ? null
            : error == CredentialErrors.TooShort ? "TooShort" : error == CredentialErrors.NoUppercase ? "NoUppercase" : "NoSpecial";
        Assert.Equal(expected, name);
    }

    [Fact]
    public void Five_failures_lock_5_minutes_then_each_failure_after_expiry_escalates_10_15_30_60_then_warning_then_permanent()
    {
        var c = New();
        var now = T0;
        for (var i = 1; i <= 4; i++)
        {
            var o = c.RecordFailure(now);
            Assert.Equal((FailureKind.Counted, 5 - i), (o.Kind, o.RemainingAttempts));
        }
        var first = c.RecordFailure(now);
        Assert.Equal((FailureKind.Locked, now.AddMinutes(5)), (first.Kind, first.LockedUntil));
        Assert.True(c.IsLocked(now.AddMinutes(4)));
        Assert.False(c.IsLocked(now.AddMinutes(5)));

        foreach (var minutes in new[] { 10, 15, 30, 60 })
        {
            now = c.LockedUntil!.Value; // hết khóa
            Assert.False(c.AtFinalWarning);
            var o = c.RecordFailure(now); // một lần sai sau khi hết khóa → bậc kế tiếp
            Assert.Equal((FailureKind.Locked, now.AddMinutes(minutes)), (o.Kind, o.LockedUntil));
        }

        now = c.LockedUntil!.Value;
        Assert.True(c.AtFinalWarning); // trang đăng nhập cảnh báo
        Assert.Equal(FailureKind.LockPermanently, c.RecordFailure(now).Kind);
    }

    [Fact]
    public void Successful_login_or_admin_unlock_resets_the_lock_ladder()
    {
        var c = New();
        for (var i = 0; i < 5; i++) c.RecordFailure(T0);
        var after = c.LockedUntil!.Value;
        c.RecordFailure(after); // bậc 2
        c.RecordSuccess(c.LockedUntil!.Value);
        Assert.Equal((0, 0, (DateTimeOffset?)null), (c.FailedCount, c.LockLevel, c.LockedUntil));
        Assert.Equal(FailureKind.Counted, c.RecordFailure(T0.AddHours(2)).Kind); // lại đếm từ đầu

        for (var i = 0; i < 4; i++) c.RecordFailure(T0.AddHours(2));
        c.ClearLock();
        Assert.False(c.IsLocked(T0.AddHours(2)));
        Assert.Equal(0, c.LockLevel);
    }

    [Fact]
    public void Must_change_at_first_login_and_after_temporary_password_and_after_180_days_with_15_days_warning()
    {
        var c = New();
        Assert.True(c.RequiresChange(T0)); // lần đầu
        c.ChangePassword("hash2", T0);
        Assert.False(c.RequiresChange(T0));

        Assert.Null(c.DaysUntilExpiry(T0.AddDays(164)));
        Assert.Equal(15, c.DaysUntilExpiry(T0.AddDays(165)));
        Assert.Equal(1, c.DaysUntilExpiry(T0.AddDays(179.5)));
        Assert.False(c.RequiresChange(T0.AddDays(179.9)));
        Assert.True(c.RequiresChange(T0.AddDays(180)));
        Assert.Null(c.DaysUntilExpiry(T0.AddDays(181))); // đã hết hạn: buộc đổi, không chỉ cảnh báo

        for (var i = 0; i < 5; i++) c.RecordFailure(T0);
        c.ResetTemporary("temp", T0.AddDays(1));
        Assert.True(c.RequiresChange(T0.AddDays(1)));
        Assert.False(c.IsLocked(T0.AddDays(1)));
    }
}
