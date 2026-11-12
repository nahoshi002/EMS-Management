using System.Text;
using Ems.BuildingBlocks.Application.Security;
using Ems.Modules.HumanResource.Application;
using Ems.Modules.HumanResource.Application.Employees;
using Ems.Modules.Organization.Application.Departments;
using Ems.Modules.Organization.Application.Positions;
using Ems.Modules.Organization.Domain;
using Ems.Modules.Platform.Application.Definitions;
using Ems.Modules.Platform.Application.Imports;
using Ems.Modules.Platform.Application.Tasks;
using Ems.Modules.Platform.Contracts;
using Ems.Modules.Platform.Domain;
using Ems.Modules.Security.Domain;
using Ems.Modules.Security.Domain.Users;
using Ems.SharedKernel.Results;
using Ems.UnitTests.Support;
using Microsoft.EntityFrameworkCore;

namespace Ems.UnitTests.Platform;

/// <summary>API-ORG-05 (FR-ORG-005, AC11) và API-HR-05 (FR-HR-001, AC01) qua SYS Workflow thật và Outbox.</summary>
public sealed class SubmitOrgHrTests : IDisposable
{
    private readonly TestApp _app = new();
    private readonly Guid _author;

    public SubmitOrgHrTests() => _author = _app.User.UserId;

    private Task<Guid> NewUser(string login) => _app.Sec(async db =>
    {
        var user = User.Create(_app.User.CompanyId, login, UserType.Service, null, null);
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return user.Id;
    });

    /// <summary>Quy trình một bước, người duyệt cụ thể, cho loại hồ sơ.</summary>
    private async Task<Guid> Process(string resourceType)
    {
        var approver = await NewUser($"duyet-{resourceType}");
        var definition = (await _app.Send(new CreateWorkflowDefinitionCommand($"QT-{resourceType}", $"Duyệt {resourceType}", resourceType))).Value;
        var json = $$"""{ "steps": [ { "code": "DUYET", "order": 1, "approver": { "type": "Users", "userIds": ["{{approver}}"] } } ] }""";
        var draft = (await _app.Send(new CreateWorkflowVersionCommand(definition.Id, json, _app.Clock.Now.AddDays(-1)))).Value;
        await _app.Send(new ActivateWorkflowVersionCommand(draft.Id, Convert.FromBase64String(draft.RowVersion)));
        return approver;
    }

    private async Task<Result<WorkflowTaskDto>> Decide(Guid approver, Guid instanceId, WorkflowTaskDecision decision, string? reason = null)
    {
        var task = await _app.Sys(db => db.WorkflowTasks.SingleAsync(t => t.WorkflowInstanceId == instanceId && t.Status == WorkflowTaskStatus.Pending));
        _app.User.UserId = approver;
        var result = await _app.Send(new DecideWorkflowTaskCommand(task.Id, decision, reason));
        _app.User.UserId = _author;
        await _app.RunWorkflowOutboxAsync(); // Worker áp kết quả
        return result;
    }

    private async Task<Guid> DraftDepartment(string code = "KHOA-MOI", Guid? parent = null) =>
        (await _app.Send(new CreateDepartmentCommand(code, $"Đơn vị {code}", null, parent, new DateOnly(2026, 12, 1), null, null))).Value.Id;

    private async Task<string> DepartmentStatus(Guid id) => (await _app.Send(new GetDepartmentQuery(id))).Value.Status;

    private async Task<string> EmployeeStatus(Guid id) => (await _app.Send(new GetEmployeeQuery(id))).Value.Status;

    /// <summary>Đơn vị đã thành lập + vị trí để phân công nhân viên.</summary>
    private async Task<(Guid Department, Guid Position)> EstablishedUnit()
    {
        var department = await DraftDepartment("KN");
        await _app.ApproveAsync("Department", department);
        var position = (await _app.Send(new CreatePositionCommand(department, "DD", "Điều dưỡng", 10, null))).Value.Id;
        return (department, position);
    }

    // ---------- ORG: thành lập đơn vị qua duyệt (FR-ORG-005, AC11) ----------

