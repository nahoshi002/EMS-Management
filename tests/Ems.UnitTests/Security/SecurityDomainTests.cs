using Ems.Modules.Security.Domain;
using Ems.Modules.Security.Domain.Users;
using Ems.SharedKernel.Domain;

namespace Ems.UnitTests.Security;

public class SecurityDomainTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 10, 3, 0, 0, TimeSpan.Zero);

    [Fact]
    public void FR_IAM_007_lock_creates_revocation_and_outbox_event()
    {
        var user = User.Create(Guid.NewGuid(), "nv01", UserType.Employee, Guid.NewGuid(), null);

        var revocation = user.Lock("Nghỉ việc", Now);

        Assert.Equal(UserStatus.Locked, user.Status);
        Assert.Equal(Now, revocation.RevokedAt);
        Assert.Equal("Nghỉ việc", revocation.Reason);
        Assert.IsType<UserLockedEvent>(Assert.Single(user.GetDomainEvents()));
    }

    [Fact]
    public void Locking_locked_user_is_blocked()
    {
        var user = User.Create(Guid.NewGuid(), "nv01", UserType.Employee, null, null);
        user.Lock("Lý do", Now);

        var ex = Assert.Throws<DomainException>(() => user.Lock("Lần 2", Now));
        Assert.Equal("IAM_USER_INVALID_STATUS_TRANSITION", ex.Error.Code);
    }

    [Fact]
    public void Unlocking_active_user_is_blocked()
    {
        var user = User.Create(Guid.NewGuid(), "nv01", UserType.Employee, null, null);
        Assert.Throws<DomainException>(user.Unlock);
    }

    [Fact]
    public void Lock_requires_reason()
    {
        var user = User.Create(Guid.NewGuid(), "nv01", UserType.Employee, null, null);
        Assert.Throws<DomainException>(() => user.Lock("  ", Now));
    }

    [Theory]
    [InlineData(RoleScopeType.Department, false)]
    [InlineData(RoleScopeType.Assigned_Record, false)]
    [InlineData(RoleScopeType.Company, true)]
    [InlineData(RoleScopeType.Self, true)]
    public void FR_IAM_004_scope_id_must_match_scope_type(RoleScopeType scopeType, bool withScopeId)
    {
        Assert.Throws<DomainException>(() => UserRole.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), scopeType,
            withScopeId ? Guid.NewGuid() : null, Now, null));
    }

    [Fact]
    public void UserRole_is_effective_in_half_open_period_and_end_stops_it()
    {
        var userRole = UserRole.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), RoleScopeType.Company, null, Now, Now.AddDays(10));

        Assert.True(userRole.IsEffectiveAt(Now));
        Assert.False(userRole.IsEffectiveAt(Now.AddDays(10)));

        userRole.End(Now.AddDays(1));
        Assert.False(userRole.IsEffectiveAt(Now.AddDays(2)));
        Assert.Throws<DomainException>(() => userRole.End(Now.AddDays(3)));
    }
}
