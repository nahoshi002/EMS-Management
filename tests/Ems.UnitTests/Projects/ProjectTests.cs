using Ems.BuildingBlocks.Application.Security;
using Ems.Modules.Documents.Application.Documents;
using Ems.Modules.Finance.Application.Budgets;
using Ems.Modules.Finance.Contracts;
using Ems.Modules.HumanResource.Application.Employees;
using Ems.Modules.Inventory.Application.Catalog;
using Ems.Modules.Inventory.Application.Movements;
using Ems.Modules.Inventory.Application.Stock;
using Ems.Modules.Inventory.Contracts;
using Ems.Modules.Organization.Application.Departments;
using Ems.Modules.Organization.Application.Positions;
using Ems.Modules.Platform.Domain;
using Ems.Modules.Projects.Application;
using Ems.Modules.Projects.Application.Plans;
using Ems.Modules.Projects.Application.Reports;
using Ems.Modules.Projects.Application.Tasks;
using Ems.Modules.Projects.Application.Timesheets;
using Ems.Modules.Projects.Contracts;
using Ems.Modules.Projects.Domain;
using Ems.Modules.Purchase.Application.Requests;
using Ems.Modules.Purchase.Contracts;
using Ems.Modules.Security.Application.Users;
using Ems.SharedKernel.Results;
using Ems.UnitTests.Support;
using Microsoft.EntityFrameworkCore;

namespace Ems.UnitTests.Projects;

/// <summary>
/// PRJ FR-PRJ-001..008, UAT-093..100, SQ13, AC10, WF10, NV-08, BR-TIME-02 qua pipeline thật và quy trình SYS thật (Decide + Worker).
/// Đồng hồ: 10/11/2026 10:00 giờ Việt Nam.
/// </summary>
public sealed class ProjectTests : IDisposable
{
    private readonly TestApp _app = new();
    private Guid _author, _approver, _unit, _position, _pmEmployee, _staffEmployee, _pm, _staff;

    private static readonly DateOnly Today = new(2026, 11, 10);

    private static byte[] V(string rowVersion) => Convert.FromBase64String(rowVersion);

    private async Task SeedAsync()
    {
        _author = _app.User.UserId;
        _unit = (await _app.Send(new CreateDepartmentCommand("KKB", "Khoa Khám bệnh", null, null, new DateOnly(2020, 1, 1), null, null))).Value.Id;
        await _app.ApproveAsync("Department", _unit);
        _position = (await _app.Send(new CreatePositionCommand(_unit, "KS", "Kỹ sư", 5, null))).Value.Id;
        (_pmEmployee, _pm) = await PersonAsync("NV01", "pm01");
        (_staffEmployee, _staff) = await PersonAsync("NV02", "nv02");
        _approver = await _app.Sec(async db =>
        {
            var user = Ems.Modules.Security.Domain.Users.User.Create(_app.User.CompanyId, "duyet-prj", Ems.Modules.Security.Domain.UserType.Service, null, null);
            db.Users.Add(user);
            await db.SaveChangesAsync();
            return user.Id;
        });
        foreach (var type in new[] { "Project_Baseline", "Project_Milestone", "Project" })
        {
            var definition = (await _app.Send(new Ems.Modules.Platform.Application.Definitions.CreateWorkflowDefinitionCommand($"QT-{type}", $"Duyệt {type}",
                type))).Value;
            var json = $$"""{ "steps": [ { "code": "DUYET", "order": 1, "approver": { "type": "Users", "userIds": ["{{_approver}}"] } } ] }""";
            var draft = (await _app.Send(new Ems.Modules.Platform.Application.Definitions.CreateWorkflowVersionCommand(definition.Id, json,
                _app.Clock.Now.AddDays(-1)))).Value;
            await _app.Send(new Ems.Modules.Platform.Application.Definitions.ActivateWorkflowVersionCommand(draft.Id, V(draft.RowVersion)));
        }
    }

    private async Task<(Guid Employee, Guid User)> PersonAsync(string code, string login)
    {
        var employee = (await _app.Send(new CreateEmployeeCommand(code, $"Nhân viên {code}", null, null, null, null, null))).Value.Id;
        await _app.Send(new CreateAssignmentCommand(employee, _position, _unit, true, new DateOnly(2025, 1, 1), null));
        await _app.ApproveAsync("Employee", employee);
        var user = (await _app.Send(new CreateUserCommand(login, "Employee", employee, null))).Value.Id;
        return (employee, user);
    }

    private static SavePlanRequest Plan(DateOnly? end = null, string? reason = null, params PlanMilestoneInput[] milestones) =>
        new("Giảm thời gian chờ khám", "Khoa Khám bệnh", "Quy trình mới; báo cáo đánh giá", new DateOnly(2026, 11, 1), end ?? new DateOnly(2027, 3, 31),
            500_000_000m, "VND", reason, milestones.Length == 0 ? [new PlanMilestoneInput(null, "Hoàn thành khảo sát", new DateOnly(2026, 12, 15))] : milestones);

    private Task<Result<ProjectDetailDto>> CreateAsync(string code, Guid? owner = null, SavePlanRequest? plan = null) =>
        _app.Send(new CreateProjectCommand(code, $"Dự án {code}", owner ?? _pm, plan ?? Plan()));

    private async Task<ProjectDetailDto> GetAsync(Guid id) => (await _app.Send(new GetProjectQuery(id))).Value;

    /// <summary>If-Match của mốc hiện tại (B6).</summary>
    private async Task<byte[]> MilestoneVersionAsync(ProjectMilestoneDto milestone) =>
        V((await GetAsync(milestone.ProjectId)).Milestones.Single(m => m.Id == milestone.Id).RowVersion);