    [Fact]
    public async Task FR_ORG_005_draft_department_cannot_be_used_or_self_activated()
    {
        var draft = await DraftDepartment();
        Assert.Equal("Draft", await DepartmentStatus(draft));

        var position = await _app.Send(new CreatePositionCommand(draft, "VT1", "Vị trí", 1, null));
        Assert.Equal("ORG_DEPARTMENT_NOT_ESTABLISHED", position.Error.Code);

        var employee = (await _app.Send(new CreateEmployeeCommand("NV01", "A", null, null, null, null, null))).Value;
        var unit = await EstablishedUnit();
        var assignment = await _app.Send(new CreateAssignmentCommand(employee.Id, unit.Position, draft, true, new DateOnly(2026, 12, 1), null));
        Assert.Equal("DEPARTMENT_REFERENCE_NOT_FOUND", assignment.Error.Code);

        var dto = (await _app.Send(new GetDepartmentQuery(draft))).Value;
        var activate = await _app.Send(new ChangeDepartmentStatusCommand(draft, Convert.FromBase64String(dto.RowVersion), OrganizationStatus.Active));
        Assert.Equal("ORG_DEPARTMENT_REQUIRES_APPROVAL", activate.Error.Code);
    }

    [Fact]
    public async Task API_ORG_05_submit_approve_establishes_department()
    {
        var approver = await Process("Department");
        var draft = await DraftDepartment();

        var instance = (await _app.Send(new SubmitDepartmentCommand(draft))).Value;
        Assert.Equal("In_Review", instance.Status);
        Assert.Equal("Draft", await DepartmentStatus(draft)); // chưa duyệt

        Assert.True((await Decide(approver, instance.Id, WorkflowTaskDecision.Approved)).IsSuccess);
        Assert.Equal("Active", await DepartmentStatus(draft));
        Assert.True((await _app.Send(new CreatePositionCommand(draft, "VT1", "Vị trí", 1, null))).IsSuccess);

        var again = await _app.Send(new SubmitDepartmentCommand(draft));
        Assert.Equal("ORG_DEPARTMENT_NOT_DRAFT", again.Error.Code);
    }

    [Fact]
    public async Task API_ORG_05_rejected_plan_stays_draft_and_changed_plan_cannot_be_approved()
    {
        var approver = await Process("Department");
        var rejected = await DraftDepartment("A");
        var first = (await _app.Send(new SubmitDepartmentCommand(rejected))).Value;
        await Decide(approver, first.Id, WorkflowTaskDecision.Rejected, "Chưa đủ căn cứ");
        Assert.Equal("Draft", await DepartmentStatus(rejected));

        // BR-WF-01: sửa phương án sau khi trình → không duyệt được phiên bản cũ.
        var changed = await DraftDepartment("B");
        var second = (await _app.Send(new SubmitDepartmentCommand(changed))).Value;
        _app.Clock.Now = _app.Clock.Now.AddMinutes(5);
        var dto = (await _app.Send(new GetDepartmentQuery(changed))).Value;
        await _app.Send(new UpdateDepartmentCommand(changed, Convert.FromBase64String(dto.RowVersion), "B", "Tên sửa", null, null,
            new DateOnly(2027, 1, 1), null, null));
        Assert.Equal("WORKFLOW_RESOURCE_CHANGED", (await Decide(approver, second.Id, WorkflowTaskDecision.Approved)).Error.Code);
        Assert.Equal("Draft", await DepartmentStatus(changed));
    }

    [Fact]
    public async Task AC11_approved_department_takes_effect_from_its_effective_date()
    {
        var approver = await Process("Department");
        var draft = await DraftDepartment(); // hiệu lực từ 01/12/2026, hôm nay 10/11/2026
        var instance = (await _app.Send(new SubmitDepartmentCommand(draft))).Value;
        await Decide(approver, instance.Id, WorkflowTaskDecision.Approved);

        var today = await _app.Send(new ListDepartmentsQuery(new(), null, null, null, null, new DateOnly(2026, 11, 10)));
        var dueDay = await _app.Send(new ListDepartmentsQuery(new(), null, null, null, null, new DateOnly(2026, 12, 1)));
        Assert.DoesNotContain(today.Value.Items, d => d.Id == draft); // "Giữ bản đã duyệt chờ hiệu lực"
        Assert.Contains(dueDay.Value.Items, d => d.Id == draft);
    }

    // ---------- HR: phát hành hồ sơ qua duyệt (FR-HR-001, AC01) ----------

