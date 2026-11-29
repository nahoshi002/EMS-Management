using Ems.BuildingBlocks.Application.Security;
using Ems.BuildingBlocks.Infrastructure.Persistence.SharedTables;
using Ems.Modules.Security.Application.Roles;
using Ems.Modules.Security.Application.Users;
using Ems.Modules.Security.Contracts;
using Ems.Modules.Security.Domain;
using Ems.Modules.Security.Domain.Permissions;
using Ems.Modules.Security.Domain.Roles;
using Ems.Modules.Security.Domain.Users;
using Ems.Modules.Security.Infrastructure.Persistence;
using Ems.SharedKernel.Results;
using Ems.UnitTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Ems.UnitTests.Security;

public sealed class SecurityUseCaseTests : IDisposable
{
    private readonly TestApp _app = new();

    private async Task<UserDto> CreateUser(string login, Guid? employeeId = null) =>
        (await _app.Send(new CreateUserCommand(login, "Employee", employeeId, null))).Value;

    private async Task<Guid> CreateEmployee(string code) =>
        (await _app.Send(new Ems.Modules.HumanResource.Application.Employees.CreateEmployeeCommand(
            code, $"Nhân viên {code}", null, null, null, null, null))).Value.Id;

    [Fact]
    public async Task Account_must_link_to_existing_employee_of_company()
    {
        var result = await _app.Send(new CreateUserCommand("nv01", "Employee", Guid.NewGuid(), null));
        Assert.Equal("EMPLOYEE_REFERENCE_NOT_FOUND", result.Error.Code);
    }

    [Fact]
    public async Task FR_IAM_001_employee_cannot_have_two_active_accounts()
    {
        var employee = await CreateEmployee("NV01");
        await CreateUser("nv01", employee);

        var second = await _app.Send(new CreateUserCommand("nv01b", "Employee", employee, null));

        Assert.Equal("IAM_EMPLOYEE_HAS_ACTIVE_USER", second.Error.Code);
    }

    [Fact]
    public async Task Login_name_must_be_unique_in_company()
    {
        await CreateUser("nv01");
        var duplicate = await _app.Send(new CreateUserCommand("nv01", "Partner", null, null));
        Assert.Equal("IAM_USER_DUPLICATE_LOGIN", duplicate.Error.Code);
    }

    [Fact]
    public async Task Invalid_user_type_returns_400()
    {
        var result = await _app.Send(new CreateUserCommand("nv01", "Robot", null, null));
        Assert.Equal(ErrorType.Validation, result.Error.Type);
        Assert.True(result.Error.FieldErrors!.ContainsKey("type"));
    }

    [Fact]
    public async Task SQ00_FR_IAM_007_lock_writes_user_revocation_audit_and_outbox_together()
    {
        var user = await CreateUser("nv01");

        var locked = await _app.Send(new LockUserCommand(user.Id, Convert.FromBase64String(user.RowVersion), "Nghỉ việc"));

        Assert.Equal("Locked", locked.Value.Status);
        await _app.Sec(async db =>
        {
            var revocation = await db.SessionRevocations.SingleAsync();
            Assert.Equal(_app.Clock.Now, revocation.RevokedAt);

            var outbox = await db.OutboxEvents.SingleAsync();
            Assert.Equal(OutboxStates.Pending, outbox.State);
            Assert.Equal("User", outbox.SourceType);
            Assert.Equal(user.Id, outbox.SourceId);
            Assert.Contains("UserLockedEvent", outbox.Payload);

            Assert.Contains(await db.AuditLogs.ToListAsync(), a => a.ResourceType == "Session_Revocation" && a.Action == "Create");
            return 0;
        });
    }

    [Fact]
    public async Task NFR_SEC_002_tokens_issued_before_revocation_are_rejected()
    {
        var user = await CreateUser("nv01");
        var issuedBefore = _app.Clock.Now.AddMinutes(-5);

        var locked = await _app.Send(new LockUserCommand(user.Id, Convert.FromBase64String(user.RowVersion), "Khóa"));

        Assert.Equal(SessionValidationResult.UserLocked, await ValidateSession(user.Id, issuedBefore));

        _app.Clock.Now = _app.Clock.Now.AddMinutes(1);
        await _app.Send(new UnlockUserCommand(user.Id, Convert.FromBase64String(locked.Value.RowVersion)));

        Assert.Equal(SessionValidationResult.SessionRevoked, await ValidateSession(user.Id, issuedBefore));
        Assert.Equal(SessionValidationResult.Valid, await ValidateSession(user.Id, _app.Clock.Now));
        Assert.Equal(SessionValidationResult.UserNotFound, await ValidateSession(Guid.NewGuid(), _app.Clock.Now));
    }

