using Ems.BuildingBlocks.Application.Security;
using Ems.Modules.Asset.Application.Assets;
using Ems.Modules.Documents.Application.Documents;
using Ems.Modules.HumanResource.Application;
using Ems.Modules.HumanResource.Application.Employees;
using Ems.Modules.HumanResource.Application.Personnel;
using Ems.Modules.HumanResource.Contracts;
using Ems.Modules.Organization.Application.Departments;
using Ems.Modules.Organization.Application.Positions;
using Ems.Modules.Platform.Domain;
using Ems.Modules.Security.Application.Users;
using Ems.SharedKernel.Results;
using Ems.UnitTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Ems.UnitTests.HumanResource;

/// <summary>
/// HR GĐ 3: FR-HR-002/003/005/006/007, UAT-018/019/021/022/023, SQ01, SQ02, AC01 qua pipeline thật và quy trình SYS thật (Decide + Worker).
/// Đồng hồ: 10/11/2026 10:00 giờ Việt Nam.
/// </summary>
public sealed class PersonnelTests : IDisposable
{
    private readonly TestApp _app = new();
    private Guid _author, _approver, _unit, _position, _employee, _employeeUser, _evaluator, _evaluatorEmployee;
    private int _documents;

    private static readonly DateOnly Today = new(2026, 11, 10);

    private static byte[] V(string rowVersion) => Convert.FromBase64String(rowVersion);

    private async Task SeedAsync()
    {
        _author = _app.User.UserId;
        _unit = (await _app.Send(new CreateDepartmentCommand("KKB", "Khoa Khám bệnh", null, null, new DateOnly(2020, 1, 1), null, null))).Value.Id;
        await _app.ApproveAsync("Department", _unit);
        _position = (await _app.Send(new CreatePositionCommand(_unit, "DD", "Điều dưỡng", 5, null))).Value.Id;
        _employee = (await _app.Send(new CreateEmployeeCommand("NV01", "Nguyễn Văn A", null, null, null, null, null))).Value.Id;
        await _app.Send(new CreateAssignmentCommand(_employee, _position, _unit, true, new DateOnly(2025, 1, 1), null));
        await _app.ApproveAsync("Employee", _employee);
        _employeeUser = (await _app.Send(new CreateUserCommand("nv01", "Employee", _employee, null))).Value.Id;
        // Người đánh giá/phụ trách chọn theo nhân viên có tài khoản (chốt 2026-11-13).
        _evaluatorEmployee = (await _app.Send(new CreateEmployeeCommand("NV02", "Trần Thị B", null, null, null, null, null))).Value.Id;
        await _app.Send(new CreateAssignmentCommand(_evaluatorEmployee, _position, _unit, true, new DateOnly(2025, 1, 1), null));
        await _app.ApproveAsync("Employee", _evaluatorEmployee);
        _evaluator = (await _app.Send(new CreateUserCommand("tk01", "Employee", _evaluatorEmployee, null))).Value.Id;
        _approver = await _app.Sec(async db =>
        {
            var user = Ems.Modules.Security.Domain.Users.User.Create(_app.User.CompanyId, "duyet-hr", Ems.Modules.Security.Domain.UserType.Service, null, null);
            db.Users.Add(user);
            await db.SaveChangesAsync();
            return user.Id;
        });
        foreach (var type in new[] { "Employee_Contract", "Employee_Decision", "Employee_Evaluation" })
        {
            var definition = (await _app.Send(new Ems.Modules.Platform.Application.Definitions.CreateWorkflowDefinitionCommand($"QT-{type}", $"Duyệt {type}",
                type))).Value;
            var json = $$"""{ "steps": [ { "code": "DUYET", "order": 1, "approver": { "type": "Users", "userIds": ["{{_approver}}"] } } ] }""";
            var draft = (await _app.Send(new Ems.Modules.Platform.Application.Definitions.CreateWorkflowVersionCommand(definition.Id, json,
                _app.Clock.Now.AddDays(-1)))).Value;
            await _app.Send(new Ems.Modules.Platform.Application.Definitions.ActivateWorkflowVersionCommand(draft.Id, V(draft.RowVersion)));
        }
    }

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

