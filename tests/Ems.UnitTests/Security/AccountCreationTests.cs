using Ems.Modules.HumanResource.Application.Employees;
using Ems.Modules.Security.Application;
using Ems.Modules.Security.Application.Credentials;
using Ems.Modules.Security.Application.Users;
using Ems.Modules.Security.Domain;
using Ems.SharedKernel.Results;
using Ems.UnitTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Ems.UnitTests.Security;

/// <summary>
/// Tạo tài khoản nhân viên kèm mật khẩu ban đầu (chủ dự án chốt 2026-12-10): mật khẩu hệ thống sinh hoặc tự nhập đạt chính sách KT-01, luôn buộc đổi
/// ở lần đăng nhập đầu, không ghi mật khẩu vào nhật ký; cần quyền tạo tài khoản + cấp mật khẩu tạm; một nhân viên một tài khoản đang hoạt động.
/// </summary>
public sealed class AccountCreationTests : IDisposable
{
    private readonly TestApp _app = new();

    public void Dispose() => _app.Dispose();

    private async Task<Guid> Employee(string code) =>
        (await _app.Send(new CreateEmployeeCommand(code, $"Nhân viên {code}", null, null, null, null, null))).Value.Id;

    [Fact]
    public async Task Generated_password_meets_the_policy_is_shown_once_and_must_be_changed()
    {
        var employee = await Employee("NV-TK1");
        var created = await _app.Send(new CreateUserAccountCommand("nv.tk1", employee, AccountPasswordModes.Generate, null));
        Assert.True(created.IsSuccess, created.IsFailure ? created.Error.Message : null);
        var password = created.Value.TemporaryPassword!;
        Assert.Null(UserCredential_CheckStrength(password));
        Assert.Equal(("nv.tk1", "Employee", employee), (created.Value.User.LoginName, created.Value.User.Type, created.Value.User.EmployeeId));

        var credential = await _app.Sec(db => db.UserCredentials.SingleAsync(c => c.UserId == created.Value.User.Id));
        Assert.True(credential.MustChange); // buộc đổi ở lần đăng nhập đầu
        Assert.True(_app.WithScope(sp => Task.FromResult(sp.GetRequiredService<IPasswordHasher>().Verify(credential.PasswordHash, password))).Result);
        // Nhật ký không chứa mật khẩu.
        var audits = await _app.Sys(db => db.AuditLogs.Select(a => a.BeforeAfter ?? "").ToListAsync());
        Assert.DoesNotContain(audits, a => a.Contains(password));
    }

    [Fact]
    public async Task Typed_password_must_meet_the_policy_and_not_contain_the_login()
    {
        var employee = await Employee("NV-TK2");
        foreach (var weak in new[] { "ngan1!", "khongchuhoa1!", "KhongKyTuDacBiet1", "Nv.Tk2@2026" })
        {
            var result = await _app.Send(new CreateUserAccountCommand("nv.tk2", employee, AccountPasswordModes.Manual, weak));
            Assert.True(result.IsFailure, weak);
            Assert.Equal(ErrorType.Validation, result.Error.Type);
        }
        Assert.Equal(0, await _app.Sec(db => db.Users.CountAsync(u => u.LoginName == "nv.tk2")));

        var ok = await _app.Send(new CreateUserAccountCommand("nv.tk2", employee, AccountPasswordModes.Manual, "Benh-Vien#2026"));
        Assert.True(ok.IsSuccess, ok.IsFailure ? ok.Error.Message : null);
        Assert.Null(ok.Value.TemporaryPassword); // người tạo đã biết mật khẩu – không trả lại
        Assert.True(await _app.Sec(db => db.UserCredentials.AnyAsync(c => c.UserId == ok.Value.User.Id && c.MustChange)));
    }