    [Fact]
    public async Task FR_HR_001_new_profile_is_draft_and_cannot_be_self_published()
    {
        var employee = (await _app.Send(new CreateEmployeeCommand("NV01", "A", null, null, null, null, null))).Value;
        Assert.Equal("Draft", employee.Status);

        var activate = await _app.Send(new ChangeEmployeeStatusCommand(employee.Id, Convert.FromBase64String(employee.RowVersion),
            Ems.Modules.HumanResource.Domain.EmployeeStatus.Active));
        Assert.Equal("HR_EMPLOYEE_REQUIRES_APPROVAL", activate.Error.Code);
    }

    [Fact]
    public async Task AC01_submit_requires_primary_assignment()
    {
        await Process("Employee");
        var employee = (await _app.Send(new CreateEmployeeCommand("NV01", "A", null, null, null, null, null))).Value;
        Assert.Equal("HR_EMPLOYEE_NO_PRIMARY_ASSIGNMENT", (await _app.Send(new SubmitEmployeeCommand(employee.Id))).Error.Code);

        var unit = await EstablishedUnit();
        await _app.Send(new CreateAssignmentCommand(employee.Id, unit.Position, unit.Department, false, new DateOnly(2026, 1, 1), null));
        Assert.Equal("HR_EMPLOYEE_NO_PRIMARY_ASSIGNMENT", (await _app.Send(new SubmitEmployeeCommand(employee.Id))).Error.Code); // kiêm nhiệm chưa đủ
    }

    [Fact]
    public async Task API_HR_05_submit_approve_publishes_profile_and_late_change_blocks_approval()
    {
        var approver = await Process("Employee");
        var unit = await EstablishedUnit();

        var ok = (await _app.Send(new CreateEmployeeCommand("NV01", "A", null, null, null, null, null))).Value;
        await _app.Send(new CreateAssignmentCommand(ok.Id, unit.Position, unit.Department, true, new DateOnly(2026, 12, 1), null));
        var instance = (await _app.Send(new SubmitEmployeeCommand(ok.Id))).Value;
        await Decide(approver, instance.Id, WorkflowTaskDecision.Approved);
        Assert.Equal("Active", await EmployeeStatus(ok.Id));

        // BR-WF-01: thêm phân công sau khi trình (khóa lạc quan Employee) → phải trình lại.
        var late = (await _app.Send(new CreateEmployeeCommand("NV02", "B", null, null, null, null, null))).Value;
        await _app.Send(new CreateAssignmentCommand(late.Id, unit.Position, unit.Department, true, new DateOnly(2026, 12, 1), null));
        var lateInstance = (await _app.Send(new SubmitEmployeeCommand(late.Id))).Value;
        _app.Clock.Now = _app.Clock.Now.AddMinutes(5);
        await _app.Send(new CreateAssignmentCommand(late.Id, unit.Position, unit.Department, false, new DateOnly(2026, 12, 1), null));
        Assert.Equal("WORKFLOW_RESOURCE_CHANGED", (await Decide(approver, lateInstance.Id, WorkflowTaskDecision.Approved)).Error.Code);
        Assert.Equal("Draft", await EmployeeStatus(late.Id));
    }

    [Fact]
    public async Task API_HR_05_submit_follows_record_scope()
    {
        await Process("Employee");
        var employee = (await _app.Send(new CreateEmployeeCommand("NV01", "A", null, null, null, null, null))).Value;
        _app.Permissions.Scopes[HumanResourcePermissions.Employee.Submit] = [new PermissionScope(ScopeTypes.AssignedRecord, Guid.NewGuid())];

        Assert.Equal(ErrorType.NotFound, (await _app.Send(new SubmitEmployeeCommand(employee.Id))).Error.Type);
    }

    [Fact]
    public async Task Migration_import_creates_published_profiles()
    {
        var csv = new MemoryStream(Encoding.UTF8.GetBytes("Employee_Code,Employee_Name\r\nNV09,Nhập từ hệ thống cũ"));
        var validated = (await _app.Send(new ValidateImportCommand("Employee", csv))).Value;
        await _app.Send(new CommitImportCommand(validated.Batch.Id, Convert.FromBase64String(validated.Batch.RowVersion),
            new MemoryStream(Encoding.UTF8.GetBytes("Employee_Code,Employee_Name\r\nNV09,Nhập từ hệ thống cũ"))));

        var stored = await _app.Hr(db => db.Employees.SingleAsync(e => e.Code == "NV09"));
        Assert.Equal(Ems.Modules.HumanResource.Domain.EmployeeStatus.Active, stored.Status);
    }

    public void Dispose() => _app.Dispose();
}