    private async Task<Guid> DocumentAsync() =>
        (await _app.Send(new CreateDocumentCommand($"VB-{++_documents}", "Văn bản đã ký", "Hop_Dong", "Noi_Bo"))).Value.Id;

    private async Task<EmployeeContractDto> ActiveContractAsync(DateOnly from, DateOnly? to)
    {
        var contract = (await _app.Send(new CreateContractCommand(_employee, null, $"HD-{from:yyyyMMdd}", "Xac_Dinh_Thoi_Han", from, to,
            await DocumentAsync()))).Value;
        var submitted = await _app.Send(new SubmitContractCommand(contract.Id));
        Assert.True(submitted.IsSuccess, submitted.IsFailure ? submitted.Error.Code : null);
        await Decide(submitted.Value.Id, WorkflowTaskDecision.Approved);
        return (await _app.Send(new GetContractQuery(contract.Id))).Value;
    }

    // ---- FR-HR-003 hợp đồng (UAT-019, cases 1–5) ----

    [Fact]
    public async Task UAT019_signed_contract_is_kept_and_appendix_links_parent_and_dates()
    {
        await SeedAsync();
        Assert.Equal(ErrorType.Validation, (await _app.Send(new CreateContractCommand(_employee, null, "HD-X", "Khac", Today, null, null))).Error.Type);
        Assert.Equal(ErrorType.Validation, (await _app.Send(new CreateContractCommand(_employee, null, "HD-X", "Xac_Dinh_Thoi_Han", Today, Today.AddDays(-1),
            null))).Error.Type);

        var unsigned = (await _app.Send(new CreateContractCommand(_employee, null, "HD-01", "Xac_Dinh_Thoi_Han", new DateOnly(2026, 1, 1),
            new DateOnly(2026, 12, 31), null))).Value;
        Assert.Equal("HR_CONTRACT_DOCUMENT_REQUIRED", (await _app.Send(new SubmitContractCommand(unsigned.Id))).Error.Code);
        var signed = (await _app.Send(new UpdateContractCommand(unsigned.Id, V(unsigned.RowVersion), "HD-01", "Xac_Dinh_Thoi_Han", new DateOnly(2026, 1, 1),
            new DateOnly(2026, 12, 31), await DocumentAsync()))).Value;
        var submitted = (await _app.Send(new SubmitContractCommand(signed.Id))).Value;
        await Decide(submitted.Id, WorkflowTaskDecision.Rejected);
        Assert.Equal("Draft", (await _app.Send(new GetContractQuery(signed.Id))).Value.Status);
        submitted = (await _app.Send(new SubmitContractCommand(signed.Id))).Value;
        await Decide(submitted.Id, WorkflowTaskDecision.Approved);
        var active = (await _app.Send(new GetContractQuery(signed.Id))).Value;
        Assert.Equal("Active", active.Status);
        // Bản ký giữ nguyên.
        Assert.Equal("HR_CONTRACT_LOCKED", (await _app.Send(new UpdateContractCommand(active.Id, V(active.RowVersion), "HD-01b", "Xac_Dinh_Thoi_Han",
            new DateOnly(2026, 1, 1), null, active.DocumentId))).Error.Code);

        // Hợp đồng chính trùng thời gian → 409.
        var overlap = (await _app.Send(new CreateContractCommand(_employee, null, "HD-02", "Khong_Xac_Dinh_Thoi_Han", new DateOnly(2026, 6, 1), null,
            await DocumentAsync()))).Value;
        Assert.Equal("HR_CONTRACT_OVERLAP", (await _app.Send(new SubmitContractCommand(overlap.Id))).Error.Code);

        // Phụ lục: gắn hợp đồng đang hiệu lực, ngày không trước hợp đồng gốc.
        Assert.Equal("HR_PARENT_CONTRACT_INVALID", (await _app.Send(new CreateContractCommand(_employee, active.Id, "PL-01", "Phu_Luc",
            new DateOnly(2025, 12, 1), null, null))).Error.Code);
        var appendix = (await _app.Send(new CreateContractCommand(_employee, active.Id, "PL-01", "Phu_Luc", new DateOnly(2026, 7, 1), new DateOnly(2027, 6, 30),
            await DocumentAsync()))).Value;
        submitted = (await _app.Send(new SubmitContractCommand(appendix.Id))).Value; // phụ lục không tính chồng hợp đồng chính
        await Decide(submitted.Id, WorkflowTaskDecision.Approved);
        Assert.Equal(("Active", active.Id), ((await _app.Send(new GetContractQuery(appendix.Id))).Value.Status,
            (await _app.Send(new GetContractQuery(appendix.Id))).Value.ParentContractId));

        // Chấm dứt có lý do (Audit_Log); If-Match thiếu/sai.
        Assert.Equal(ErrorType.Validation, (await _app.Send(new TerminateContractCommand(active.Id, V(active.RowVersion), " "))).Error.Type);
        Assert.Equal(ErrorType.PreconditionFailed, (await _app.Send(new TerminateContractCommand(active.Id, [9, 9], "Thỏa thuận"))).Error.Type);
        Assert.Equal("Terminated", (await _app.Send(new TerminateContractCommand(active.Id, V(active.RowVersion), "Thỏa thuận chấm dứt"))).Value.Status);
        Assert.True(await _app.Sys(db => db.AuditLogs.AnyAsync(a => a.ResourceType == "Employee_Contract" && a.Action == "Terminate")));
        Assert.Equal(3, (await _app.Send(new ListContractsQuery(_employee))).Value.Count);
    }