    /// <summary>Người duyệt quyết định bước SYS đang chờ, rồi Worker áp kết quả qua Outbox.</summary>
    private async Task Decide(Guid instanceId, WorkflowTaskDecision decision)
    {
        var me = _app.User.UserId;
        var task = await _app.Sys(db => db.WorkflowTasks.SingleAsync(t => t.WorkflowInstanceId == instanceId && t.Status == WorkflowTaskStatus.Pending));
        _app.User.UserId = _approver;
        Assert.True((await _app.Send(new Ems.Modules.Platform.Application.Tasks.DecideWorkflowTaskCommand(task.Id, decision,
            decision == WorkflowTaskDecision.Approved ? null : "Bổ sung"))).IsSuccess);
        _app.User.UserId = me;
        await _app.RunWorkflowOutboxAsync();
    }

    private async Task<ProjectDetailDto> ActiveProjectAsync(string code, SavePlanRequest? plan = null)
    {
        var project = (await CreateAsync(code, plan: plan)).Value;
        var submitted = await _app.Send(new SubmitProjectCommand(project.Project.Id));
        Assert.True(submitted.IsSuccess, submitted.IsFailure ? submitted.Error.Code : null);
        await Decide(submitted.Value.Id, WorkflowTaskDecision.Approved);
        return await GetAsync(project.Project.Id);
    }

    private async Task<ProjectTaskDetailDto> TaskAsync(Guid projectId, string name, Guid owner, Guid? parent = null, DateTimeOffset? due = null) =>
        (await _app.Send(new CreateProjectTaskCommand(projectId, parent, name, owner, due))).Value;

    private async Task<Guid> DocumentAsync(string code) =>
        (await _app.Send(new CreateDocumentCommand(code, "Biên bản nghiệm thu", "Bien_Ban", "Noi_Bo"))).Value.Id;

    private async Task<TimesheetDto> TimesheetAsync(Guid user, Guid taskId, DateOnly date, int minutes, bool submit = true)
    {
        var me = _app.User.UserId;
        _app.User.UserId = user;
        var created = await _app.Send(new CreateTimesheetCommand(taskId, date, minutes));
        Assert.True(created.IsSuccess, created.IsFailure ? created.Error.Code : null);
        var result = submit ? (await _app.Send(new SubmitTimesheetCommand(created.Value.Id, V(created.Value.RowVersion)))).Value : created.Value;
        _app.User.UserId = me;
        return result;
    }

    // ---- FR-PRJ-001 đề xuất và phê duyệt (UAT-093, SQ13 "phê duyệt kế hoạch gốc") ----

