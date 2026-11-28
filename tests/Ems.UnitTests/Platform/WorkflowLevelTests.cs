using Ems.Modules.Documents.Application.Documents;
using Ems.Modules.HumanResource.Application.Employees;
using Ems.Modules.Organization.Application.Branches;
using Ems.Modules.Organization.Application.Departments;
using Ems.Modules.Organization.Application.Positions;
using Ems.Modules.Platform.Application.Definitions;
using Ems.Modules.Platform.Application.Tasks;
using Ems.Modules.Platform.Domain;
using Ems.Modules.Security.Domain;
using Ems.Modules.Security.Domain.Users;
using Ems.SharedKernel.Domain;
using Ems.UnitTests.Support;
using Microsoft.EntityFrameworkCore;

namespace Ems.UnitTests.Platform;

/// <summary>
/// Duyệt theo cấp quản lý (chốt 2026-11-28): trưởng khoa/phòng → đơn vị cấp trên → cấp cao nhất → chi nhánh, tuần tự;
/// bỏ qua cấp trùng người (chính người trình / đã duyệt ở cấp trước); bước chỉ áp dụng cho một số loại hồ sơ.
/// Cây: Ban giám đốc (gốc, chi nhánh CS1) → Khối Nội (cha trống người phụ trách) … → Khối Lâm sàng → Khoa Nội (không gắn chi nhánh).
/// </summary>
public sealed class WorkflowLevelTests : IDisposable
{
    private readonly TestApp _app = new();
    private readonly Dictionary<string, Guid> _users = [];
    private Guid _khoaNoi;

    private async Task<Guid> Person(string code, string login)
    {
        var employee = (await _app.Send(new CreateEmployeeCommand(code, login, null, null, null, null, null))).Value;
        var user = await _app.Sec(async db =>
        {
            var u = User.Create(_app.User.CompanyId, login, UserType.Employee, employee.Id, null);
            db.Users.Add(u);
            await db.SaveChangesAsync();
            return u.Id;
        });
        _users[login] = user;
        return employee.Id;
    }

    private async Task<Guid> Unit(string code, Guid? branch, Guid? parent, Guid? manager)
    {
        var department = (await _app.Send(new CreateDepartmentCommand(code, code, branch, parent, new DateOnly(2020, 1, 1), null, manager))).Value;
        await _app.ApproveAsync("Department", department.Id);
        return department.Id;
    }

    /// <summary>Giám đốc (gốc), trưởng khối lâm sàng (cấp trên), trưởng khoa Nội, trưởng chi nhánh; nhân viên "dieuduong" ở Khoa Nội.</summary>
    private async Task Organization(bool branchManagerIsDirector = false)
    {
        var director = await Person("GD", "giamdoc");
        var block = await Person("TKLS", "truongkhoi");
        var head = await Person("TKN", "truongkhoa");
        var branchHead = branchManagerIsDirector ? director : await Person("TCN", "truongchinhanh");
        var staff = await Person("DD", "dieuduong");

        var branch = (await _app.Send(new CreateBranchCommand("CS1", "Cơ sở 1", null))).Value;
        Assert.True((await _app.Send(new SetBranchManagerCommand(branch.Id, branchHead))).IsSuccess);

        var board = await Unit("BGD", branch.Id, null, director);
        var clinical = await Unit("KLS", null, board, block);
        var empty = await Unit("TRONG", null, clinical, null); // cấp trung gian chưa có người phụ trách → đi tiếp lên
        _khoaNoi = await Unit("KN", null, empty, head);
        var position = (await _app.Send(new CreatePositionCommand(_khoaNoi, "DD", "Điều dưỡng", 10, null))).Value;
        await _app.Send(new CreateAssignmentCommand(staff, position.Id, _khoaNoi, true, new DateOnly(2025, 1, 1), null));
        var headPosition = (await _app.Send(new CreatePositionCommand(_khoaNoi, "TK", "Trưởng khoa", 1, null))).Value;
        await _app.Send(new CreateAssignmentCommand(head, headPosition.Id, _khoaNoi, true, new DateOnly(2025, 1, 1), null));
    }

