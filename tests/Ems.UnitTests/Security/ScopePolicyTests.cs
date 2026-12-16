using Ems.BuildingBlocks.Application.Paging;
using Ems.Modules.HumanResource.Application.Employees;
using Ems.Modules.Organization.Application.Departments;
using Ems.Modules.Organization.Application.Positions;
using Ems.Modules.Security.Application.Roles;
using Ems.Modules.Security.Application.Users;
using Ems.Modules.Security.Contracts;
using Ems.Modules.Security.Domain.Permissions;
using Ems.UnitTests.Support;

namespace Ems.UnitTests.Security;

/// <summary>
/// Chính sách phạm vi của quyền trong vai trò có tác dụng GIỚI HẠN (chốt 2026-11-14): phạm vi thực = hẹp hơn giữa phạm vi gán vai trò và chính sách – Theo phân
/// công (không giới hạn; "Company" cũ cũng vậy), Tối đa trong đơn vị (gán toàn công ty → đơn vị chính hôm nay), Chỉ bản thân.
/// </summary>
public sealed class ScopePolicyTests : IDisposable
{
    private readonly TestApp _app = new();

    [Fact]
    public async Task Effective_scope_is_the_narrower_of_assignment_and_policy()
    {
        var unit = (await _app.Send(new CreateDepartmentCommand("KCC", "Khoa Cấp cứu", null, null, new DateOnly(2020, 1, 1), null, null))).Value.Id;
        await _app.ApproveAsync("Department", unit);
        var other = (await _app.Send(new CreateDepartmentCommand("KNOI", "Khoa Nội", null, null, new DateOnly(2020, 1, 1), null, null))).Value.Id;
        await _app.ApproveAsync("Department", other);
        var nurse = (await _app.Send(new CreatePositionCommand(unit, "DD", "Điều dưỡng", 5, null))).Value.Id;
        var employee = (await _app.Send(new CreateEmployeeCommand("TK01", "Trưởng khoa", null, null, null, null, null))).Value.Id;
        await _app.Send(new CreateAssignmentCommand(employee, nurse, unit, true, new DateOnly(2025, 1, 1), null));
        var user = (await _app.Send(new CreateUserCommand("tk01", "Employee", employee, null))).Value;

        var (records, attendance, payslip, legacy) = await _app.Sec(async db =>
        {
            var a = Permission.Create(_app.User.CompanyId, "HR.Employee.Read", "Employee", "Read", null);
            var b = Permission.Create(_app.User.CompanyId, "TIME.Attendance.Read", "Attendance", "Read", null);
            var c = Permission.Create(_app.User.CompanyId, "PAY.Payslip.Read", "Payslip", "Read", null);
            var d = Permission.Create(_app.User.CompanyId, "ORG.Department.Read", "Department", "Read", null);
            db.Permissions.AddRange(a, b, c, d);
            await db.SaveChangesAsync();
            return (a.Id, b.Id, c.Id, d.Id);
        });
        var role = (await _app.Send(new CreateRoleCommand("TRUONG_KHOA", "Trưởng khoa"))).Value;
        Assert.Equal("VALIDATION_FAILED", (await _app.Send(new SetRolePermissionsCommand(role.Id, [new RolePermissionItem(records, "Toàn bộ")]))).Error.Code);
        Assert.True((await _app.Send(new SetRolePermissionsCommand(role.Id,
        [
            new RolePermissionItem(records, "Assignment"), new RolePermissionItem(attendance, "Department"), new RolePermissionItem(payslip, "Self"),
            new RolePermissionItem(legacy, "Company"),
        ]))).IsSuccess);
        Assert.True((await _app.Send(new AssignUserRoleCommand(user.Id, role.Id, "Company", null, null, null))).IsSuccess);

        var effective = (await _app.Send(new GetEffectivePermissionsQuery(user.Id))).Value.ToDictionary(p => p.Code);
        Assert.Equal(("Company", "Company"), Scope(effective["HR.Employee.Read"]));
        Assert.Equal(("Company", "Company"), Scope(effective["ORG.Department.Read"])); // "Company" cũ = theo phân công
        var legacyRole = (await _app.Send(new CreateRoleCommand("CU", "Vai trò cũ"))).Value;
        Assert.True((await _app.Send(new SetRolePermissionsCommand(legacyRole.Id, [new RolePermissionItem(records, "Assigned_Record")]))).IsSuccess); // giá trị cũ vẫn nhận
        var dept = Assert.Single(effective["TIME.Attendance.Read"].Sources);
        Assert.Equal(("Department", unit, "KCC – Khoa Cấp cứu"), (dept.Scope, dept.ScopeId!.Value, dept.ScopeName));
        Assert.Equal(("Company", "Self"), Scope(effective["PAY.Payslip.Read"]));
        Assert.Equal("Xem hồ sơ nhân viên", effective["HR.Employee.Read"].Name);
        Assert.Equal("TRUONG_KHOA", effective["HR.Employee.Read"].Sources[0].RoleCode);

        // Gán phạm vi hẹp hơn chính sách thì giữ phạm vi gán (đơn vị khác vẫn là đơn vị đó; bản thân vẫn là bản thân).
        var role2 = (await _app.Send(new CreateRoleCommand("XEM_CONG_KHOA", "Xem công khoa"))).Value;
        await _app.Send(new SetRolePermissionsCommand(role2.Id, [new RolePermissionItem(attendance, "Department")]));
        await _app.Send(new AssignUserRoleCommand(user.Id, role2.Id, "Department", other, null, null));
        var sources = (await _app.Send(new GetEffectivePermissionsQuery(user.Id))).Value.Single(p => p.Code == "TIME.Attendance.Read").Sources;
        Assert.Contains(sources, s => s.RoleCode == "XEM_CONG_KHOA" && s.Scope == "Department" && s.ScopeId == other);
    }

