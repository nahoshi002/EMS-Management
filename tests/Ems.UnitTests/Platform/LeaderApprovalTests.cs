using Ems.Modules.Documents.Application.Documents;
using Ems.Modules.HumanResource.Application.Employees;
using Ems.Modules.Organization.Application.Departments;
using Ems.Modules.Organization.Application.Positions;
using Ems.Modules.Platform.Application.Definitions;
using Ems.Modules.Platform.Application.Policies;
using Ems.Modules.Platform.Application.Tasks;
using Ems.Modules.Platform.Domain;
using Ems.Modules.Security.Domain;
using Ems.Modules.Security.Domain.Users;
using Ems.Modules.TimeAttendance.Domain;
using Ems.UnitTests.Support;
using Microsoft.EntityFrameworkCore;

namespace Ems.UnitTests.Platform;

/// <summary>
/// Duyệt theo Trưởng / Phó của đơn vị (chốt 2026-11-28, ADR-0008 bổ sung): lãnh đạo theo chức danh; giao trưởng, phó chỉ nhận khi trưởng
/// vắng; lãnh đạo tự trình thì duyệt luôn trừ bước "bắt buộc cả khi lãnh đạo trình". Tên test theo số ca trong kế hoạch đã duyệt.
/// Cây: BGD (gốc, giám đốc = người phụ trách) → KLS (trưởng khối = người phụ trách) → KNOI (chức danh TK = Trưởng, PK = Phó) và KNGOAI.
/// </summary>
public sealed class LeaderApprovalTests : IDisposable
{
    private readonly TestApp _app = new();
    private readonly Dictionary<string, Guid> _users = [];
    private readonly Dictionary<string, Guid> _employees = [];
    private Guid _knoi, _kngoai, _kls, _tk, _pk, _bs;

    private async Task<Guid> Person(string login)
    {
        var employee = (await _app.Send(new CreateEmployeeCommand(login.ToUpperInvariant(), login, null, null, null, null, null))).Value;
        _employees[login] = employee.Id;
        _users[login] = await _app.Sec(async db =>
        {
            var u = User.Create(_app.User.CompanyId, login, UserType.Employee, employee.Id, null);
            db.Users.Add(u);
            await db.SaveChangesAsync();
            return u.Id;
        });
        return employee.Id;
    }

    private async Task<Guid> Unit(string code, Guid? parent, Guid? manager)
    {
        var department = (await _app.Send(new CreateDepartmentCommand(code, code, null, parent, new DateOnly(2020, 1, 1), null, manager))).Value;
        await _app.ApproveAsync("Department", department.Id);
        return department.Id;
    }

    private async Task<Guid> Position(Guid unit, string code, string? role)
    {
        var position = (await _app.Send(new CreatePositionCommand(unit, code, code, 5, null))).Value;
        if (role is not null) Assert.True((await _app.Send(new SetPositionLeadershipCommand(position.Id, role))).IsSuccess);
        return position.Id;
    }

    private Task Assign(string login, Guid position, Guid unit, bool primary = true) =>
        _app.Send(new CreateAssignmentCommand(_employees[login], position, unit, primary, new DateOnly(2025, 1, 1), null));

    /// <param name="knoiManager">Người phụ trách (Manager_Employee_ID) của Khoa Nội – dùng khi chưa ai giữ chức danh Trưởng.</param>
    private async Task Organization(bool knoiManager = false)
    {
        var director = await Person("giamdoc");
        var block = await Person("truongkhoi");
        foreach (var login in new[] { "tk", "pk1", "pk2", "bs", "kiem", "phutrach" }) await Person(login);

        var board = await Unit("BGD", null, director);
        _kls = await Unit("KLS", board, block);
        _knoi = await Unit("KNOI", _kls, knoiManager ? _employees["phutrach"] : null);
        _kngoai = await Unit("KNGOAI", _kls, null);

        _tk = await Position(_knoi, "TK", "Head");
        _pk = await Position(_knoi, "PK", "Deputy");
        _bs = await Position(_knoi, "BS", null);
        await Assign("tk", _tk, _knoi);
        await Assign("pk1", _pk, _knoi);
        await Assign("pk2", _pk, _knoi);
        await Assign("bs", _bs, _knoi);
        // Kiêm nhiệm: đơn vị chính Khoa Nội (bác sĩ), kiêm Phó khoa Ngoại.
        await Assign("kiem", _bs, _knoi);
        await Assign("kiem", await Position(_kngoai, "PKN", "Deputy"), _kngoai, primary: false);
        await Assign("truongkhoi", await Position(_kls, "TKLS", null), _kls);
        // Trưởng/phó chỉ tính nhân viên đang làm việc → duyệt hồ sơ nhân viên (cần phân công chính trước).
        foreach (var login in new[] { "truongkhoi", "tk", "pk1", "pk2", "bs", "kiem" }) await _app.ApproveAsync("Employee", _employees[login]);
    }

