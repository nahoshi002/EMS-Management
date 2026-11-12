using Ems.BuildingBlocks.Application.Paging;
using Ems.BuildingBlocks.Application.Security;
using Ems.Modules.HumanResource.Application;
using Ems.Modules.HumanResource.Application.Employees;
using Ems.Modules.HumanResource.Contracts;
using Ems.Modules.Organization.Application.Departments;
using Ems.Modules.Organization.Application.Positions;
using Ems.Modules.Security.Domain;
using Ems.Modules.Security.Domain.Users;
using Ems.SharedKernel.Results;
using Ems.UnitTests.Support;
using Microsoft.EntityFrameworkCore;

namespace Ems.UnitTests.HumanResource;

public sealed class EmployeeUseCaseTests : IDisposable
{
    private readonly TestApp _app = new();

    private const string Read = HumanResourcePermissions.Employee.Read;
    private const string Identity = HumanResourcePermissions.Employee.Identity;

    private async Task<EmployeeDto> Employee(string code, string? identity = null) =>
        (await _app.Send(new CreateEmployeeCommand(code, $"Nhân viên {code}", null, $"{code.ToLowerInvariant()}@nah.vn", null, identity, null))).Value;

    private async Task<(Guid DepartmentId, Guid PositionId)> OrgUnit(string code)
    {
        var department = await _app.Send(new CreateDepartmentCommand(code, $"Phòng {code}", null, null, new DateOnly(2020, 1, 1), null, null));
        await _app.ApproveAsync("Department", department.Value.Id); // FR-ORG-005: đơn vị đã duyệt thành lập
        var position = await _app.Send(new CreatePositionCommand(department.Value.Id, $"VT-{code}", "Chuyên viên", 5, null));
        return (department.Value.Id, position.Value.Id);
    }

    private Task<Result<EmployeeAssignmentDto>> Assign(Guid employeeId, (Guid DepartmentId, Guid PositionId) unit, bool primary,
        DateOnly from, DateOnly? to = null) =>
        _app.Send(new CreateAssignmentCommand(employeeId, unit.PositionId, unit.DepartmentId, primary, from, to));

    [Fact]
    public async Task FR_HR_001_employee_code_is_unique_in_company()
    {
        await Employee("NV01");
        var duplicate = await _app.Send(new CreateEmployeeCommand("NV01", "Khác", null, null, null, null, null));
        Assert.Equal("EMPLOYEE_DUPLICATE_CODE", duplicate.Error.Code);
    }

    [Fact]
    public async Task FR_IAM_005_identity_number_hidden_without_permission_in_list_and_detail()
    {
        var created = await Employee("NV01", identity: "001099012345");
        Assert.Equal("001099012345", created.IdentityNumber);

        _app.Permissions.Denied.Add(Identity);

        var detail = await _app.Send(new GetEmployeeQuery(created.Id));
        var list = await _app.Send(new ListEmployeesQuery(new PageRequest(), null, null, null, null));
        Assert.Null(detail.Value.IdentityNumber);
        Assert.Null(Assert.Single(list.Value.Items).IdentityNumber);
    }

    [Fact]
    public async Task FR_IAM_005_cannot_set_identity_without_permission_and_update_keeps_hidden_value()
    {
        var created = await Employee("NV01", identity: "001099012345");
        _app.Permissions.Denied.Add(Identity);

        var create = await _app.Send(new CreateEmployeeCommand("NV02", "B", null, null, null, "0123", null));
        Assert.Equal("HR_IDENTITY_NUMBER_RESTRICTED", create.Error.Code);

        var update = await _app.Send(new UpdateEmployeeCommand(created.Id, Convert.FromBase64String(created.RowVersion),
            "NV01", "Tên mới", null, null, null, IdentityNumber: null, null));
        Assert.True(update.IsSuccess);

        var stored = await _app.Hr(db => db.Employees.SingleAsync(e => e.Id == created.Id));
        Assert.Equal("001099012345", stored.IdentityNumber);
        Assert.Equal("Tên mới", stored.Name);
    }

    [Fact]
    public async Task FR_IAM_005_search_does_not_match_identity_number()
    {
        await Employee("NV01", identity: "001099012345");
        var result = await _app.Send(new ListEmployeesQuery(new PageRequest(), "001099", null, null, null));
        Assert.Empty(result.Value.Items);
    }

    [Fact]
    public async Task FR_IAM_004_department_scope_sees_only_employees_assigned_there()
    {
        var unitA = await OrgUnit("A");
        var unitB = await OrgUnit("B");
        var inA = await Employee("NV01");
        var inB = await Employee("NV02");
        await Assign(inA.Id, unitA, true, new DateOnly(2025, 1, 1));
        await Assign(inB.Id, unitB, true, new DateOnly(2025, 1, 1));

        _app.Permissions.Scopes[Read] = [new PermissionScope(ScopeTypes.Department, unitA.DepartmentId)];

        var list = await _app.Send(new ListEmployeesQuery(new PageRequest(), null, null, null, null));
        Assert.Equal("NV01", Assert.Single(list.Value.Items).Code);
        // Đổi mã trên URL không lấy được hồ sơ ngoài phạm vi.
        Assert.Equal(ErrorType.NotFound, (await _app.Send(new GetEmployeeQuery(inB.Id))).Error.Type);
        Assert.Equal(ErrorType.NotFound, (await _app.Send(new ListAssignmentsQuery(inB.Id, null))).Error.Type);
    }

