using Ems.BuildingBlocks.Application.Security;
using Ems.Modules.Security.Application.Services;
using Ems.Modules.Security.Contracts;
using Ems.Modules.Security.Domain;
using Ems.Modules.Security.Domain.Permissions;
using Ems.Modules.Security.Domain.Roles;
using Ems.Modules.Security.Domain.Users;
using Ems.UnitTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Ems.UnitTests.Security;

/// <summary>
/// Bộ nhớ tạm quyền 60 giây (chốt 2026-11-29) – ca P1–P8 trong kế hoạch: giữ quyền đã giải, nhưng xóa ngay khi bảng quyền / gán vai trò / phân công
/// đổi; khóa tài khoản và thu hồi phiên luôn có hiệu lực ngay (kiểm tra phiên không dùng bộ nhớ tạm).
/// </summary>
public sealed class PermissionCacheTests : IDisposable
{
    private readonly TestApp _app = new(useRealPermissionService: true, configure: s =>
    {
        s.AddMemoryCache();
        s.Configure<PermissionCacheOptions>(o => o.PermissionCacheSeconds = 60);
    });

    private const string Read = "ORG.Department.Read";

    private Task<(User User, Role Role, Permission Permission, UserRole UserRole)> Seed(DateTimeOffset? effectiveTo = null) =>
        _app.Sec(async db =>
        {
            var companyId = _app.User.CompanyId;
            var user = User.Create(companyId, "nv01", UserType.Employee, null, null);
            var role = Role.Create(companyId, "HR", "Nhân sự");
            var permission = Permission.Create(companyId, Read, "Department", "Read", null);
            db.AddRange(user, role, permission);
            var userRole = UserRole.Create(companyId, user.Id, role.Id, RoleScopeType.Company, null, _app.Clock.Now.AddDays(-1), effectiveTo);
            db.AddRange(RolePermission.Create(companyId, role.Id, permission.Id, "Company"), userRole);
            await db.SaveChangesAsync();
            _app.User.UserId = user.Id;
            return (user, role, permission, userRole);
        });

    private Task<bool> Has(string code) => _app.WithScope(sp => sp.GetRequiredService<IPermissionService>().HasPermissionAsync(code));

    private int Loads => _app.WithScope(sp => Task.FromResult(sp.GetRequiredService<PermissionCache>().Loads)).Result;

    [Fact]
    public async Task P1_second_call_within_lifetime_does_not_reload()
    {
        await Seed();
        var before = Loads;
        Assert.True(await Has(Read));
        Assert.True(await Has(Read));
        Assert.True(await Has("ORG.Department.Read"));
        Assert.Equal(before + 1, Loads);
    }

    [Fact]
    public async Task P2_ending_the_role_applies_on_the_next_call()
    {
        var seed = await Seed();
        Assert.True(await Has(Read));
        await _app.Sec(async db =>
        {
            var userRole = await db.UserRoles.SingleAsync(r => r.Id == seed.UserRole.Id);
            userRole.End(_app.Clock.Now);
            return await db.SaveChangesAsync();
        });
        Assert.False(await Has(Read));
    }

    [Fact]
    public async Task P3_removing_a_permission_from_the_role_applies_to_everyone_on_the_next_call()
    {
        var seed = await Seed();
        Assert.True(await Has(Read));
        await _app.Sec(async db =>
        {
            db.RolePermissions.Remove(await db.RolePermissions.SingleAsync(rp => rp.RoleId == seed.Role.Id));
            return await db.SaveChangesAsync();
        });
        Assert.False(await Has(Read));
    }

    [Fact]
    public async Task P4_P5_lock_and_session_revocation_take_effect_immediately()
    {
        var seed = await Seed();
        Assert.True(await Has(Read)); // quyền đang được giữ trong bộ nhớ tạm
        var issued = _app.Clock.Now.AddMinutes(-5);
        Task<SessionValidationResult> Validate() =>
            _app.WithScope(sp => sp.GetRequiredService<ISecurityModuleApi>().ValidateSessionAsync(seed.User.Id, _app.User.CompanyId, issued));
        Assert.Equal(SessionValidationResult.Valid, await Validate());

        await _app.Sec(async db =>
        {
            var user = await db.Users.SingleAsync(u => u.Id == seed.User.Id);
            db.SessionRevocations.Add(user.Lock("Nghỉ việc", _app.Clock.Now));
            return await db.SaveChangesAsync();
        });
        Assert.Equal(SessionValidationResult.UserLocked, await Validate()); // P4: khóa → từ chối ngay
        Assert.False(await Has(Read));

        await _app.Sec(async db =>
        {
            (await db.Users.SingleAsync(u => u.Id == seed.User.Id)).Unlock();
            return await db.SaveChangesAsync();
        });
        Assert.Equal(SessionValidationResult.SessionRevoked, await Validate()); // P5: phiên cấp trước lúc thu hồi vẫn bị từ chối
    }

    [Fact]
    public async Task P6_assignment_change_invalidates_the_company_cache()
    {
        await Seed();
        Assert.True(await Has(Read));
        var before = Loads;
        // Phân công đổi (phạm vi "Tối đa trong đơn vị" phụ thuộc đơn vị chính) – lưu ở phân hệ HR.
        _app.WithScope(sp =>
        {
            foreach (var listener in sp.GetServices<Ems.BuildingBlocks.Application.Persistence.IEntityChangeListener>())
                listener.OnSaved([new("EmployeeAssignment", _app.User.CompanyId)]);
            return Task.FromResult(0);
        }).Wait();
        Assert.True(await Has(Read));
        Assert.Equal(before + 1, Loads);
    }

    [Fact]
    public async Task P7_role_expiring_by_date_is_honoured_after_the_lifetime()
    {
        using var app = new TestApp(useRealPermissionService: true, configure: s =>
        {
            s.AddMemoryCache();
            s.Configure<PermissionCacheOptions>(o => o.PermissionCacheSeconds = 1);
        });
        var userId = await app.Sec(async db =>
        {
            var c = app.User.CompanyId;
            var user = User.Create(c, "nv01", UserType.Employee, null, null);
            var role = Role.Create(c, "HR", "Nhân sự");
            var permission = Permission.Create(c, Read, "Department", "Read", null);
            db.AddRange(user, role, permission);
            db.AddRange(RolePermission.Create(c, role.Id, permission.Id, "Company"),
                UserRole.Create(c, user.Id, role.Id, RoleScopeType.Company, null, app.Clock.Now.AddDays(-1), app.Clock.Now.AddMinutes(1)));
            await db.SaveChangesAsync();
            return user.Id;
        });
        app.User.UserId = userId;
        Task<bool> Granted() => app.WithScope(sp => sp.GetRequiredService<IPermissionService>().HasPermissionAsync(Read));
        Assert.True(await Granted());
        app.Clock.Now = app.Clock.Now.AddMinutes(2); // vai trò hết hiệu lực theo ngày
        await Task.Delay(TimeSpan.FromMilliseconds(1200)); // quá thời gian giữ
        Assert.False(await Granted());
    }

    [Fact]
    public async Task P8_companies_do_not_share_cached_permissions()
    {
        await Seed();
        Assert.True(await Has(Read));
        var mine = _app.User.CompanyId;
        _app.User.CompanyId = Guid.NewGuid(); // cùng mã tài khoản, công ty khác → không dùng bộ nhớ tạm của công ty kia
        Assert.False(await Has(Read));
        _app.User.CompanyId = mine;
        Assert.True(await Has(Read));
    }

    public void Dispose() => _app.Dispose();
}