    private const string TwoLevels = """
        { "steps": [
          { "code": "CAP_1", "order": 1, "approver": { "type": "ManagerLevel", "level": "Unit" } },
          { "code": "CAP_2", "order": 2, "approver": { "type": "ManagerLevel", "level": "Parent" } } ] }
        """;

    /// <summary>Cấp 2 bắt buộc cả khi lãnh đạo trình, chỉ cho Quyết định (QD).</summary>
    private const string DecisionGoesUp = """
        { "steps": [
          { "code": "CAP_1", "order": 1, "approver": { "type": "ManagerLevel", "level": "Unit" } },
          { "code": "CAP_2", "order": 2, "requiredForLeaders": true, "categories": ["QD"], "approver": { "type": "ManagerLevel", "level": "Parent" } } ] }
        """;

    private async Task Process(string json)
    {
        var definition = (await _app.Send(new CreateWorkflowDefinitionCommand("QT-VB", "Duyệt văn bản", "Document"))).Value;
        var draft = await _app.Send(new CreateWorkflowVersionCommand(definition.Id, json, _app.Clock.Now.AddDays(-1)));
        Assert.True(draft.IsSuccess, draft.IsFailure ? draft.Error.Message : null);
        Assert.True((await _app.Send(new ActivateWorkflowVersionCommand(draft.Value.Id, Convert.FromBase64String(draft.Value.RowVersion)))).IsSuccess);
    }

    private async Task<Guid> Draft(string login, string type, bool withFile = true)
    {
        _app.User.UserId = _users[login];
        var document = (await _app.Send(new CreateDocumentCommand($"VB-{login}-{type}-{Guid.NewGuid():N}"[..40], "Văn bản", type, "Noi_Bo"))).Value;
        if (withFile) await _app.Send(new UploadDocumentVersionCommand(document.Id, "a.pdf", new MemoryStream("%PDF-x"u8.ToArray()), null, null));
        return document.Id;
    }

    private async Task<WorkflowInstance> SubmitAs(string login, string type = "CV")
    {
        var id = await Draft(login, type);
        var submitted = await _app.Send(new SubmitDocumentCommand(id));
        Assert.True(submitted.IsSuccess, submitted.IsFailure ? submitted.Error.Code : null);
        return await Instance(submitted.Value.Id);
    }

    private Task<WorkflowInstance> Instance(Guid id) => _app.Sys(db => db.WorkflowInstances.SingleAsync(i => i.Id == id));

    private Task<List<WorkflowTask>> Tasks(Guid instanceId) =>
        _app.Sys(db => db.WorkflowTasks.Where(t => t.WorkflowInstanceId == instanceId).OrderBy(t => t.StepCode).ToListAsync());

    private async Task<List<string>> Assigned(Guid instanceId, string step) =>
        (await Tasks(instanceId)).Where(t => t.StepCode == step).Select(t => LoginOf(t.AssignedUserId)).Order().ToList();

    private string LoginOf(Guid user) => _users.Single(u => u.Value == user).Key;

    private Task Leave(string login) => _app.Time(async db =>
    {
        var leave = LeaveRequest.Create(_app.User.CompanyId, _employees[login], "Annual", _app.Clock.Now.AddHours(-1), _app.Clock.Now.AddHours(8), null);
        leave.Approve();
        db.LeaveRequests.Add(leave);
        return await db.SaveChangesAsync();
    });

    private async Task Approve(Guid instanceId, string login, string step)
    {
        var task = (await Tasks(instanceId)).Single(t => t.StepCode == step && t.AssignedUserId == _users[login]);
        _app.User.UserId = _users[login];
        var decided = await _app.Send(new DecideWorkflowTaskCommand(task.Id, WorkflowTaskDecision.Approved, null));
        Assert.True(decided.IsSuccess, decided.IsFailure ? decided.Error.Code : null);
    }

    private Task<bool> AutoApprovedByLeader(Guid instanceId) =>
        _app.Sys(db => db.AuditLogs.AnyAsync(a => a.Action == "Auto_Approve" && a.ResourceId == instanceId && a.BeforeAfter!.Contains("Lãnh đạo")));

    [Fact]
    public async Task Case01_staff_submits_head_present_gets_unit_step_not_deputies()
    {
        await Organization();
        await Process(TwoLevels);
        var instance = await SubmitAs("bs");
        Assert.Equal(WorkflowInstanceStatus.In_Review, instance.Status);
        Assert.Equal(["tk"], await Assigned(instance.Id, "CAP_1"));
        Assert.Equal(["truongkhoi"], await Assigned(instance.Id, "CAP_2"));
    }