    [Fact]
    public async Task FR_IAM_004_self_scope_sees_only_own_record()
    {
        var me = await Employee("NV01");
        await Employee("NV02");
        await _app.Sec(async db =>
        {
            var user = User.Create(_app.User.CompanyId, "nv01", UserType.Employee, me.Id, null);
            db.Users.Add(user);
            await db.SaveChangesAsync();
            _app.User.UserId = user.Id;
            return 0;
        });

        _app.Permissions.Scopes[Read] = [new PermissionScope(ScopeTypes.Self, null)];

        var list = await _app.Send(new ListEmployeesQuery(new PageRequest(), null, null, null, null));
        Assert.Equal(me.Id, Assert.Single(list.Value.Items).Id);
    }

    [Fact]
    public async Task FR_IAM_005_identity_follows_its_own_scope()
    {
        var me = await Employee("NV01", identity: "111");
        var other = await Employee("NV02", identity: "222");
        _app.Permissions.Scopes[Identity] = [new PermissionScope(ScopeTypes.AssignedRecord, me.Id)];

        var list = await _app.Send(new ListEmployeesQuery(new PageRequest(), null, null, null, null));

        Assert.Equal("111", list.Value.Items.Single(e => e.Id == me.Id).IdentityNumber);
        Assert.Null(list.Value.Items.Single(e => e.Id == other.Id).IdentityNumber);
    }

    [Fact]
    public async Task BR_HR_01_second_primary_assignment_is_rejected_but_concurrent_role_allowed()
    {
        var unitA = await OrgUnit("A");
        var unitB = await OrgUnit("B");
        var employee = await Employee("NV01");

        Assert.True((await Assign(employee.Id, unitA, true, new DateOnly(2026, 1, 1))).IsSuccess);

        var secondPrimary = await Assign(employee.Id, unitB, true, new DateOnly(2026, 6, 1));
        Assert.Equal("HR_PRIMARY_ASSIGNMENT_OVERLAP", secondPrimary.Error.Code);

        Assert.True((await Assign(employee.Id, unitB, false, new DateOnly(2026, 6, 1))).IsSuccess); // kiêm nhiệm

        // Khóa lạc quan: phân công đã ghi lại hồ sơ Employee (Row_Version tăng trên SQL Server).
        var stored = await _app.Hr(db => db.Employees.SingleAsync());
        Assert.Equal(_app.Clock.Now, stored.UpdatedAt);
    }

    [Fact]
    public async Task FR_HR_004_transfer_and_lookup_unit_at_past_date()
    {
        var unitA = await OrgUnit("A");
        var unitB = await OrgUnit("B");
        var employee = await Employee("NV01");

        var first = (await Assign(employee.Id, unitA, true, new DateOnly(2025, 1, 1))).Value;
        var ended = await _app.Send(new EndAssignmentCommand(employee.Id, first.Id, Convert.FromBase64String(first.RowVersion),
            new DateOnly(2026, 3, 1)));
        Assert.True(ended.IsSuccess);
        Assert.True((await Assign(employee.Id, unitB, true, new DateOnly(2026, 3, 1))).IsSuccess);

        var past = await _app.Send(new ListAssignmentsQuery(employee.Id, new DateOnly(2025, 6, 1)));
        Assert.Equal(unitA.DepartmentId, Assert.Single(past.Value).DepartmentId);

        var inAPast = await _app.Send(new ListEmployeesQuery(new PageRequest(), null, null, unitA.DepartmentId, new DateOnly(2025, 6, 1)));
        var inANow = await _app.Send(new ListEmployeesQuery(new PageRequest(), null, null, unitA.DepartmentId, new DateOnly(2026, 6, 1)));
        Assert.Single(inAPast.Value.Items);
        Assert.Empty(inANow.Value.Items);

        var placement = await _app.WithScope(sp => sp.GetRequiredService<IHumanResourceModuleApi>()
            .GetPrimaryPlacementAsync(employee.Id, new DateOnly(2026, 6, 1)));
        Assert.Equal(unitB.DepartmentId, placement!.DepartmentId);
    }

    [Fact]
    public async Task Assignment_requires_position_and_department_of_same_company()
    {
        var employee = await Employee("NV01");
        var result = await Assign(employee.Id, (Guid.NewGuid(), Guid.NewGuid()), true, new DateOnly(2026, 1, 1));
        Assert.Equal("POSITION_REFERENCE_NOT_FOUND", result.Error.Code);
    }

    [Fact]
    public async Task Department_manager_must_be_existing_employee()
    {
        var bad = await _app.Send(new CreateDepartmentCommand("KHTH", "KH", null, null, new DateOnly(2026, 1, 1), null, Guid.NewGuid()));
        Assert.Equal("EMPLOYEE_REFERENCE_NOT_FOUND", bad.Error.Code);

        var manager = await Employee("NV01");
        var ok = await _app.Send(new CreateDepartmentCommand("KHTH", "KH", null, null, new DateOnly(2026, 1, 1), null, manager.Id));
        Assert.True(ok.IsSuccess);
    }

    public void Dispose() => _app.Dispose();
}

internal static class ServiceProviderExtensions
{
    public static T GetRequiredService<T>(this IServiceProvider provider) where T : notnull =>
        Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.GetRequiredService<T>(provider);
}