    [Fact]
    public async Task Permission_catalogue_returns_vietnamese_names_flags_and_marks_obsolete_codes()
    {
        await _app.Sec(async db =>
        {
            db.Permissions.AddRange(Permission.Create(_app.User.CompanyId, "PAY.PayrollLine.Read", "PayrollLine", "Read", null),
                Permission.Create(_app.User.CompanyId, "FIN.Debt.Read", "Debt", "Read", null),
                Permission.Create(_app.User.CompanyId, "DOC.Document.Review", "Document", "Review", null));
            return await db.SaveChangesAsync();
        });
        var list = (await _app.Send(new ListPermissionsQuery(null))).Value.ToDictionary(p => p.Code);
        Assert.Equal(("PAY", "Xem bảng lương chi tiết", true), (list["PAY.PayrollLine.Read"].Module, list["PAY.PayrollLine.Read"].Name, list["PAY.PayrollLine.Read"].Sensitive));
        Assert.True(list["FIN.Debt.Read"].CompanyWideOnly);
        Assert.True(list["DOC.Document.Review"].Obsolete);
        Assert.False(list["PAY.PayrollLine.Read"].Obsolete);
    }

    [Fact]
    public async Task Role_templates_follow_the_workbook_matrix_and_never_suggest_sensitive_permissions()
    {
        var templates = (await _app.Send(new ListRoleTemplatesQuery())).Value.ToDictionary(t => t.Code);
        Assert.Equal(20, templates.Count);
        var employee = templates["EMP"].Modules.Single(m => m.Module == "TIME");
        Assert.Equal(("Xem; gửi yêu cầu khi phù hợp", "Self"), (employee.Actions, employee.Policy));
        Assert.Contains("TIME.LeaveRequest.Create", employee.PermissionCodes);
        Assert.DoesNotContain("TIME.AttendancePeriod.Unlock", employee.PermissionCodes);
        Assert.Contains("SYS.WorkflowTask.Decide", templates["APP"].ExtraPermissionCodes);
        // Bổ sung chốt 2026-12-13: Nhân viên tải tệp văn bản; Ban lãnh đạo và Văn thư ký, phát hành văn bản.
        Assert.Contains("DOC.Document.Update", templates["EMP"].ExtraPermissionCodes);
        Assert.All(new[] { "LEAD", "DOC" }, r => Assert.Superset(new HashSet<string> { "DOC.Document.Sign", "DOC.Document.Publish" },
            templates[r].ExtraPermissionCodes.ToHashSet()));
        Assert.DoesNotContain("DOC.Document.Publish", templates["EMP"].ExtraPermissionCodes);
        Assert.Equal(["CASE.Portal.Use"], templates["EXT"].Modules.Single(m => m.Module == "CASE").PermissionCodes);
        var sensitive = new[] { "PAY.PayrollLine.Read", "HR.Employee.Identity", "CASE.Case.ReadRestricted", "IAM.Role.Update" };
        Assert.All(templates.Values.SelectMany(t => t.Modules).SelectMany(m => m.PermissionCodes), c => Assert.DoesNotContain(c, sensitive));
    }