    private async Task Process(string json, string code = "QT-VB")
    {
        var definition = (await _app.Send(new CreateWorkflowDefinitionCommand(code, "Duyệt văn bản", "Document"))).Value;
        var draft = await _app.Send(new CreateWorkflowVersionCommand(definition.Id, json, _app.Clock.Now.AddDays(-1)));
        Assert.True(draft.IsSuccess, draft.IsFailure ? draft.Error.Message : null);
        Assert.True((await _app.Send(new ActivateWorkflowVersionCommand(draft.Value.Id, Convert.FromBase64String(draft.Value.RowVersion)))).IsSuccess);
    }

    private static string Levels(params string[] levels) => Levels(false, levels);

    /// <param name="requiredForLeaders">Mọi bước "bắt buộc cả khi lãnh đạo trình" (chốt 2026-11-28) – để lãnh đạo trình vẫn qua các cấp.</param>
    private static string Levels(bool requiredForLeaders, params string[] levels) =>
        "{ \"steps\": [" + string.Join(",", levels.Select((l, i) =>
            $$"""{ "code": "CAP_{{i + 1}}", "order": {{i + 1}}, "requiredForLeaders": {{(requiredForLeaders ? "true" : "false")}}, "approver": { "type": "ManagerLevel", "level": "{{l}}" } }""")) + "] }";

    private async Task<WorkflowInstance> SubmitAs(string login, string type = "Quy_Trinh")
    {
        _app.User.UserId = _users[login];
        var document = (await _app.Send(new CreateDocumentCommand($"VB-{login}-{type}", "Văn bản", type, "Noi_Bo"))).Value;
        await _app.Send(new UploadDocumentVersionCommand(document.Id, "a.pdf", new MemoryStream("%PDF-x"u8.ToArray()), null, null));
        var submitted = await _app.Send(new SubmitDocumentCommand(document.Id));
        Assert.True(submitted.IsSuccess, submitted.IsFailure ? submitted.Error.Code : null);
        return await _app.Sys(db => db.WorkflowInstances.SingleAsync(i => i.Id == submitted.Value.Id));
    }

    private Task<List<WorkflowTask>> Tasks(Guid instanceId) =>
        _app.Sys(db => db.WorkflowTasks.Where(t => t.WorkflowInstanceId == instanceId).OrderBy(t => t.StepCode).ToListAsync());

    private string LoginOf(Guid user) => _users.Single(u => u.Value == user).Key;

    [Fact]
    public void Plan_parses_manager_level_and_categories_and_rejects_unknown_level()
    {
        var plan = WorkflowPlan.Parse("""
            { "steps": [ { "code": "A", "order": 1, "approver": { "type": "ManagerLevel", "level": "Parent" }, "categories": [" QD ", "QD", "CV"] } ] }
            """);
        Assert.Equal("Parent", plan.Steps[0].Approver.Level);
        Assert.Equal(["QD", "CV"], plan.Steps[0].Categories!);
        Assert.Empty(plan.ApplicableSteps(null, "Quy_Trinh"));
        Assert.Single(plan.ApplicableSteps(null, "qd"));
        Assert.Empty(plan.ApplicableSteps(null, null));

        var ex = Assert.Throws<DomainException>(() => WorkflowPlan.Parse(
            """{ "steps": [ { "code": "A", "order": 1, "approver": { "type": "ManagerLevel", "level": "CEO" } } ] }"""));
        Assert.Equal("WORKFLOW_DEFINITION_INVALID", ex.Error.Code);
        Assert.Throws<DomainException>(() => WorkflowPlan.Parse(
            """{ "steps": [ { "code": "A", "order": 1, "approver": { "type": "ManagerLevel" } } ] }"""));
    }