    // ---- FR-HR-002/006 quyết định, SQ02 nghỉ việc (UAT-018, UAT-022, cases 6–9) ----

    [Fact]
    public async Task UAT022_restricted_decision_is_hidden_from_others_but_visible_to_the_employee()
    {
        await SeedAsync();
        var reward = (await _app.Send(new CreateDecisionCommand(_employee, "Khen_Thuong", "QD-01", Today, null))).Value;
        Assert.True(reward.Restricted);
        var submitted = (await _app.Send(new SubmitDecisionCommand(reward.Decision.Id))).Value;
        Assert.Equal("HR_DECISION_LOCKED", (await _app.Send(new UpdateDecisionCommand(reward.Decision.Id,
            V((await _app.Send(new GetDecisionQuery(reward.Decision.Id))).Value.RowVersion), "Khen_Thuong", "QD-01b", Today, null))).Error.Code);
        await Decide(submitted.Id, WorkflowTaskDecision.Approved);
        Assert.Equal("Approved", (await _app.Send(new GetDecisionQuery(reward.Decision.Id))).Value.Decision.Status);
        var official = (await _app.Send(new CreateDecisionCommand(_employee, "Chinh_Thuc", "QD-02", Today, null))).Value;

        // Người khác không có quyền riêng: không thấy hồ sơ hạn chế (404), vẫn thấy quyết định thường.
        _app.User.UserId = _evaluator;
        _app.Permissions.Denied.Add(HumanResourcePermissions.Decision.ReadRestricted);
        Assert.Equal(ErrorType.NotFound, (await _app.Send(new GetDecisionQuery(reward.Decision.Id))).Error.Type);
        Assert.Equal([official.Decision.Id], (await _app.Send(new ListDecisionsQuery(_employee))).Value.Select(d => d.Decision.Id));
        // Chính nhân viên thấy quyết định của mình.
        _app.User.UserId = _employeeUser;
        Assert.True((await _app.Send(new GetDecisionQuery(reward.Decision.Id))).IsSuccess);
        _app.Permissions.Denied.Clear();
        _app.User.UserId = _author;
        Assert.Equal(ErrorType.Validation, (await _app.Send(new CreateDecisionCommand(_employee, "Khong_Co", "QD-9", Today, null))).Error.Type);
    }