    [Fact]
    public async Task Case02_head_on_approved_leave_goes_to_all_deputies_and_one_approval_closes_the_step()
    {
        await Organization();
        await Process(TwoLevels);
        await Leave("tk");
        var instance = await SubmitAs("bs");
        Assert.Equal(["pk1", "pk2"], await Assigned(instance.Id, "CAP_1"));

        await Approve(instance.Id, "pk1", "CAP_1");
        var tasks = await Tasks(instance.Id);
        Assert.Equal(WorkflowTaskStatus.Completed, tasks.Single(t => t.AssignedUserId == _users["pk1"]).Status);
        Assert.NotEqual(WorkflowTaskStatus.Pending, tasks.Single(t => t.AssignedUserId == _users["pk2"]).Status);
        Assert.Equal(WorkflowTaskStatus.Pending, tasks.Single(t => t.StepCode == "CAP_2").Status);
    }

    [Fact]
    public async Task Case03_head_without_active_account_counts_as_absent()
    {
        await Organization();
        await Process(TwoLevels);
        await _app.Sec(async db =>
        {
            var user = await db.Users.SingleAsync(u => u.Id == _users["tk"]);
            user.Lock("Nghỉ việc", _app.Clock.Now);
            return await db.SaveChangesAsync();
        });
        var instance = await SubmitAs("bs");
        Assert.Equal(["pk1", "pk2"], await Assigned(instance.Id, "CAP_1"));
    }

    [Fact]
    public async Task Case04_no_one_holds_a_head_position_falls_back_to_the_unit_manager()
    {
        await Organization(knoiManager: true);
        await Process(TwoLevels);
        Assert.True((await _app.Send(new SetPositionLeadershipCommand(_tk, null))).IsSuccess); // TK không còn là chức danh trưởng
        var instance = await SubmitAs("bs");
        Assert.Equal(["phutrach"], await Assigned(instance.Id, "CAP_1"));
    }

    [Fact]
    public async Task Case05_no_head_no_deputy_no_manager_holds_for_approvers()
    {
        await Organization();
        await Process(TwoLevels);
        Assert.True((await _app.Send(new SetPositionLeadershipCommand(_tk, null))).IsSuccess);
        Assert.True((await _app.Send(new SetPositionLeadershipCommand(_pk, null))).IsSuccess);
        var instance = await SubmitAs("bs");
        Assert.Equal(WorkflowInstanceStatus.Submitted, instance.Status);
        Assert.Empty(await Tasks(instance.Id));
    }

    [Fact]
    public async Task Case06_two_holders_of_the_head_position_both_get_the_step()
    {
        await Organization();
        await Process(TwoLevels);
        await Person("tk2");
        await Assign("tk2", _tk, _knoi);
        await _app.ApproveAsync("Employee", _employees["tk2"]);
        var instance = await SubmitAs("bs");
        Assert.Equal(["tk", "tk2"], await Assigned(instance.Id, "CAP_1"));
        await Approve(instance.Id, "tk2", "CAP_1");
        Assert.Equal(WorkflowTaskStatus.Pending, (await Tasks(instance.Id)).Single(t => t.StepCode == "CAP_2").Status);
    }

    [Fact]
    public async Task Case07_head_submits_and_is_approved_at_once_with_audit()
    {
        await Organization();
        await Process(TwoLevels);
        var instance = await SubmitAs("tk");
        Assert.Equal(WorkflowInstanceStatus.Approved, instance.Status);
        Assert.Empty(await Tasks(instance.Id));
        Assert.True(await AutoApprovedByLeader(instance.Id));
    }

    [Fact]
    public async Task Case08_deputy_submits_and_is_approved_at_once()
    {
        await Organization();
        await Process(TwoLevels);
        var instance = await SubmitAs("pk1");
        Assert.Equal(WorkflowInstanceStatus.Approved, instance.Status);
        Assert.True(await AutoApprovedByLeader(instance.Id));
    }

    [Fact]
    public async Task Case09_head_submits_a_decision_only_the_required_higher_step_remains()
    {
        await Organization();
        await Process(DecisionGoesUp);
        var instance = await SubmitAs("tk", "QD");
        Assert.Equal(WorkflowInstanceStatus.In_Review, instance.Status);
        Assert.Equal(["CAP_2"], (await Tasks(instance.Id)).Select(t => t.StepCode).Distinct());
        Assert.Equal(["truongkhoi"], await Assigned(instance.Id, "CAP_2"));
        await Approve(instance.Id, "truongkhoi", "CAP_2");
        Assert.Equal(WorkflowInstanceStatus.Approved, (await Instance(instance.Id)).Status);
    }