    [Fact]
    public async Task UAT093_project_moves_to_execution_only_after_plan_approval()
    {
        await SeedAsync();
        var project = (await CreateAsync("DA-01")).Value;
        Assert.Equal("Draft", project.Project.Status);
        Assert.Equal(0, project.Project.BaselineVersion);
        Assert.Equal(1, project.Pending!.Baseline.VersionNumber);
        Assert.Empty(project.Milestones); // mốc chỉ có khi kế hoạch được duyệt
        var id = project.Project.Id;

        // Đề xuất chưa duyệt: không nhận ngân sách, nhu cầu mua, vật tư, timesheet.
        Assert.Equal("FIN_PROJECT_NOT_ACTIVE", (await _app.Send(new CreateBudgetCommand("NS-DA01", null, id, new DateOnly(2026, 1, 1),
            new DateOnly(2026, 12, 31), "VND", [new BudgetLineInput("TB", 100, 0)]))).Error.Code);
        Assert.Equal("PUR_PROJECT_NOT_ACTIVE", (await _app.Send(new CreatePurchaseRequestCommand(_unit, id, "NC-01", "Mua cho dự án",
            [new PurchaseRequestLineInput(null, "Máy in", 1, 10, Guid.NewGuid())]))).Error.Code);
        var task = await TaskAsync(id, "Khảo sát", _staff); // lập kế hoạch công việc từ khi đề xuất
        _app.User.UserId = _staff;
        Assert.Equal("PRJ_TIMESHEET_TASK_CLOSED", (await _app.Send(new CreateTimesheetCommand(task.Task.Id, Today, 60))).Error.Code);
        _app.User.UserId = _author;

        // Trả bổ sung → kế hoạch về nháp, dự án vẫn là đề xuất.
        var first = (await _app.Send(new SubmitProjectCommand(id))).Value;
        await Decide(first.Id, WorkflowTaskDecision.Returned);
        var returned = await GetAsync(id);
        Assert.Equal("Draft", returned.Project.Status);
        Assert.Equal("Draft", returned.Pending!.Baseline.Status);

        var second = (await _app.Send(new SubmitProjectCommand(id))).Value;
        await Decide(second.Id, WorkflowTaskDecision.Approved);
        var active = await GetAsync(id);
        Assert.Equal("Active", active.Project.Status);
        Assert.Equal(1, active.Project.BaselineVersion);
        Assert.Equal("Approved", active.Current!.Baseline.Status);
        Assert.Null(active.Pending);
        Assert.Equal("Planned", Assert.Single(active.Milestones).Status);
        Assert.Contains(active.Current.Plan.Tasks, t => t.TaskId == task.Task.Id); // công việc chụp lúc trình

        Assert.True((await _app.Send(new CreateBudgetCommand("NS-DA01", null, id, new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31), "VND",
            [new BudgetLineInput("TB", 100, 0)]))).IsSuccess);
    }

    [Fact]
    public async Task Rejected_plan_returns_to_draft_and_project_can_be_cancelled()
    {
        await SeedAsync();
        var id = (await CreateAsync("DA-02")).Value.Project.Id;
        var instance = (await _app.Send(new SubmitProjectCommand(id))).Value;
        Assert.Equal("PRJ_BASELINE_PENDING_EXISTS", (await _app.Send(new CancelProjectCommand(id, V((await GetAsync(id)).RowVersion)))).Error.Code);
        await Decide(instance.Id, WorkflowTaskDecision.Rejected);
        Assert.Equal("Draft", (await GetAsync(id)).Pending!.Baseline.Status);

        var cancelled = await _app.Send(new CancelProjectCommand(id, V((await GetAsync(id)).RowVersion)));
        Assert.Equal("Cancelled", cancelled.Value.Project.Status);
        Assert.Equal("PRJ_PROJECT_NOT_OPEN", (await _app.Send(new CreateProjectTaskCommand(id, null, "Việc", _pm, null))).Error.Code);
    }

    [Fact]
    public async Task Plan_requires_a_milestone_and_active_owner()
    {
        await SeedAsync();
        var noMilestone = await _app.Send(new CreateProjectCommand("DA-03", "Dự án", _pm, Plan() with { Milestones = [] }));
        Assert.Equal(ErrorType.Validation, noMilestone.Error.Type);
        var unknownOwner = await _app.Send(new CreateProjectCommand("DA-03", "Dự án", Guid.NewGuid(), Plan())); // tài khoản không tồn tại
        Assert.True(unknownOwner.Error.FieldErrors!.ContainsKey("ownerUserId"));
        Assert.True((await CreateAsync("DA-03")).IsSuccess);
        Assert.Equal(ErrorType.Conflict, (await CreateAsync("DA-03")).Error.Type); // mã dự án duy nhất trong công ty
    }

    // ---- FR-PRJ-005 thay đổi phạm vi (UAT-097, SQ13 alt "thay đổi phạm vi hoặc thời hạn") ----

    [Fact]
    public async Task UAT097_change_needs_approval_keeps_baseline_and_compares_versions()
    {
        await SeedAsync();
        var project = await ActiveProjectAsync("DA-10");
        var id = project.Project.Id;
        var survey = Assert.Single(project.Milestones);
        var task = await TaskAsync(id, "Khảo sát", _staff, due: new DateTimeOffset(2026, 12, 1, 10, 0, 0, TimeSpan.Zero));

        // Bản 2 thiếu lý do → 400.
        Assert.Equal(ErrorType.Validation, (await _app.Send(new CreateBaselineChangeCommand(id, Plan(new DateOnly(2027, 6, 30), null,
            new PlanMilestoneInput(survey.Id, survey.Name, survey.DueDate))))).Error.Type);

        var change = await _app.Send(new CreateBaselineChangeCommand(id, Plan(new DateOnly(2027, 6, 30), "Mở rộng sang khoa Nhi",
            new PlanMilestoneInput(survey.Id, survey.Name, new DateOnly(2027, 1, 15)),
            new PlanMilestoneInput(null, "Triển khai khoa Nhi", new DateOnly(2027, 5, 31)))));
        Assert.True(change.IsSuccess);
        Assert.Equal(2, change.Value.Baseline.VersionNumber);
        Assert.Equal("PRJ_BASELINE_PENDING_EXISTS", (await _app.Send(new CreateBaselineChangeCommand(id, Plan(reason: "Khác",
            milestones: new PlanMilestoneInput(survey.Id, survey.Name, survey.DueDate))))).Error.Code);
        // Chưa duyệt: dự án giữ kế hoạch gốc.
        Assert.Equal(new DateOnly(2027, 3, 31), (await GetAsync(id)).Project.EndDate);

        await _app.Send(new UpdateProjectTaskCommand(task.Task.Id, V(task.RowVersion), null, task.Task.Name, _staff,
            new DateTimeOffset(2027, 1, 10, 10, 0, 0, TimeSpan.Zero), "Theo phạm vi mới"));
        var instance = (await _app.Send(new SubmitProjectCommand(id))).Value;
        await Decide(instance.Id, WorkflowTaskDecision.Approved);

        var after = await GetAsync(id);
        Assert.Equal(2, after.Project.BaselineVersion);
        Assert.Equal(new DateOnly(2027, 6, 30), after.Project.EndDate);
        Assert.Equal(2, after.Milestones.Count);
        Assert.Equal(new DateOnly(2027, 1, 15), after.Milestones.Single(m => m.Id == survey.Id).DueDate);
        var versions = (await _app.Send(new ListBaselinesQuery(id))).Value;
        Assert.Equal(["Superseded", "Approved"], versions.Select(v => v.Baseline.Status));
        Assert.Equal(new DateOnly(2027, 3, 31), versions[0].Baseline.EndDate); // kế hoạch gốc giữ nguyên

        var diff = (await _app.Send(new CompareBaselinesQuery(id, 1, 2))).Value;
        Assert.Contains(diff.Fields, f => f.Field == "EndDate" && f.From == "2027-03-31" && f.To == "2027-06-30");
        Assert.Contains(diff.Milestones, m => m.MilestoneId == survey.Id && m.Change == "Changed" && m.ToDueDate == new DateOnly(2027, 1, 15));
        Assert.Contains(diff.Milestones, m => m.Name == "Triển khai khoa Nhi" && m.Change == "Added");
        Assert.Contains(diff.Tasks, t => t.TaskId == task.Task.Id && t.Change == "Added"); // lập sau kế hoạch gốc

        // Bản 3 bỏ mốc mới → mốc đó Cancelled khi duyệt.
        var nhi = after.Milestones.Single(m => m.Id != survey.Id);
        await _app.Send(new CreateBaselineChangeCommand(id, Plan(new DateOnly(2027, 6, 30), "Thu hẹp phạm vi",
            new PlanMilestoneInput(survey.Id, survey.Name, new DateOnly(2027, 1, 15)))));
        await Decide((await _app.Send(new SubmitProjectCommand(id))).Value.Id, WorkflowTaskDecision.Approved);
        Assert.Equal("Cancelled", (await GetAsync(id)).Milestones.Single(m => m.Id == nhi.Id).Status);
    }

    [Fact]
    public async Task Change_cannot_drop_or_move_a_milestone_already_submitted_for_acceptance()
    {
        await SeedAsync();
        var project = await ActiveProjectAsync("DA-11");
        var milestone = Assert.Single(project.Milestones);
        Assert.True((await _app.Send(new SubmitMilestoneCommand(milestone.Id, await MilestoneVersionAsync(milestone), await DocumentAsync("BB-11"), "Đạt"))).IsSuccess);

        var dropped = await _app.Send(new CreateBaselineChangeCommand(project.Project.Id, Plan(reason: "Bỏ mốc",
            milestones: new PlanMilestoneInput(null, "Mốc khác", new DateOnly(2027, 2, 1)))));
        Assert.Equal("PRJ_MILESTONE_LOCKED", dropped.Error.Code);
        var moved = await _app.Send(new CreateBaselineChangeCommand(project.Project.Id, Plan(reason: "Lùi hạn",
            milestones: new PlanMilestoneInput(milestone.Id, milestone.Name, new DateOnly(2027, 2, 1)))));
        Assert.Equal("PRJ_MILESTONE_LOCKED", moved.Error.Code);
    }

    // ---- FR-PRJ-002 kế hoạch công việc, NV-08 phụ thuộc (UAT-094) ----

    [Fact]
    public async Task UAT094_dependencies_block_cycles_and_due_change_records_reason()
    {
        await SeedAsync();
        var id = (await ActiveProjectAsync("DA-20")).Project.Id;
        var a = await TaskAsync(id, "A", _staff, due: new DateTimeOffset(2026, 11, 20, 10, 0, 0, TimeSpan.Zero));
        var b = await TaskAsync(id, "B", _staff);
        var c = await TaskAsync(id, "C", _staff);
        Assert.True((await _app.Send(new AddTaskDependencyCommand(b.Task.Id, a.Task.Id))).IsSuccess);
        Assert.True((await _app.Send(new AddTaskDependencyCommand(c.Task.Id, b.Task.Id))).IsSuccess);
        Assert.Equal("PRJ_DEPENDENCY_CYCLE", (await _app.Send(new AddTaskDependencyCommand(a.Task.Id, c.Task.Id))).Error.Code);
        Assert.Equal("PRJ_DEPENDENCY_CYCLE", (await _app.Send(new AddTaskDependencyCommand(a.Task.Id, a.Task.Id))).Error.Code);
        Assert.Equal("PRJ_DEPENDENCY_EXISTS", (await _app.Send(new AddTaskDependencyCommand(b.Task.Id, a.Task.Id))).Error.Code);
        var other = (await ActiveProjectAsync("DA-21")).Project.Id;
        var foreign = await TaskAsync(other, "X", _staff);
        Assert.Equal(ErrorType.Validation, (await _app.Send(new AddTaskDependencyCommand(foreign.Task.Id, a.Task.Id))).Error.Type);

        // Cha – con không tạo vòng: không chọn con cháu làm cha.
        var child = await TaskAsync(id, "A.1", _staff, a.Task.Id);
        var current = (await _app.Send(new GetProjectTaskQuery(a.Task.Id))).Value;
        Assert.Equal(ErrorType.Validation, (await _app.Send(new UpdateProjectTaskCommand(a.Task.Id, V(current.RowVersion), child.Task.Id, "A", _staff,
            current.Task.DueAt, null))).Error.Type);

        // Đổi hạn khi dự án đang thực hiện: bắt buộc lý do, ghi Audit_Log.
        var later = new DateTimeOffset(2026, 11, 30, 10, 0, 0, TimeSpan.Zero);
        var noReason = await _app.Send(new UpdateProjectTaskCommand(a.Task.Id, V(current.RowVersion), null, "A", _staff, later, null));
        Assert.True(noReason.Error.FieldErrors!.ContainsKey("reason"));
        Assert.True((await _app.Send(new UpdateProjectTaskCommand(a.Task.Id, V(current.RowVersion), null, "A", _staff, later, "Chờ thiết bị"))).IsSuccess);
        Assert.True(await _app.Sys(db => db.AuditLogs.AnyAsync(l => l.ResourceType == "Project_Task" && l.Action == "Change_Due"
                                                                    && l.BeforeAfter!.Contains("Chờ thiết bị"))));
    }

    [Fact]
    public async Task NV08_successor_cannot_start_before_predecessor_finishes()
    {
        await SeedAsync();
        var id = (await ActiveProjectAsync("DA-22")).Project.Id;
        var a = await TaskAsync(id, "Khảo sát", _staff);
        var b = await TaskAsync(id, "Thiết kế", _staff);
        await _app.Send(new AddTaskDependencyCommand(b.Task.Id, a.Task.Id));

        Assert.Equal("PRJ_PREDECESSOR_NOT_FINISHED", (await _app.Send(new AddTaskUpdateCommand(b.Task.Id, "Progress", 10, null, null))).Error.Code);
        var bNow = (await _app.Send(new GetProjectTaskQuery(b.Task.Id))).Value;
        Assert.Equal("PRJ_PREDECESSOR_NOT_FINISHED", (await _app.Send(new CompleteProjectTaskCommand(b.Task.Id, V(bNow.RowVersion)))).Error.Code);
        Assert.True((await _app.Send(new AddTaskUpdateCommand(b.Task.Id, "Comment", null, "Chuẩn bị tài liệu", null))).IsSuccess); // trao đổi vẫn được

        var aNow = (await _app.Send(new GetProjectTaskQuery(a.Task.Id))).Value;
        Assert.Equal("Completed", (await _app.Send(new CompleteProjectTaskCommand(a.Task.Id, V(aNow.RowVersion)))).Value.Task.Status);
        var progressed = await _app.Send(new AddTaskUpdateCommand(b.Task.Id, "Progress", 40, null, null));
        Assert.Equal("In_Progress", progressed.Value.Task.Status);
        Assert.Equal(40, progressed.Value.Task.Progress);
    }

    // ---- FR-PRJ-003 thực hiện và phối hợp (UAT-095) ----

    [Fact]
    public async Task UAT095_collaborator_updates_only_own_tasks_and_subtasks()
    {
        await SeedAsync();
        var id = (await ActiveProjectAsync("DA-30")).Project.Id;
        var mine = await TaskAsync(id, "Khảo sát khoa", _staff);
        var sub = await TaskAsync(id, "Phỏng vấn", _pm, mine.Task.Id);
        var sibling = await TaskAsync(id, "Mua sắm", _pm);

        _app.Permissions.Denied.Add(ProjectPermissions.ProjectManage); // người phối hợp: không có quyền quản lý dự án
        _app.User.UserId = _staff;
        Assert.True((await _app.Send(new AddTaskUpdateCommand(mine.Task.Id, "Progress", 30, "Đã khảo sát 3/10 phòng", null))).IsSuccess);
        Assert.True((await _app.Send(new AddTaskUpdateCommand(sub.Task.Id, "Comment", null, "Lịch phỏng vấn tuần sau", null))).IsSuccess);
        Assert.Equal("PRJ_NOT_TASK_COLLABORATOR", (await _app.Send(new AddTaskUpdateCommand(sibling.Task.Id, "Progress", 50, null, null))).Error.Code);
        var siblingNow = (await _app.Send(new GetProjectTaskQuery(sibling.Task.Id))).Value;
        Assert.Equal("PRJ_NOT_TASK_COLLABORATOR", (await _app.Send(new CompleteProjectTaskCommand(sibling.Task.Id, V(siblingNow.RowVersion)))).Error.Code);

        // Vướng mắc → giải quyết; giải quyết lần hai bị chặn.
        var issue = (await _app.Send(new AddTaskUpdateCommand(mine.Task.Id, "Issue", null, "Thiếu phòng họp", null))).Value;
        var issueId = Assert.Single(issue.OpenIssueIds);
        Assert.Equal(ErrorType.Validation, (await _app.Send(new AddTaskUpdateCommand(mine.Task.Id, "Issue", null, null, null))).Error.Type);
        var resolved = (await _app.Send(new AddTaskUpdateCommand(mine.Task.Id, "Issue_Resolved", null, "Mượn phòng hội trường", issueId))).Value;
        Assert.Empty(resolved.OpenIssueIds);
        Assert.Equal("PRJ_ISSUE_NOT_OPEN", (await _app.Send(new AddTaskUpdateCommand(mine.Task.Id, "Issue_Resolved", null, null, issueId))).Error.Code);
        Assert.Equal(["Progress", "Issue", "Issue_Resolved"], resolved.Updates.Select(u => u.Kind)); // chỉ thêm, giữ lịch sử
    }

    // ---- FR-PRJ-004 thời gian công việc (UAT-096, BR-TIME-02) ----

    [Fact]
    public async Task UAT096_timesheet_is_approved_by_task_owner_and_never_feeds_attendance()
    {
        await SeedAsync();
        var id = (await ActiveProjectAsync("DA-40")).Project.Id;
        var task = await TaskAsync(id, "Khảo sát", _staff);
        var pmTask = await TaskAsync(id, "Điều phối", _pm);

        _app.User.UserId = _staff;
        Assert.Equal(ErrorType.Validation, (await _app.Send(new CreateTimesheetCommand(task.Task.Id, Today.AddDays(1), 60))).Error.Type);
        var draft = (await _app.Send(new CreateTimesheetCommand(task.Task.Id, Today, 480))).Value;
        Assert.Equal("PRJ_DAY_MINUTES_EXCEEDED", (await _app.Send(new CreateTimesheetCommand(task.Task.Id, Today, 1000))).Error.Code);
        var submitted = (await _app.Send(new SubmitTimesheetCommand(draft.Id, V(draft.RowVersion)))).Value;
        // Nhân viên là người phụ trách công việc nhưng không tự duyệt thời gian của mình.
        Assert.Equal("PRJ_SELF_APPROVAL", (await _app.Send(new ApproveTimesheetCommand(submitted.Id, V(submitted.RowVersion)))).Error.Code);
        _app.User.UserId = _author; // không phụ trách công việc, không chủ trì dự án
        Assert.Equal("PRJ_NOT_TIMESHEET_APPROVER", (await _app.Send(new ApproveTimesheetCommand(submitted.Id, V(submitted.RowVersion)))).Error.Code);

        _app.User.UserId = _pm; // chủ dự án
        var returned = (await _app.Send(new ReturnTimesheetCommand(submitted.Id, V(submitted.RowVersion), "Ghi rõ phòng khảo sát"))).Value;
        Assert.Equal("Draft", returned.Status);
        _app.User.UserId = _staff;
        var resubmitted = (await _app.Send(new SubmitTimesheetCommand(returned.Id, V(returned.RowVersion)))).Value;
        _app.User.UserId = _pm;
        var approved = (await _app.Send(new ApproveTimesheetCommand(resubmitted.Id, V(resubmitted.RowVersion)))).Value;
        Assert.Equal("Approved", approved.Status);
        _app.User.UserId = _staff;
        Assert.Equal("PRJ_TIMESHEET_NOT_DRAFT", (await _app.Send(new UpdateTimesheetCommand(approved.Id, V(approved.RowVersion), Today, 300))).Error.Code);

        // Người phụ trách tự ghi cho công việc của mình: không tự duyệt.
        var own = await TimesheetAsync(_pm, pmTask.Task.Id, Today, 120);
        _app.User.UserId = _pm;
        Assert.Equal("PRJ_SELF_APPROVAL", (await _app.Send(new ApproveTimesheetCommand(own.Id, V(own.RowVersion)))).Error.Code);

        // BR-TIME-02: thời gian dự án là đại lượng riêng – không sinh dòng công/làm thêm ở TIME.
        Assert.Equal(0, await _app.Time(db => db.Attendances.CountAsync()));
        Assert.Equal(0, await _app.Time(db => db.AttendanceAdjustments.CountAsync()));
    }

    // ---- FR-PRJ-007 nghiệm thu (UAT-099, SQ13 else "đủ đầu ra nghiệm thu") ----

    [Fact]
    public async Task UAT099_completed_tasks_do_not_accept_or_close_the_project()
    {
        await SeedAsync();
        var project = await ActiveProjectAsync("DA-50");
        var id = project.Project.Id;
        var milestone = Assert.Single(project.Milestones);
        var task = await TaskAsync(id, "Khảo sát", _staff);
        await _app.Send(new CompleteProjectTaskCommand(task.Task.Id, V(task.RowVersion)));

        Assert.Equal("Active", (await GetAsync(id)).Project.Status);
        Assert.Equal("Planned", (await GetAsync(id)).Milestones.Single().Status);
        Assert.Equal("PRJ_CLOSE_CONDITIONS_NOT_MET", (await _app.Send(new SubmitProjectClosureCommand(id, V((await GetAsync(id)).RowVersion)))).Error.Code);

        Assert.Equal("DOCUMENT_REFERENCE_NOT_FOUND", (await _app.Send(new SubmitMilestoneCommand(milestone.Id, await MilestoneVersionAsync(milestone), Guid.NewGuid(), "Đạt"))).Error.Code);
        var document = await DocumentAsync("BB-50");
        var first = (await _app.Send(new SubmitMilestoneCommand(milestone.Id, await MilestoneVersionAsync(milestone), document, "Đạt yêu cầu"))).Value;
        await Decide(first.Id, WorkflowTaskDecision.Returned);
        var back = (await GetAsync(id)).Milestones.Single();
        Assert.Equal("Planned", back.Status);
        Assert.Null(back.AcceptanceResult);

        var second = (await _app.Send(new SubmitMilestoneCommand(milestone.Id, await MilestoneVersionAsync(milestone), document, "Đạt yêu cầu"))).Value;
        await Decide(second.Id, WorkflowTaskDecision.Approved);
        var accepted = (await GetAsync(id)).Milestones.Single();
        Assert.Equal("Accepted", accepted.Status);
        Assert.Equal("Đạt yêu cầu", accepted.AcceptanceResult);
        Assert.Equal(document, accepted.DocumentId);

        // Timesheet đang chờ duyệt chặn đóng; duyệt xong mới đóng được (công việc đã hoàn thành không nhận thêm thời gian).
        var report = await TaskAsync(id, "Viết báo cáo", _staff);
        _app.User.UserId = _staff;
        Assert.Equal("PRJ_TIMESHEET_TASK_CLOSED", (await _app.Send(new CreateTimesheetCommand(task.Task.Id, Today, 60))).Error.Code);
        _app.User.UserId = _author;
        var pending = await TimesheetAsync(_staff, report.Task.Id, Today, 60, submit: false);
        _app.User.UserId = _staff;
        await _app.Send(new SubmitTimesheetCommand(pending.Id, V(pending.RowVersion)));
        _app.User.UserId = _author;
        Assert.Equal("PRJ_CLOSE_CONDITIONS_NOT_MET", (await _app.Send(new SubmitProjectClosureCommand(id, V((await GetAsync(id)).RowVersion)))).Error.Code);
        var sheet = (await _app.Send(new ListTimesheetsQuery(id, null, null, null, null))).Value.Single();
        _app.User.UserId = _pm;
        await _app.Send(new ApproveTimesheetCommand(sheet.Id, V(sheet.RowVersion)));
        _app.User.UserId = _author;

        // C13 (chốt 2026-12-12, AC10): công việc "Viết báo cáo" còn mở → chặn đóng; hoàn thành rồi mới trình đóng được.
        Assert.Equal("PRJ_CLOSE_TASKS_OPEN", (await _app.Send(new SubmitProjectClosureCommand(id, V((await GetAsync(id)).RowVersion)))).Error.Code);
        var reportNow = (await _app.Send(new GetProjectTaskQuery(report.Task.Id))).Value;
        Assert.True((await _app.Send(new CompleteProjectTaskCommand(report.Task.Id, V(reportNow.RowVersion)))).IsSuccess);

        var closure = (await _app.Send(new SubmitProjectClosureCommand(id, V((await GetAsync(id)).RowVersion)))).Value;
        await Decide(closure.Id, WorkflowTaskDecision.Approved);
        Assert.Equal("Closed", (await GetAsync(id)).Project.Status);
        Assert.Equal("PRJ_PROJECT_NOT_OPEN", (await _app.Send(new CreateProjectTaskCommand(id, null, "Việc mới", _pm, null))).Error.Code);
    }

    // ---- Rà soát luồng 2026-12-11: B6, B13 (đóng dự án bị từ chối), C13 (AC10) ----

    [Fact]
    public async Task C13_B13_project_close_is_rejected_while_tasks_or_corrective_actions_are_open()
    {
        await SeedAsync();
        var project = await ActiveProjectAsync("DA-55");
        var id = project.Project.Id;
        var milestone = Assert.Single(project.Milestones);
        var task = await TaskAsync(id, "Lắp UPS", _staff);
        var risk = (await _app.Send(new Ems.Modules.Risks.Application.Registers.CreateRiskCommand("RR-55", "Mất điện phòng mổ", _pm, "Phòng mổ",
            "Điện yếu", "Hoãn mổ"))).Value;
        var action = (await _app.Send(new Ems.Modules.Risks.Application.Actions.CreateCorrectiveActionCommand(risk.Risk.Id, null, task.Task.Id, _staff,
            Today.AddDays(30), "Lắp UPS", "Lắp bộ lưu điện", null, null))).Value;
        var accept = (await _app.Send(new SubmitMilestoneCommand(milestone.Id, await MilestoneVersionAsync(milestone), await DocumentAsync("BB-55"), "Đạt"))).Value;
        await Decide(accept.Id, WorkflowTaskDecision.Approved);

        // Công việc còn mở → chặn đóng.
        Assert.Equal("PRJ_CLOSE_TASKS_OPEN", (await _app.Send(new SubmitProjectClosureCommand(id, V((await GetAsync(id)).RowVersion)))).Error.Code);
        var taskNow = (await _app.Send(new GetProjectTaskQuery(task.Task.Id))).Value;
        Assert.True((await _app.Send(new CompleteProjectTaskCommand(task.Task.Id, V(taskNow.RowVersion)))).IsSuccess);

        // Hành động khắc phục gắn công việc của dự án chưa đóng/hủy → vẫn chặn.
        Assert.Equal("PRJ_CLOSE_ACTIONS_OPEN", (await _app.Send(new SubmitProjectClosureCommand(id, V((await GetAsync(id)).RowVersion)))).Error.Code);
        Assert.Equal("Active", (await GetAsync(id)).Project.Status);
        Assert.True((await _app.Send(new Ems.Modules.Risks.Application.Actions.CancelCorrectiveActionCommand(action.Action.Id, V(action.RowVersion),
            "Thay bằng phương án khác"))).IsSuccess);

        // B6: If-Match cũ → 412, không mở quy trình.
        byte[] stale = [9, 9, 9, 9, 9, 9, 9, 9];
        var conflict = await _app.Send(new SubmitProjectClosureCommand(id, stale));
        Assert.Equal((ErrorType.PreconditionFailed, "VERSION_MISMATCH"), (conflict.Error.Type, conflict.Error.Code));

        var closure = (await _app.Send(new SubmitProjectClosureCommand(id, V((await GetAsync(id)).RowVersion)))).Value;
        await Decide(closure.Id, WorkflowTaskDecision.Approved);
        Assert.Equal("Closed", (await GetAsync(id)).Project.Status);
    }

    [Fact]
    public async Task B6_milestone_submit_with_stale_row_version_returns_412()
    {
        await SeedAsync();
        var project = await ActiveProjectAsync("DA-56");
        var milestone = Assert.Single(project.Milestones);
        var result = await _app.Send(new SubmitMilestoneCommand(milestone.Id, [1, 2, 3, 4, 5, 6, 7, 8], await DocumentAsync("BB-56"), "Đạt"));
        Assert.Equal((ErrorType.PreconditionFailed, "VERSION_MISMATCH"), (result.Error.Type, result.Error.Code));
        Assert.Equal("Planned", (await GetAsync(project.Project.Id)).Milestones.Single().Status);
    }

    // ---- FR-PRJ-006 chi phí và nguồn lực (UAT-098) ----

    [Fact]
    public async Task UAT098_cost_traces_sources_and_labor_without_double_counting()
    {
        await SeedAsync();
        var id = (await ActiveProjectAsync("DA-60")).Project.Id;
        var task = await TaskAsync(id, "Khảo sát", _staff);

        var budget = (await _app.Send(new CreateBudgetCommand("NS-DA60", null, id, new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31), "VND",
            [new BudgetLineInput("TB", 300_000_000, 0)]))).Value;
        await _app.ApproveAsync("Budget", budget.Budget.Id);
        var request = await _app.Send(new CreatePurchaseRequestCommand(_unit, id, "NC-60", "Máy đo cho dự án",
            [new PurchaseRequestLineInput(null, "Máy đo", 1, 20_000_000, budget.Lines[0].Id)]));
        Assert.True(request.IsSuccess);

        // Đơn giá theo chức danh từ 05/11; timesheet 03/11 không có đơn giá → ghi thiếu, không tính 0.
        Assert.True((await _app.Send(new CreateLaborRateCommand(_position, 200_000, "vnd", new DateOnly(2026, 11, 5)))).IsSuccess);
        Assert.Equal("PRJ_RATE_OVERLAP", (await _app.Send(new CreateLaborRateCommand(_position, 250_000, "VND", new DateOnly(2026, 12, 1)))).Error.Code);
        var t1 = await TimesheetAsync(_staff, task.Task.Id, Today, 90);
        var t2 = await TimesheetAsync(_staff, task.Task.Id, new DateOnly(2026, 11, 3), 60);
        await TimesheetAsync(_staff, task.Task.Id, new DateOnly(2026, 11, 9), 30); // còn chờ duyệt: không tính
        _app.User.UserId = _pm;
        await _app.Send(new ApproveTimesheetCommand(t1.Id, V(t1.RowVersion)));
        await _app.Send(new ApproveTimesheetCommand(t2.Id, V(t2.RowVersion)));
        _app.User.UserId = _author;

        // Vật tư xuất cho dự án qua giữ chỗ nguồn Project.
        var wh = (await _app.Send(new CreateWarehouseCommand(_unit, "KHO-A", "Kho chính"))).Value.Id;
        var item = (await _app.Send(new CreateItemCommand("GT", "Găng tay", "Đôi", "Quantity"))).Value.Item.Id;
        var at = new DateTimeOffset(2026, 11, 10, 2, 0, 0, TimeSpan.Zero);
        var receipt = (await _app.Send(new CreateStockMovementCommand("Receipt", wh, null, "PN-01", at, [new StockMovementLineInput(item, 50, UnitPrice: 1000)])))
            .Value;
        await _app.Send(new SubmitStockMovementCommand(receipt.Movement.Id, V(receipt.RowVersion)));
        Assert.Equal(ErrorType.Validation, (await _app.Send(new CreateStockReservationCommand(wh, item, null, 5, null, _unit, id))).Error.Type);
        var reservation = (await _app.Send(new CreateStockReservationCommand(wh, item, null, 10, null, null, id))).Value;
        Assert.Equal("Project", reservation.Reservation.SourceType);
        var issue = (await _app.Send(new CreateStockMovementCommand("Issue", wh, null, "PX-01", at,
            [new StockMovementLineInput(item, 8, SourceLineId: reservation.Reservation.Id)]))).Value;
        await _app.Send(new SubmitStockMovementCommand(issue.Movement.Id, V(issue.RowVersion)));

        var cost = (await _app.Send(new GetProjectCostQuery(id))).Value;
        var fin = Assert.Single(cost.Budgets);
        Assert.Equal(300_000_000, fin.TotalAmount);
        Assert.Equal("NC-60", Assert.Single(cost.PurchaseRequests).Number);
        var material = Assert.Single(cost.Materials);
        Assert.Equal(8, material.NetQuantity);
        Assert.Equal(150, cost.Labor.ApprovedMinutes);
        Assert.Equal(300_000, Assert.Single(cost.Labor.Amounts!).Amount); // 90 phút × 200.000/giờ
        Assert.Equal(60, cost.Labor.MinutesWithoutRate);
        Assert.Equal(new DateOnly(2026, 11, 3), Assert.Single(cost.Labor.Gaps).WorkDate);
        // Tổng = thực chi FIN (0) + nhân công; cam kết, nhu cầu mua, vật tư không cộng vào.
        Assert.Equal(new CurrencyAmountDto("VND", 300_000), Assert.Single(cost.Totals));
        Assert.False(string.IsNullOrWhiteSpace(cost.Basis));

        // Dự án chưa duyệt: không giữ chỗ vật tư.
        var draft = (await CreateAsync("DA-61")).Value.Project.Id;
        Assert.Equal("INV_PROJECT_NOT_ACTIVE", (await _app.Send(new CreateStockReservationCommand(wh, item, null, 1, null, null, draft))).Error.Code);
    }

    // ---- FR-PRJ-008 báo cáo tiến độ (UAT-100, API-PRJ-06) ----

    [Fact]
    public async Task UAT100_report_records_generation_time_basis_overdue_and_load()
    {
        await SeedAsync();
        var id = (await ActiveProjectAsync("DA-70")).Project.Id;
        var parent = await TaskAsync(id, "Giai đoạn 1", _pm);
        var leafA = await TaskAsync(id, "Khảo sát", _staff, parent.Task.Id, new DateTimeOffset(2026, 11, 9, 10, 0, 0, TimeSpan.Zero)); // quá hạn
        var leafB = await TaskAsync(id, "Báo cáo", _staff, parent.Task.Id);
        await _app.Send(new AddTaskUpdateCommand(leafA.Task.Id, "Progress", 50, null, null));
        await _app.Send(new CompleteProjectTaskCommand(leafB.Task.Id, V(leafB.RowVersion)));
        await _app.Send(new AddTaskUpdateCommand(leafA.Task.Id, "Issue", null, "Thiếu số liệu", null));
        await TimesheetAsync(_staff, leafA.Task.Id, Today, 240);

        var report = (await _app.Send(new GetProjectReportQuery(new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30), id))).Value;
        Assert.Equal(_app.Clock.Now, report.GeneratedAt);
        Assert.Equal(ProjectReportHandlers.ProgressBasis, report.ProgressBasis);
        var row = Assert.Single(report.Projects);
        Assert.Equal(75, row.ProgressPercent); // (50 + 100) / 2 công việc lá
        Assert.Equal(3, row.Tasks);
        Assert.Equal(1, row.CompletedTasks);
        Assert.Equal(1, row.OverdueTasks);
        Assert.Equal(1, row.OpenIssues);
        Assert.NotNull(row.LastUpdatedAt);
        var load = Assert.Single(report.ResourceLoad);
        Assert.Equal((_staffEmployee, 0, 240), (load.EmployeeId, load.ApprovedMinutes, load.SubmittedMinutes));
        Assert.Equal(ErrorType.Validation, (await _app.Send(new GetProjectReportQuery(Today, Today.AddDays(-1), null))).Error.Type);
    }

    // ---- Phạm vi và quyền (chốt 2026-11-12, BR-IAM-02) ----

    [Fact]
    public async Task Scope_self_and_department_limit_visible_projects_and_admin_has_none()
    {
        await SeedAsync();
        var mine = (await CreateAsync("DA-80", _pm)).Value.Project.Id;
        var others = (await CreateAsync("DA-81", _approver)).Value.Project.Id; // chủ trì không thuộc đơn vị nào

        _app.User.UserId = _pm;
        _app.Permissions.Scopes[ProjectPermissions.ProjectRead] = [new PermissionScope(ScopeTypes.Self, null)];
        Assert.Equal([mine], (await _app.Send(new ListProjectsQuery(new(1, 50, null), null, null))).Value.Items.Select(p => p.Id));
        Assert.Equal(ErrorType.NotFound, (await _app.Send(new GetProjectQuery(others))).Error.Type);

        _app.User.UserId = _author;
        _app.Permissions.Scopes[ProjectPermissions.ProjectRead] = [new PermissionScope(ScopeTypes.Department, _unit)];
        Assert.Equal([mine], (await _app.Send(new ListProjectsQuery(new(1, 50, null), null, null))).Value.Items.Select(p => p.Id));
        _app.Permissions.Scopes[ProjectPermissions.ProjectRead] = [new PermissionScope(ScopeTypes.AssignedRecord, others)];
        Assert.Equal([others], (await _app.Send(new ListProjectsQuery(new(1, 50, null), null, null))).Value.Items.Select(p => p.Id));

        // Self: chỉ đề xuất do chính mình chủ trì.
        _app.Permissions.Scopes[ProjectPermissions.ProjectCreate] = [new PermissionScope(ScopeTypes.Self, null)];
        _app.User.UserId = _staff;
        Assert.Equal("USER_REFERENCE_NOT_FOUND", (await CreateAsync("DA-82", _pm)).Error.Code);
        Assert.True((await CreateAsync("DA-82", _staff)).IsSuccess);

        // ADMIN kỹ thuật không có quyền PRJ (ma trận sổ 06).
        _app.Permissions.AllowAll = false;
        _app.Permissions.Scopes.Clear();
        Assert.Equal(ErrorType.Forbidden, (await _app.Send(new ListProjectsQuery(new(1, 50, null), null, null))).Error.Type);
    }

    [Fact]
    public void Dependency_reachability_detects_indirect_cycles()
    {
        var a = Guid.NewGuid();
        var b = Guid.NewGuid();
        var c = Guid.NewGuid();
        var company = Guid.NewGuid();
        IReadOnlyList<ProjectTaskDependency> edges = [ProjectTaskDependency.Create(company, a, b), ProjectTaskDependency.Create(company, b, c)];
        Assert.True(TaskHandlers.Reaches(edges, a, c));
        Assert.False(TaskHandlers.Reaches(edges, c, a));
    }

    public void Dispose() => _app.Dispose();
}