    [Fact]
    public async Task SQ02_termination_creates_checklist_and_on_effective_date_locks_account_and_deactivates_employee()
    {
        await SeedAsync();
        var decision = (await _app.Send(new CreateDecisionCommand(_employee, "Nghi_Viec", "QD-NV", Today.AddDays(2), null))).Value;
        var submitted = (await _app.Send(new SubmitDecisionCommand(decision.Decision.Id))).Value;
        await Decide(submitted.Id, WorkflowTaskDecision.Approved);
        var approved = (await _app.Send(new GetDecisionQuery(decision.Decision.Id))).Value;
        // AC01: checklist từ mẫu; không có ai trong vai trò → người lập quyết định phụ trách.
        Assert.Equal(["Quyet_Toan_Tam_Ung", "Thu_Hoi_Thiet_Bi"], approved.Tasks.Select(t => t.Type).Order());
        Assert.All(approved.Tasks, t => Assert.Equal(_author, t.OwnerUserId));
        Assert.Contains(approved.Tasks, t => t.Type == "Quyet_Toan_Tam_Ung" && t.DueDate == Today.AddDays(5));

        async Task<int> RunLifecycle() =>
            await _app.WithScope(sp => sp.GetRequiredService<PersonnelLifecycleService>().RunAsync(CancellationToken.None));

        Assert.Equal(0, await RunLifecycle()); // chưa tới ngày hiệu lực
        _app.Clock.Now = _app.Clock.Now.AddDays(2);
        Assert.Equal(1, await RunLifecycle());
        Assert.Equal("Inactive", (await _app.Send(new GetEmployeeQuery(_employee))).Value.Status);
        Assert.Equal(Ems.Modules.Security.Domain.UserStatus.Locked, await _app.Sec(db => db.Users.Where(u => u.Id == _employeeUser).Select(u => u.Status).SingleAsync()));
        Assert.Equal(0, await RunLifecycle()); // chạy lại không lặp
        Assert.NotNull(await _app.Hr(db => db.Employees.SingleOrDefaultAsync(e => e.Id == _employee))); // không xóa hồ sơ
    }

    // ---- FR-HR-005 đánh giá (UAT-021, cases 10–11) ----

    [Fact]
    public async Task UAT021_only_assigned_evaluator_updates_and_result_locks_after_approval()
    {
        await SeedAsync();
        Assert.Equal(ErrorType.Validation, (await _app.Send(new OpenEvaluationCommand(_employee, "2026", _employee))).Error.Type); // tự đánh giá
        var evaluation = (await _app.Send(new OpenEvaluationCommand(_employee, "2026", _evaluatorEmployee))).Value;
        Assert.Equal("HR_EVALUATION_DUPLICATE", (await _app.Send(new OpenEvaluationCommand(_employee, "2026", _evaluatorEmployee))).Error.Code);

        Assert.Equal("HR_NOT_EVALUATOR", (await _app.Send(new RecordEvaluationCommand(evaluation.Evaluation.Id, V(evaluation.RowVersion), "Mục tiêu",
            "Tốt"))).Error.Code);
        _app.User.UserId = _evaluator;
        Assert.Equal(ErrorType.Validation, (await _app.Send(new RecordEvaluationCommand(evaluation.Evaluation.Id, V(evaluation.RowVersion), "Mục tiêu", " ")))
            .Error.Type);
        var recorded = (await _app.Send(new RecordEvaluationCommand(evaluation.Evaluation.Id, V(evaluation.RowVersion), "Giảm sai sót thuốc 20%",
            "Đạt 25%, xếp loại Tốt"))).Value;
        Assert.Equal(("Giảm sai sót thuốc 20%", "Đạt 25%, xếp loại Tốt"), (recorded.Goals, recorded.Result));
        var submitted = (await _app.Send(new SubmitEvaluationCommand(evaluation.Evaluation.Id))).Value;
        await Decide(submitted.Id, WorkflowTaskDecision.Approved);
        var locked = (await _app.Send(new GetEvaluationQuery(evaluation.Evaluation.Id))).Value;
        Assert.Equal("Approved", locked.Evaluation.Status);
        Assert.Equal("HR_EVALUATION_LOCKED", (await _app.Send(new RecordEvaluationCommand(evaluation.Evaluation.Id, V(locked.RowVersion), "x", "y"))).Error.Code);
        Assert.Single((await _app.Send(new ListEvaluationsQuery(null, true))).Value); // việc tôi được giao
    }

    // ---- FR-HR-007 bàn giao (UAT-023, cases 12–13) ----