    [Fact]
    public async Task Case10_head_submits_another_type_the_required_step_does_not_apply()
    {
        await Organization();
        await Process(DecisionGoesUp);
        var instance = await SubmitAs("tk", "CV");
        Assert.Equal(WorkflowInstanceStatus.Approved, instance.Status);
    }

    [Fact]
    public async Task Case11_required_step_resolving_to_the_submitter_is_skipped_then_approved()
    {
        await Organization();
        await Process("""
            { "steps": [ { "code": "CAP_1", "order": 1, "requiredForLeaders": true, "approver": { "type": "ManagerLevel", "level": "Unit" } } ] }
            """);
        var instance = await SubmitAs("truongkhoi", "QD"); // trưởng KLS (người phụ trách) – bước bắt buộc rơi vào chính họ
        Assert.Equal(WorkflowInstanceStatus.Approved, instance.Status);
        Assert.True(await AutoApprovedByLeader(instance.Id));
    }

    [Fact]
    public async Task Case12_leader_with_approval_switched_off_is_approved_as_before()
    {
        await Organization();
        await Process(DecisionGoesUp);
        Assert.True((await _app.Send(new SaveWorkflowPolicyCommand("Document", "Off", null, null))).IsSuccess);
        var instance = await SubmitAs("tk", "QD");
        Assert.Equal(WorkflowInstanceStatus.Approved, instance.Status);
    }

    [Fact]
    public async Task Case13_leader_submission_still_runs_business_checks()
    {
        await Organization();
        await Process(TwoLevels);
        var id = await Draft("tk", "CV", withFile: false);
        var submitted = await _app.Send(new SubmitDocumentCommand(id));
        Assert.True(submitted.IsFailure); // AC08: chưa có tệp → vẫn bị chặn dù người trình là lãnh đạo
        Assert.False(await _app.Sys(db => db.WorkflowInstances.AnyAsync(i => i.ResourceId == id && i.Status == WorkflowInstanceStatus.Approved)));
    }

    [Fact]
    public async Task Case14_deputy_elsewhere_by_concurrent_assignment_is_not_a_leader_of_their_primary_unit()
    {
        await Organization();
        await Process(TwoLevels);
        var instance = await SubmitAs("kiem");
        Assert.Equal(WorkflowInstanceStatus.In_Review, instance.Status);
        Assert.Equal(["tk"], await Assigned(instance.Id, "CAP_1"));
    }

    [Fact]
    public async Task Case15_head_leave_after_assignment_does_not_move_the_task()
    {
        await Organization();
        await Process(TwoLevels);
        var instance = await SubmitAs("bs");
        await Leave("tk");
        Assert.Equal(["tk"], await Assigned(instance.Id, "CAP_1"));
    }

    [Fact]
    public async Task Case16_changing_leadership_does_not_change_running_processes()
    {
        await Organization();
        await Process(TwoLevels);
        var instance = await SubmitAs("bs");
        Assert.True((await _app.Send(new SetPositionLeadershipCommand(_tk, null))).IsSuccess);
        Assert.Equal(["tk"], await Assigned(instance.Id, "CAP_1"));
    }

    [Fact]
    public async Task Case17_forbid_self_final_approval_still_applies()
    {
        await Organization();
        // Nhóm cuối chỉ có chính người trình (nhân viên, không phải lãnh đạo) → không tự duyệt: giữ chờ người duyệt (FR-SYS-004).
        await Process($$"""
            { "steps": [
              { "code": "CAP_1", "order": 1, "approver": { "type": "ManagerLevel", "level": "Unit" } },
              { "code": "CAP_2", "order": 2, "approver": { "type": "Users", "userIds": ["{{_users["bs"]}}"] } } ] }
            """);
        var instance = await SubmitAs("bs");
        Assert.Equal(WorkflowInstanceStatus.Submitted, instance.Status);
        Assert.Empty(await Tasks(instance.Id));
    }

    [Fact]
    public async Task Position_leadership_validation()
    {
        await Organization();
        Assert.Equal("POSITION_LEADERSHIP_ROLE_INVALID", (await _app.Send(new SetPositionLeadershipCommand(_bs, "Boss"))).Error.Code);
        Assert.Equal("POSITION_NOT_FOUND", (await _app.Send(new SetPositionLeadershipCommand(Guid.NewGuid(), "Head"))).Error.Code);
        var list = (await _app.Send(new ListPositionLeadershipQuery())).Value;
        Assert.Contains(list, l => l.PositionId == _tk && l.Role == "Head");
        Assert.DoesNotContain(list, l => l.PositionId == _bs);
    }

    public void Dispose() => _app.Dispose();
}