    [Fact]
    public void KT01_temporary_passwords_are_12_random_characters_that_always_meet_the_policy()
    {
        var generated = Enumerable.Range(0, 500).Select(_ => Ems.Modules.Security.Application.Credentials.TemporaryPasswordGenerator.Generate()).ToList();
        Assert.All(generated, p =>
        {
            Assert.Equal(12, p.Length);
            Assert.Null(UserCredential.CheckStrength(p));
            Assert.Contains(p, char.IsLower);
            Assert.Contains(p, char.IsDigit);
        });
        Assert.Equal(generated.Count, generated.Distinct().Count());
    }

    [Fact]
    public async Task KT01_issuing_a_temporary_password_forces_a_change_and_clears_the_failure_lock()
    {
        var user = await CreateUser("nv01");
        var first = await _app.Send(new Ems.Modules.Security.Application.Credentials.IssueTemporaryPasswordCommand(user.Id));
        Assert.True(first.IsSuccess);
        Assert.Equal("nv01", first.Value.LoginName);

        await _app.WithScope(async sp =>
        {
            var db = sp.GetRequiredService<SecurityDbContext>();
            var credential = await db.UserCredentials.SingleAsync(c => c.UserId == user.Id);
            Assert.Equal("test-hash:" + first.Value.Password, credential.PasswordHash); // chỉ lưu mã băm
            for (var i = 0; i < 5; i++) credential.RecordFailure(_app.Clock.Now);
            await db.SaveChangesAsync();
            return 0;
        });

        var second = await _app.Send(new Ems.Modules.Security.Application.Credentials.IssueTemporaryPasswordCommand(user.Id));
        Assert.NotEqual(first.Value.Password, second.Value.Password);
        var after = await _app.WithScope(sp => sp.GetRequiredService<SecurityDbContext>().UserCredentials.AsNoTracking().SingleAsync(c => c.UserId == user.Id));
        Assert.True(after.MustChange);
        Assert.False(after.IsLocked(_app.Clock.Now));
        Assert.Equal(0, after.LockLevel);

        Assert.Equal(ErrorType.NotFound,
            (await _app.Send(new Ems.Modules.Security.Application.Credentials.IssueTemporaryPasswordCommand(Guid.NewGuid()))).Error.Type);
    }

    [Fact]
    public async Task Person_search_returns_only_active_internal_accounts_with_display_names()
    {
        // ui-gaps 2026-11-22: ô chọn người phụ trách khi không có IAM.User.Read – tìm theo mã/họ tên NV hoặc tên đăng nhập.
        var employee = await CreateEmployee("NV777");
        await CreateUser("tk.noi", employee);
        var locked = await CreateUser("tk.nghi");
        await _app.Send(new LockUserCommand(locked.Id, Convert.FromBase64String(locked.RowVersion), "Nghỉ việc"));
        await _app.Send(new CreateUserCommand("tk.doitac", "Partner", null, null));

        var byEmployee = (await _app.Send(new Ems.Modules.HumanResource.Application.Personnel.SearchPersonNamesQuery("NV777"))).Value;
        var byLogin = (await _app.Send(new Ems.Modules.HumanResource.Application.Personnel.SearchPersonNamesQuery("tk."))).Value;
        var tooShort = (await _app.Send(new Ems.Modules.HumanResource.Application.Personnel.SearchPersonNamesQuery("t"))).Value;

        Assert.Equal(["NV777 – Nhân viên NV777"], byEmployee.Select(p => p.Name));
        Assert.Equal(["NV777 – Nhân viên NV777"], byLogin.Select(p => p.Name)); // không có tài khoản bị khóa, không có tài khoản cổng Partner
        Assert.Empty(tooShort);
    }

    private Task<SessionValidationResult> ValidateSession(Guid userId, DateTimeOffset issuedAt) =>
        _app.WithScope(sp => sp.GetRequiredService<ISecurityModuleApi>().ValidateSessionAsync(userId, _app.User.CompanyId, issuedAt));

    [Fact]
    public async Task Cross_module_department_scope_must_exist_in_organization()
    {
        var user = await CreateUser("nv01");
        var role = (await _app.Send(new CreateRoleCommand("MAN", "Quản lý đơn vị"))).Value;

        var result = await _app.Send(new AssignUserRoleCommand(user.Id, role.Id, "Department", Guid.NewGuid(), null, null));

        Assert.Equal(ErrorType.BusinessRule, result.Error.Type);
        Assert.Equal("DEPARTMENT_REFERENCE_NOT_FOUND", result.Error.Code);
    }