    [Fact]
    public async Task UAT023_checklist_shows_missing_items_and_needs_evidence_or_reason()
    {
        await SeedAsync();
        var type = (await _app.Send(new CreateEquipmentTypeCommand("MT", "Máy tính"))).Value.Id;
        var equipment = (await _app.Send(new CreateEquipmentCommand(type, "TB-01", "Laptop", "M1", "SN-1"))).Value.Id;
        await _app.Asset(async db =>
        {
            var assignment = Ems.Modules.Asset.Domain.EquipmentAssignment.Create(_app.User.CompanyId, equipment, _employee, _unit, _app.Clock.Now.AddDays(-30), null);
            assignment.Accept();
            db.EquipmentAssignments.Add(assignment);
            return await db.SaveChangesAsync();
        });
        var task = (await _app.Send(new CreateOffboardingTaskCommand(_employee, "Thu_Hoi_Thiet_Bi", _evaluatorEmployee, Today))).Value;
        var other = (await _app.Send(new CreateOffboardingTaskCommand(_employee, "Quyet_Toan_Tam_Ung", _evaluatorEmployee, Today))).Value;
        Assert.Equal(ErrorType.Validation, (await _app.Send(new CreateOffboardingTaskCommand(_employee, "Khac", _evaluatorEmployee, Today))).Error.Type);

        var view = (await _app.Send(new GetOffboardingQuery(_employee))).Value;
        Assert.Equal(("TB-01", true, false, 2), (Assert.Single(view.Equipment).Code, view.AccountActive, view.ChecklistComplete, view.OpenTasks.Count));
        Assert.Empty(view.Advances);

        // Người không phụ trách, không có quyền quản lý → 403; người phụ trách cần bằng chứng.
        _app.User.UserId = _employeeUser;
        _app.Permissions.Denied.Add(HumanResourcePermissions.Offboarding.Manage);
        Assert.Equal(ErrorType.Forbidden, (await _app.Send(new CompleteOffboardingTaskCommand(task.Id, V(task.RowVersion), Guid.NewGuid()))).Error.Type);
        _app.User.UserId = _evaluator;
        Assert.Equal("HR_EVIDENCE_REQUIRED", (await _app.Send(new CompleteOffboardingTaskCommand(task.Id, V(task.RowVersion), Guid.NewGuid()))).Error.Code);
        _app.Permissions.Denied.Clear();
        _app.User.UserId = _author;
        var evidence = await DocumentAsync();
        _app.User.UserId = _evaluator;
        Assert.Equal("Done", (await _app.Send(new CompleteOffboardingTaskCommand(task.Id, V(task.RowVersion), evidence))).Value.Status);
        _app.User.UserId = _author;
        Assert.Equal(ErrorType.Validation, (await _app.Send(new WaiveOffboardingTaskCommand(other.Id, V(other.RowVersion), " "))).Error.Type);
        Assert.Equal("Waived", (await _app.Send(new WaiveOffboardingTaskCommand(other.Id, V(other.RowVersion), "Không có tạm ứng"))).Value.Status);

        view = (await _app.Send(new GetOffboardingQuery(_employee))).Value;
        Assert.True(view.ChecklistComplete);
        Assert.Single(view.Equipment); // khoản nguồn còn treo không bị tự đánh dấu – hiển thị để xử lý
    }

    // ---- Phạm vi, ADMIN (case 29) ----

    [Fact]
    public async Task New_HR_records_follow_employee_scope_and_need_permissions()
    {
        await SeedAsync();
        var contract = await ActiveContractAsync(new DateOnly(2026, 1, 1), null);
        _app.User.UserId = _evaluator;
        _app.Permissions.Scopes[HumanResourcePermissions.Contract.Read] = [new PermissionScope(ScopeTypes.Self, null)];
        Assert.Equal(ErrorType.NotFound, (await _app.Send(new GetContractQuery(contract.Id))).Error.Type);
        _app.User.UserId = _employeeUser; // chính nhân viên (Self)
        Assert.True((await _app.Send(new GetContractQuery(contract.Id))).IsSuccess);
        _app.Permissions.Scopes.Clear();
        _app.Permissions.AllowAll = false; // không được cấp (vd ADMIN – BR-IAM-02)
        Assert.Equal(ErrorType.Forbidden, (await _app.Send(new ListContractsQuery(_employee))).Error.Type);
        Assert.Equal(ErrorType.Forbidden, (await _app.Send(new GetOffboardingQuery(_employee))).Error.Type);
        _app.Permissions.AllowAll = true;
        _app.User.CompanyId = Guid.NewGuid();
        Assert.Equal(ErrorType.NotFound, (await _app.Send(new GetContractQuery(contract.Id))).Error.Type);
    }

    public void Dispose() => _app.Dispose();
}