    [Fact]
    public async Task Four_levels_are_assigned_in_order_and_each_level_activates_after_the_lower_one_approves()
    {
        await Organization();
        await Process(Levels("Unit", "Parent", "Top", "Branch"));

        var instance = await SubmitAs("dieuduong");
        Assert.Equal(WorkflowInstanceStatus.In_Review, instance.Status);
        var tasks = await Tasks(instance.Id);
        Assert.Equal(["truongkhoa", "truongkhoi", "giamdoc", "truongchinhanh"], tasks.Select(t => LoginOf(t.AssignedUserId)));
        Assert.Equal([WorkflowTaskStatus.Pending, WorkflowTaskStatus.Waiting, WorkflowTaskStatus.Waiting, WorkflowTaskStatus.Waiting],
            tasks.Select(t => t.Status));

        foreach (var (login, index) in new[] { "truongkhoa", "truongkhoi", "giamdoc", "truongchinhanh" }.Select((l, i) => (l, i)))
        {
            var task = (await Tasks(instance.Id))[index];
            Assert.Equal(WorkflowTaskStatus.Pending, task.Status); // cấp dưới xong mới tới cấp này
            _app.User.UserId = _users[login];
            Assert.True((await _app.Send(new DecideWorkflowTaskCommand(task.Id, WorkflowTaskDecision.Approved, null))).IsSuccess);
        }
        Assert.Equal(WorkflowInstanceStatus.Approved, (await _app.Sys(db => db.WorkflowInstances.SingleAsync(i => i.Id == instance.Id))).Status);
    }

    [Fact]
    public async Task Level_whose_manager_is_the_submitter_or_an_earlier_approver_is_skipped()
    {
        await Organization(branchManagerIsDirector: true);
        // Chốt 2026-11-28: lãnh đạo tự trình thì duyệt luôn, trừ bước bắt buộc → các bước ở đây đều bắt buộc để quy tắc bỏ qua cấp vẫn được kiểm.
        await Process(Levels(true, "Unit", "Parent", "Top", "Branch"));

        // Trưởng khoa tự trình: bỏ cấp khoa; giám đốc kiêm trưởng chi nhánh: bỏ cấp chi nhánh (đã duyệt ở cấp cao nhất).
        var instance = await SubmitAs("truongkhoa");
        var tasks = await Tasks(instance.Id);
        Assert.Equal(["CAP_2", "CAP_3"], tasks.Select(t => t.StepCode));
        Assert.Equal(["truongkhoi", "giamdoc"], tasks.Select(t => LoginOf(t.AssignedUserId)));
        Assert.Equal(WorkflowTaskStatus.Pending, tasks[0].Status);
    }

    [Fact]
    public async Task Missing_branch_manager_holds_the_process_and_steps_can_be_limited_to_document_types()
    {
        await Organization();
        await Process("""
            { "steps": [
              { "code": "KHOA", "order": 1, "approver": { "type": "ManagerLevel", "level": "Unit" } },
              { "code": "GIAM_DOC", "order": 2, "approver": { "type": "ManagerLevel", "level": "Top" }, "categories": ["QD"] } ] }
            """);

        var normal = await SubmitAs("dieuduong", "Quy_Trinh");
        Assert.Equal(["KHOA"], (await Tasks(normal.Id)).Select(t => t.StepCode)); // loại khác: chỉ 1 cấp
        var decision = await SubmitAs("dieuduong", "QD");
        Assert.Equal(["GIAM_DOC", "KHOA"], (await Tasks(decision.Id)).Select(t => t.StepCode)); // Quyết định: 2 cấp

        // Bỏ trưởng chi nhánh → bước chi nhánh không xác định được người duyệt → giữ chờ (FR-SYS-004).
        var branch = await _app.Org(db => db.Branches.SingleAsync());
        await _app.Send(new SetBranchManagerCommand(branch.Id, null));
        await _app.Sys(async db =>
        {
            foreach (var d in await db.WorkflowDefinitions.Where(d => d.ResourceType == "Document").ToListAsync())
                d.ChangeStatus(WorkflowDefinitionStatus.Inactive);
            await db.SaveChangesAsync();
            return 0;
        });
        await Process(Levels("Branch"), "QT-VB-CN");
        var held = await SubmitAs("dieuduong", "CV");
        Assert.Equal(WorkflowInstanceStatus.Submitted, held.Status);
        Assert.Empty(await Tasks(held.Id));
    }

    public void Dispose() => _app.Dispose();
}