    /// <summary>Tách nhiệm vụ (chốt 2026-11-12, BR-IAM-02): quản trị không tự gán vai trò cho mình, không sửa quyền của vai trò mình đang giữ.</summary>
    [Fact]
    public async Task BR_IAM_02_admin_cannot_grant_roles_or_permissions_to_themselves()
    {
        var me = await CreateUser("qt01");
        var role = (await _app.Send(new CreateRoleCommand("PAY", "Tiền lương"))).Value;
        var otherAdmin = _app.User.UserId;

        _app.User.UserId = me.Id;
        Assert.Equal("IAM_SELF_GRANT_FORBIDDEN", (await _app.Send(new AssignUserRoleCommand(me.Id, role.Id, "Company", null, null, null))).Error.Code);

        _app.User.UserId = otherAdmin; // quản trị khác gán được
        Assert.True((await _app.Send(new AssignUserRoleCommand(me.Id, role.Id, "Company", null, null, null))).IsSuccess);

        _app.User.UserId = me.Id; // đang giữ vai trò → không tự thêm quyền vào vai trò đó
        Assert.Equal("IAM_SELF_GRANT_FORBIDDEN", (await _app.Send(new SetRolePermissionsCommand(role.Id, []))).Error.Code);
        _app.User.UserId = otherAdmin;
        Assert.True((await _app.Send(new SetRolePermissionsCommand(role.Id, []))).IsSuccess);
    }

    [Fact]
    public async Task Set_role_permissions_adds_and_removes_with_audit()
    {
        var role = (await _app.Send(new CreateRoleCommand("HR", "Nhân sự"))).Value;
        var (p1, p2) = await _app.Sec(async db =>
        {
            var a = Permission.Create(_app.User.CompanyId, "ORG.Department.Read", "Department", "Read", null);
            var b = Permission.Create(_app.User.CompanyId, "ORG.Position.Read", "Position", "Read", null);
            db.Permissions.AddRange(a, b);
            await db.SaveChangesAsync();
            return (a.Id, b.Id);
        });

        await _app.Send(new SetRolePermissionsCommand(role.Id, [new RolePermissionItem(p1, "Company"), new RolePermissionItem(p2, "Company")]));
        var after = await _app.Send(new SetRolePermissionsCommand(role.Id, [new RolePermissionItem(p2, "Company")]));

        Assert.Equal("ORG.Position.Read", Assert.Single(after.Value.Permissions).PermissionCode);
        Assert.Contains(await _app.Sec(db => db.AuditLogs.ToListAsync()), a => a.ResourceType == "Role_Permission" && a.Action == "Delete");
    }

    public void Dispose() => _app.Dispose();
}

/// <summary>BR-IAM-01 với PermissionService thật: mặc định từ chối, cần đủ mọi lớp điều kiện.</summary>
public sealed class PermissionServiceTests : IDisposable
{
    private readonly TestApp _app = new(useRealPermissionService: true);

    private async Task<(User User, Role Role, UserRole UserRole)> Seed(DateTimeOffset? effectiveTo = null)
    {
        return await _app.Sec(async db =>
        {
            var companyId = _app.User.CompanyId;
            var user = User.Create(companyId, "nv01", UserType.Employee, null, null);
            var role = Role.Create(companyId, "HR", "Nhân sự");
            var permission = Permission.Create(companyId, "ORG.Department.Read", "Department", "Read", null);
            db.AddRange(user, role, permission);
            var userRole = UserRole.Create(companyId, user.Id, role.Id, RoleScopeType.Company, null, _app.Clock.Now.AddDays(-1), effectiveTo);
            db.AddRange(RolePermission.Create(companyId, role.Id, permission.Id, "Company"), userRole);
            await db.SaveChangesAsync();
            _app.User.UserId = user.Id;
            return (user, role, userRole);
        });
    }

    private Task<bool> Has(string code) =>
        _app.WithScope(sp => sp.GetRequiredService<IPermissionService>().HasPermissionAsync(code));

    [Fact]
    public async Task Granted_permission_through_effective_role()
    {
        await Seed();
        Assert.True(await Has("ORG.Department.Read"));
        Assert.False(await Has("ORG.Department.Create")); // chưa cấp → từ chối
    }

    [Fact]
    public async Task Expired_user_role_grants_nothing()
    {
        await Seed(effectiveTo: _app.Clock.Now);
        Assert.False(await Has("ORG.Department.Read"));
    }

    [Fact]
    public async Task Inactive_role_grants_nothing()
    {
        var seeded = await Seed();
        await _app.Sec(async db =>
        {
            (await db.Roles.SingleAsync(r => r.Id == seeded.Role.Id)).ChangeStatus(RoleStatus.Inactive);
            return await db.SaveChangesAsync();
        });
        Assert.False(await Has("ORG.Department.Read"));
    }

    [Fact]
    public async Task Locked_user_grants_nothing()
    {
        var seeded = await Seed();
        await _app.Sec(async db =>
        {
            var user = await db.Users.SingleAsync(u => u.Id == seeded.User.Id);
            db.SessionRevocations.Add(user.Lock("Khóa", _app.Clock.Now));
            return await db.SaveChangesAsync();
        });
        Assert.False(await Has("ORG.Department.Read"));
    }

    [Fact]
    public async Task Other_company_roles_are_invisible()
    {
        await Seed();
        _app.User.CompanyId = Guid.NewGuid();
        Assert.False(await Has("ORG.Department.Read"));
    }

    public void Dispose() => _app.Dispose();
}