    [Fact]
    public async Task One_active_account_per_employee_unique_login_and_employee_must_exist()
    {
        var employee = await Employee("NV-TK3");
        Assert.True((await _app.Send(new CreateUserAccountCommand("nv.tk3", employee, AccountPasswordModes.Generate, null))).IsSuccess);
        Assert.Equal(SecurityErrors.EmployeeHasActiveUser.Code,
            (await _app.Send(new CreateUserAccountCommand("nv.tk3b", employee, AccountPasswordModes.Generate, null))).Error.Code);
        var other = await Employee("NV-TK4");
        Assert.Equal(SecurityErrors.DuplicateLoginName.Code,
            (await _app.Send(new CreateUserAccountCommand("nv.tk3", other, AccountPasswordModes.Generate, null))).Error.Code);
        // Nhân viên không tồn tại → không tạo.
        Assert.True((await _app.Send(new CreateUserAccountCommand("nv.tk5", Guid.NewGuid(), AccountPasswordModes.Generate, null))).IsFailure);
        Assert.Equal(0, await _app.Sec(db => db.Users.CountAsync(u => u.LoginName == "nv.tk5")));
        Assert.Equal("VALIDATION_FAILED", (await _app.Send(new CreateUserAccountCommand("nv.tk6", other, "Bat_Ky", null))).Error.Code);
    }

    [Fact]
    public async Task Setting_a_password_needs_the_reset_password_permission_too()
    {
        var employee = await Employee("NV-TK7");
        _app.Permissions.Denied.Add(SecurityPermissions.User.ResetPassword);
        var result = await _app.Send(new CreateUserAccountCommand("nv.tk7", employee, AccountPasswordModes.Generate, null));
        Assert.Equal(("IAM_PASSWORD_PERMISSION_REQUIRED", ErrorType.Forbidden), (result.Error.Code, result.Error.Type));
        _app.Permissions.Denied.Add(SecurityPermissions.User.Create);
        Assert.Equal(ErrorType.Forbidden, (await _app.Send(new CreateUserAccountCommand("nv.tk7", employee, AccountPasswordModes.Generate, null))).Error.Type);
        Assert.Equal(0, await _app.Sec(db => db.Users.CountAsync(u => u.LoginName == "nv.tk7")));
    }

    [Fact]
    public async Task Account_creator_finds_employees_by_code_or_name_without_HR_read_permission_AC12()
    {
        var withAccount = await Employee("NV-TC1");
        var without = await Employee("NV-TC2");
        var left = await Employee("NV-TC3");
        Assert.True((await _app.Send(new CreateUserAccountCommand("nv.tc1", withAccount, AccountPasswordModes.Generate, null))).IsSuccess);
        await _app.Hr(async db =>
        {
            var e = await db.Employees.SingleAsync(x => x.Id == left);
            db.Entry(e).Property(x => x.Status).CurrentValue = Ems.Modules.HumanResource.Domain.EmployeeStatus.Inactive; // đã nghỉ
            return await db.SaveChangesAsync();
        });
        // Người tạo tài khoản KHÔNG có quyền xem hồ sơ nhân viên (vd Quản trị kỹ thuật – AC12) vẫn tra cứu được mã + họ tên.
        _app.Permissions.Denied.Add(Ems.Modules.HumanResource.Application.HumanResourcePermissions.Employee.Read);
        var found = await _app.Send(new LookupAccountEmployeesQuery("NV-TC"));
        Assert.True(found.IsSuccess, found.IsFailure ? found.Error.Message : null);
        Assert.Equal(new[] { ("NV-TC1", true), ("NV-TC2", false) }, found.Value.Select(x => (x.Code, x.HasActiveAccount)).ToArray());
        Assert.Equal("Nhân viên NV-TC2", found.Value.Single(x => x.EmployeeId == without).Name);
        // Tìm theo họ tên; gõ dưới 2 ký tự → không trả gì.
        Assert.Single((await _app.Send(new LookupAccountEmployeesQuery("viên NV-TC2"))).Value);
        Assert.Empty((await _app.Send(new LookupAccountEmployeesQuery("N"))).Value);
        Assert.Empty((await _app.Send(new LookupAccountEmployeesQuery(null))).Value);
        // Công ty khác không thấy.
        var company = _app.User.CompanyId;
        _app.User.CompanyId = Guid.NewGuid();
        Assert.Empty((await _app.Send(new LookupAccountEmployeesQuery("NV-TC"))).Value);
        _app.User.CompanyId = company;
        // Không có quyền tạo tài khoản → 403.
        _app.Permissions.Denied.Add(SecurityPermissions.User.Create);
        Assert.Equal(ErrorType.Forbidden, (await _app.Send(new LookupAccountEmployeesQuery("NV-TC"))).Error.Type);
    }


    private static Error? UserCredential_CheckStrength(string password) => UserCredential.CheckStrength(password);
}