    [Fact]
    public async Task Standard_roles_are_created_once_from_the_matrix_without_sensitive_permissions_AC12()
    {
        // Chốt 2026-12-10: tạo vai trò chuẩn từ ma trận sổ 06; chạy lại không tạo trùng, không sửa vai trò đã có.
        await _app.Sec(async db =>
        {
            if (!db.Permissions.Any(p => p.Code == "DOC.Document.Update"))
                db.Permissions.Add(Permission.Create(_app.User.CompanyId, "DOC.Document.Update", "Document", "Update", null));
            return await db.SaveChangesAsync();
        });
        var first = (await _app.Send(new CreateStandardRolesCommand())).Value;
        Assert.Equal(20, first.Created.Count + first.Skipped.Count);
        Assert.NotEmpty(first.Created);
        var again = (await _app.Send(new CreateStandardRolesCommand())).Value;
        Assert.Empty(again.Created);
        Assert.Equal(20, again.Skipped.Count);

        var catalogue = (await _app.Send(new ListPermissionsQuery(null))).Value.ToDictionary(p => p.Id);
        var roles = (await _app.Send(new ListRolesQuery(new PageRequest(1, 100), null, null))).Value.Items.Where(r => first.Created.Contains(r.Code)).ToList();
        Assert.Equal(first.Created.Count, roles.Count);
        foreach (var role in roles)
        {
            var detail = (await _app.Send(new GetRoleQuery(role.Id))).Value;
            // Không quyền nhạy cảm nào ngoài ma trận (BR-IAM-02 – phải cấp có chủ đích).
            Assert.All(detail.Permissions, p => Assert.False(catalogue[p.PermissionId].Sensitive, $"{role.Code}: {p.PermissionCode}"));
            if (role.Code == "EMP")
                // Bổ sung 2026-12-13 theo phạm vi ô DOC của Nhân viên: chỉ văn bản của chính mình.
                Assert.Equal("Self", detail.Permissions.Single(p => p.PermissionCode == "DOC.Document.Update").ScopePolicy);
            if (role.Code == "ADMIN")
                // AC12: quản trị kỹ thuật không mặc nhiên xem lương hay hồ sơ nhân sự hạn chế.
                Assert.DoesNotContain(detail.Permissions, p => p.PermissionCode.StartsWith("PAY.", StringComparison.Ordinal)
                    || p.PermissionCode is "HR.Employee.Identity" or "HR.Employee.BankAccount" or "HR.Employee.ReadRestricted");
        }
    }

    private static (string Assigned, string Effective) Scope(EffectivePermissionDto p) => (Assert.Single(p.Sources).AssignedScope, p.Sources[0].Scope);

    public void Dispose() => _app.Dispose();
}
