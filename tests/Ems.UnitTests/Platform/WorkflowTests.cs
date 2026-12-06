using System.Text;
using Ems.BuildingBlocks.Application.Paging;
using Ems.BuildingBlocks.Application.Security;
using Ems.Modules.Documents.Application.Documents;
using Ems.Modules.HumanResource.Application.Employees;
using Ems.Modules.Organization.Application.Departments;
using Ems.Modules.Organization.Application.Positions;
using Ems.Modules.Platform.Application;
using Ems.Modules.Platform.Application.Definitions;
using Ems.Modules.Platform.Application.Instances;
using Ems.Modules.Platform.Application.Tasks;
using Ems.Modules.Platform.Contracts;
using Ems.Modules.Platform.Domain;
using Ems.Modules.Security.Application.Users;
using Ems.Modules.Security.Domain;
using Ems.Modules.Security.Domain.Roles;
using Ems.Modules.Security.Domain.Users;
using Ems.SharedKernel.Results;
using Ems.UnitTests.Support;
using Microsoft.EntityFrameworkCore;

namespace Ems.UnitTests.Platform;

/// <summary>
/// SYS Workflow qua pipeline thật, hồ sơ nguồn là văn bản DOC (CL09, AC08). Tên test mang mã FR/BR.
/// Người dùng thật trong IAM để kiểm tra vai trò, ủy quyền, quản lý đơn vị.
/// </summary>
public sealed class WorkflowTests : IDisposable
{
    private readonly TestApp _app = new();
    private Guid _author;

    public WorkflowTests() => _author = _app.User.UserId;

    /// <summary>Người lập là tài khoản IAM thật (cần cho vai trò, ủy quyền, danh sách người duyệt).</summary>
    private async Task RealAuthor()
    {
        _author = await NewUser("author");
        _app.User.UserId = _author;
    }

    // ---------- chuẩn bị ----------

    private Task<Guid> NewUser(string login, Guid? employeeId = null) => _app.Sec(async db =>
    {
        var user = User.Create(_app.User.CompanyId, login, employeeId is null ? UserType.Service : UserType.Employee, employeeId, null);
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return user.Id;
    });

    private Task<Guid> RoleWith(string code, params Guid[] users) => _app.Sec(async db =>
    {
        var role = await db.Roles.FirstOrDefaultAsync(r => r.Code == code);
        if (role is null)
        {
            role = Role.Create(_app.User.CompanyId, code, code);
            db.Roles.Add(role);
        }
        foreach (var user in users)
            db.UserRoles.Add(UserRole.Create(_app.User.CompanyId, user, role.Id, RoleScopeType.Company, null, _app.Clock.Now.AddDays(-30), null));
        await db.SaveChangesAsync();
        return role.Id;
    });

    private async Task<WorkflowVersionDto> Process(string definitionJson, string code = "QT-VB")
    {
        var definition = (await _app.Send(new CreateWorkflowDefinitionCommand(code, "Duyệt văn bản", "Document"))).Value;
        var draft = await _app.Send(new CreateWorkflowVersionCommand(definition.Id, definitionJson, _app.Clock.Now.AddDays(-1)));
        Assert.True(draft.IsSuccess, draft.IsFailure ? draft.Error.Message : null);
        var active = await _app.Send(new ActivateWorkflowVersionCommand(draft.Value.Id, Convert.FromBase64String(draft.Value.RowVersion)));
        Assert.True(active.IsSuccess, active.IsFailure ? active.Error.Message : null);
        return active.Value;
    }

    private static string Steps(bool forbidSelf, params string[] steps) =>
        $$"""{ "forbidSelfFinalApproval": {{(forbidSelf ? "true" : "false")}}, "steps": [ {{string.Join(",", steps)}} ] }""";

    private static string RoleStep(string code, int order, string role) =>
        $$"""{ "code": "{{code}}", "order": {{order}}, "approver": { "type": "Role", "roleCode": "{{role}}" } }""";

    private static string UsersStep(string code, int order, params Guid[] users) =>
        $$"""{ "code": "{{code}}", "order": {{order}}, "approver": { "type": "Users", "userIds": [{{string.Join(",", users.Select(u => $"\"{u}\""))}}] } }""";

    /// <summary>Văn bản nháp có tệp, do người lập (_author) tạo.</summary>
    private async Task<Guid> DocumentDraft(string code = "QT-01")
    {
        _app.User.UserId = _author;
        var document = (await _app.Send(new CreateDocumentCommand(code, $"Văn bản {code}", "Quy_Trinh", "Noi_Bo"))).Value;
        var upload = await _app.Send(new UploadDocumentVersionCommand(document.Id, "vb.pdf",
            new MemoryStream(Encoding.UTF8.GetBytes("%PDF-1.7 " + code)), null, null));
        Assert.True(upload.IsSuccess);
        return document.Id;
    }

    private async Task<WorkflowInstanceDto> Submit(Guid documentId)
    {
        _app.User.UserId = _author;
        var result = await _app.Send(new SubmitDocumentCommand(documentId));
        Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Code : null);
        return result.Value;
    }

    private Task<List<WorkflowTask>> Tasks(Guid instanceId) =>
        _app.Sys(db => db.WorkflowTasks.Where(t => t.WorkflowInstanceId == instanceId).OrderBy(t => t.StepCode).ToListAsync());

    private Task<WorkflowInstance> Instance(Guid id) => _app.Sys(db => db.WorkflowInstances.SingleAsync(i => i.Id == id));

    private async Task<Result<WorkflowTaskDto>> Decide(Guid actor, Guid instanceId, Guid assignee, WorkflowTaskDecision decision,
        string? reason = null)
    {
        var task = (await Tasks(instanceId)).First(t => t.AssignedUserId == assignee && t.Status == WorkflowTaskStatus.Pending);
        _app.User.UserId = actor;
        return await _app.Send(new DecideWorkflowTaskCommand(task.Id, decision, reason));
    }

    private async Task<string> DocumentStatus(Guid id)
    {
        _app.User.UserId = _author;
        return (await _app.Send(new GetDocumentQuery(id))).Value.Status;
    }

    // ---------- FR-SYS-002: quy trình có phiên bản ----------

    [Theory]
    [InlineData("{ không phải json")]
    [InlineData("""{ "steps": [] }""")]
    [InlineData("""{ "steps": [ { "code": "A", "order": 1, "approver": { "type": "Boss" } } ] }""")]
    [InlineData("""{ "steps": [ { "code": "A", "order": 1, "approver": { "type": "Role" } } ] }""")]
    [InlineData("""{ "steps": [ { "code": "A", "order": 1, "approver": { "type": "Users", "userIds": [] } } ] }""")]
    [InlineData("""{ "steps": [ { "code": "A", "order": 0, "approver": { "type": "DepartmentManager" } } ] }""")]
    [InlineData("""{ "steps": [ { "code": "A", "order": 1, "approver": { "type": "DepartmentManager" } }, { "code": "A", "order": 2, "approver": { "type": "DepartmentManager" } } ] }""")]
    public async Task FR_SYS_002_invalid_step_definition_is_rejected(string json)
    {
        var definition = (await _app.Send(new CreateWorkflowDefinitionCommand("QT", "Q", "Document"))).Value;
        var result = await _app.Send(new CreateWorkflowVersionCommand(definition.Id, json, _app.Clock.Now));
        Assert.Equal("WORKFLOW_DEFINITION_INVALID", result.Error.Code);
    }

    [Fact]
    public async Task FR_SYS_002_activation_checks_roles_and_users_then_version_is_immutable()
    {
        var definition = (await _app.Send(new CreateWorkflowDefinitionCommand("QT", "Q", "Document"))).Value;
        // Chốt bảo mật 2026-12-06: vai trò / tài khoản không tồn tại trong công ty bị báo ngay khi lưu bản nháp (trước đây đến lúc kích hoạt mới báo);
        // lúc kích hoạt vẫn kiểm lại (ApproverProblemAsync dùng chung).
        var invalid = await _app.Send(new CreateWorkflowVersionCommand(definition.Id, Steps(true, RoleStep("A", 1, "KHONG_CO")), _app.Clock.Now));
        Assert.Equal("WORKFLOW_DEFINITION_INVALID", invalid.Error.Code);

        await RoleWith("KT", await NewUser("kt1"));
        var draft = (await _app.Send(new CreateWorkflowVersionCommand(definition.Id, Steps(true, RoleStep("A", 1, "KT")), _app.Clock.Now))).Value;
        Assert.Equal("WORKFLOW_DEFINITION_INVALID", (await _app.Send(new UpdateWorkflowVersionCommand(draft.Id, Convert.FromBase64String(draft.RowVersion),
            Steps(true, RoleStep("A", 1, "KHONG_CO")), _app.Clock.Now))).Error.Code);
        var active = (await _app.Send(new ActivateWorkflowVersionCommand(draft.Id, Convert.FromBase64String(draft.RowVersion)))).Value;

        var edit = await _app.Send(new UpdateWorkflowVersionCommand(active.Id, Convert.FromBase64String(active.RowVersion),
            Steps(false, RoleStep("A", 1, "KT")), _app.Clock.Now));
        Assert.Equal("WORKFLOW_VERSION_NOT_EDITABLE", edit.Error.Code);
    }

    [Fact]
    public async Task Rule_11_definition_resource_type_must_be_registered_and_unique_while_active()
    {
        // Loại hồ sơ không phân hệ nào đăng ký: dùng tên giả định để test không đổi khi thêm phân hệ (Purchase_Order, Stock_Count nay đã được PUR, INV đăng ký).
        var unknown = await _app.Send(new CreateWorkflowDefinitionCommand("QT", "Q", "Not_Registered_Type"));
        Assert.Equal("WORKFLOW_RESOURCE_TYPE_NOT_SUPPORTED", unknown.Error.Code);

        await _app.Send(new CreateWorkflowDefinitionCommand("QT1", "Q", "Document"));
        var second = await _app.Send(new CreateWorkflowDefinitionCommand("QT2", "Q", "Document"));
        Assert.Equal("WORKFLOW_DEFINITION_RESOURCE_CONFLICT", second.Error.Code);
    }

    [Fact]
    public async Task Submit_without_active_process_is_rejected()
    {
        var document = await DocumentDraft();
        var result = await _app.Send(new SubmitDocumentCommand(document));
        Assert.Equal("WORKFLOW_NO_ACTIVE_VERSION", result.Error.Code);
    }

    [Fact]
    public async Task FR_SYS_002_running_instance_keeps_its_version_new_submissions_use_new_version()
    {
        var a = await NewUser("a");
        var b = await NewUser("b");
        var v1 = await Process(Steps(true, UsersStep("S1", 1, a)));
        var first = await Submit(await DocumentDraft("QT-01"));

        // Phiên bản 2 thay người duyệt; phiên bản 1 ngừng cho hồ sơ mới.
        var definitionId = (await _app.Sys(db => db.WorkflowVersions.SingleAsync(v => v.Id == v1.Id))).WorkflowDefinitionId;
        var v2 = (await _app.Send(new CreateWorkflowVersionCommand(definitionId, Steps(true, UsersStep("S1", 1, b)), _app.Clock.Now))).Value;
        await _app.Send(new ActivateWorkflowVersionCommand(v2.Id, Convert.FromBase64String(v2.RowVersion)));
        await _app.Send(new RetireWorkflowVersionCommand(v1.Id, Convert.FromBase64String(v1.RowVersion)));

        var second = await Submit(await DocumentDraft("QT-02"));

        Assert.Equal(v1.Id, first.WorkflowVersionId);
        Assert.Equal(v2.Id, second.WorkflowVersionId);
        Assert.True((await Decide(a, first.Id, a, WorkflowTaskDecision.Approved)).IsSuccess); // quy trình cũ vẫn chạy theo v1
        Assert.Equal(WorkflowInstanceStatus.Approved, (await Instance(first.Id)).Status);
        Assert.Equal(b, Assert.Single(await Tasks(second.Id)).AssignedUserId);
    }

    // ---------- FR-SYS-003: duyệt, từ chối, trả bổ sung, rút, hủy ----------

    [Fact]
    public async Task FR_SYS_003_sequential_steps_any_role_member_completes_step_then_document_reviewed()
    {
        var a = await NewUser("a");
        var b = await NewUser("b");
        var c = await NewUser("c");
        await RoleWith("KT", a, b);
        await Process(Steps(true, RoleStep("S1_KIEM_TRA", 1, "KT"), UsersStep("S2_DUYET", 2, c)));
        var document = await DocumentDraft();

        var instance = await Submit(document);
        Assert.Equal("In_Review", instance.Status);
        var tasks = await Tasks(instance.Id);
        Assert.Equal(3, tasks.Count);
        Assert.Equal(WorkflowTaskStatus.Waiting, tasks.Single(t => t.AssignedUserId == c).Status);

        Assert.True((await Decide(a, instance.Id, a, WorkflowTaskDecision.Approved)).IsSuccess);
        tasks = await Tasks(instance.Id);
        Assert.Equal(WorkflowTaskStatus.Cancelled, tasks.Single(t => t.AssignedUserId == b).Status); // một người duyệt là xong bước
        Assert.Equal(WorkflowTaskStatus.Pending, tasks.Single(t => t.AssignedUserId == c).Status);
        Assert.Equal("Draft", await DocumentStatus(document)); // duyệt hết bước mới chuyển nghiệp vụ

        Assert.True((await Decide(c, instance.Id, c, WorkflowTaskDecision.Approved)).IsSuccess);
        Assert.Equal(WorkflowInstanceStatus.Approved, (await Instance(instance.Id)).Status);

        Assert.Equal(1, await _app.RunWorkflowOutboxAsync()); // Worker áp kết quả qua Outbox
        Assert.Equal("Reviewed", await DocumentStatus(document));
    }

    [Fact]
    public async Task FR_SYS_003_same_step_cannot_be_decided_twice()
    {
        var a = await NewUser("a");
        var b = await NewUser("b");
        var c = await NewUser("c");
        await RoleWith("KT", a, b);
        await Process(Steps(true, RoleStep("S1", 1, "KT"), UsersStep("S2", 2, c)));
        var instance = await Submit(await DocumentDraft());
        var taskOfB = (await Tasks(instance.Id)).Single(t => t.AssignedUserId == b);
        var taskOfA = (await Tasks(instance.Id)).Single(t => t.AssignedUserId == a);

        await Decide(a, instance.Id, a, WorkflowTaskDecision.Approved);

        _app.User.UserId = a;
        Assert.Equal("WORKFLOW_TASK_NOT_PENDING", (await _app.Send(new DecideWorkflowTaskCommand(taskOfA.Id, WorkflowTaskDecision.Approved, null))).Error.Code);
        _app.User.UserId = b;
        Assert.Equal("WORKFLOW_TASK_NOT_PENDING", (await _app.Send(new DecideWorkflowTaskCommand(taskOfB.Id, WorkflowTaskDecision.Approved, null))).Error.Code);
    }

    [Fact]
    public async Task FR_SYS_002_parallel_steps_all_must_approve()
    {
        var a = await NewUser("a");
        var b = await NewUser("b");
        await Process(Steps(true, UsersStep("TAI_CHINH", 1, a), UsersStep("PHAP_CHE", 1, b)));
        var instance = await Submit(await DocumentDraft());
        Assert.All(await Tasks(instance.Id), t => Assert.Equal(WorkflowTaskStatus.Pending, t.Status));

        await Decide(a, instance.Id, a, WorkflowTaskDecision.Approved);
        Assert.Equal(WorkflowInstanceStatus.In_Review, (await Instance(instance.Id)).Status);
        await Decide(b, instance.Id, b, WorkflowTaskDecision.Approved);
        Assert.Equal(WorkflowInstanceStatus.Approved, (await Instance(instance.Id)).Status);
    }

    [Fact]
    public async Task FR_SYS_003_reject_needs_reason_ends_process_and_document_can_be_resubmitted()
    {
        var a = await NewUser("a");
        var c = await NewUser("c");
        await Process(Steps(true, UsersStep("S1", 1, a), UsersStep("S2", 2, c)));
        var document = await DocumentDraft();
        var instance = await Submit(document);

        Assert.Equal(ErrorType.Validation, (await Decide(a, instance.Id, a, WorkflowTaskDecision.Rejected)).Error.Type);
        Assert.True((await Decide(a, instance.Id, a, WorkflowTaskDecision.Rejected, "Sai căn cứ pháp lý")).IsSuccess);

        Assert.Equal(WorkflowInstanceStatus.Rejected, (await Instance(instance.Id)).Status);
        Assert.Equal(WorkflowTaskStatus.Cancelled, (await Tasks(instance.Id)).Single(t => t.AssignedUserId == c).Status);
        await _app.RunWorkflowOutboxAsync();
        Assert.Equal("Draft", await DocumentStatus(document));

        var again = await Submit(document); // vòng duyệt mới, giữ lịch sử vòng cũ
        Assert.NotEqual(instance.Id, again.Id);
    }

    [Fact]
    public async Task FR_SYS_003_return_for_revision_sets_needs_revision()
    {
        var a = await NewUser("a");
        await Process(Steps(true, UsersStep("S1", 1, a)));
        var instance = await Submit(await DocumentDraft());

        Assert.True((await Decide(a, instance.Id, a, WorkflowTaskDecision.Returned, "Bổ sung phụ lục")).IsSuccess);
        Assert.Equal(WorkflowInstanceStatus.Needs_Revision, (await Instance(instance.Id)).Status);
        var task = Assert.Single(await Tasks(instance.Id));
        Assert.Equal(WorkflowTaskDecision.Returned, task.Decision);
        Assert.Equal("Bổ sung phụ lục", task.Reason);
        Assert.Equal(_app.Clock.Now, task.DecidedAt);
    }

    [Fact]
    public async Task FR_SYS_003_withdraw_by_submitter_with_reason_and_cancel_by_admin()
    {
        var a = await NewUser("a");
        await Process(Steps(true, UsersStep("S1", 1, a)));
        var instance = await Submit(await DocumentDraft("QT-01"));

        _app.User.UserId = a;
        var notMine = await _app.Send(new WithdrawWorkflowInstanceCommand(instance.Id, Convert.FromBase64String(instance.RowVersion), "x"));
        Assert.Equal("WORKFLOW_WITHDRAW_NOT_SUBMITTER", notMine.Error.Code);

        _app.User.UserId = _author;
        var withdrawn = await _app.Send(new WithdrawWorkflowInstanceCommand(instance.Id, Convert.FromBase64String(instance.RowVersion), "Soạn lại"));
        Assert.Equal("Cancelled", withdrawn.Value.Status);
        Assert.Equal(WorkflowTaskStatus.Cancelled, Assert.Single(await Tasks(instance.Id)).Status);
        var audit = await _app.Sys(db => db.AuditLogs.Where(l => l.ResourceId == instance.Id && l.Action == "Withdraw").Select(l => l.BeforeAfter).SingleAsync());
        Assert.Contains("Soạn lại", audit);

        var other = await Submit(await DocumentDraft("QT-02"));
        var cancelled = await _app.Send(new CancelWorkflowInstanceCommand(other.Id, Convert.FromBase64String(other.RowVersion), "Hủy theo chỉ đạo"));
        Assert.Equal("Cancelled", cancelled.Value.Status);
    }

    [Fact]
    public async Task Only_one_running_process_per_document()
    {
        var a = await NewUser("a");
        await Process(Steps(true, UsersStep("S1", 1, a)));
        var document = await DocumentDraft();
        await Submit(document);

        var twice = await _app.Send(new SubmitDocumentCommand(document));
        Assert.Equal("WORKFLOW_ALREADY_RUNNING", twice.Error.Code);
    }

    [Fact]
    public async Task Not_assigned_user_cannot_decide()
    {
        var a = await NewUser("a");
        var stranger = await NewUser("x");
        await Process(Steps(true, UsersStep("S1", 1, a)));
        var instance = await Submit(await DocumentDraft());

        var result = await Decide(stranger, instance.Id, a, WorkflowTaskDecision.Approved);
        Assert.Equal("WORKFLOW_TASK_NOT_ASSIGNED", result.Error.Code);
        Assert.Equal(ErrorType.Forbidden, result.Error.Type);
    }

    // ---------- BR-WF-01: duyệt gắn phiên bản hồ sơ ----------

    [Fact]
    public async Task BR_WF_01_document_changed_after_submit_cannot_be_approved_but_can_be_returned()
    {
        var a = await NewUser("a");
        await Process(Steps(true, UsersStep("S1", 1, a)));
        var document = await DocumentDraft();
        var instance = await Submit(document);

        _app.Clock.Now = _app.Clock.Now.AddMinutes(10);
        _app.User.UserId = _author;
        var current = (await _app.Send(new GetDocumentQuery(document))).Value;
        await _app.Send(new UpdateDocumentCommand(document, Convert.FromBase64String(current.RowVersion), "QT-01", "Sửa sau khi trình", "Quy_Trinh", "Noi_Bo"));

        Assert.Equal("WORKFLOW_RESOURCE_CHANGED", (await Decide(a, instance.Id, a, WorkflowTaskDecision.Approved)).Error.Code);
        Assert.True((await Decide(a, instance.Id, a, WorkflowTaskDecision.Returned, "Nội dung đã đổi, trình lại")).IsSuccess);
    }

    // ---------- FR-SYS-004: phân tách trách nhiệm ----------

    [Fact]
    public async Task FR_SYS_004_author_is_not_assigned_final_step_and_missing_approver_holds_process()
    {
        await RealAuthor();
        await RoleWith("DUYET_CUOI", _author); // chỉ có chính người lập trong vai trò duyệt cuối
        await NewUser("placeholder");
        await Process(Steps(true, RoleStep("CUOI", 1, "DUYET_CUOI")));

        var instance = await Submit(await DocumentDraft());
        Assert.Equal("Submitted", instance.Status); // giữ chờ
        Assert.Empty(await Tasks(instance.Id));
        var notified = await _app.Sys(db => db.OutboxEvents.CountAsync(e => e.SourceId == instance.Id && e.Payload.Contains("WorkflowApproverMissing")));
        Assert.Equal(1, notified); // báo quản trị nghiệp vụ

        var boss = await NewUser("boss");
        await RoleWith("DUYET_CUOI", boss);
        var resolved = await _app.Send(new ResolveWorkflowApproversCommand(instance.Id));
        Assert.Equal("In_Review", resolved.Value.Status);
        Assert.Equal(boss, Assert.Single(await Tasks(instance.Id)).AssignedUserId);
    }

    [Fact]
    public async Task FR_SYS_004_self_final_approval_allowed_only_when_policy_permits()
    {
        await RealAuthor();
        await Process(Steps(false, UsersStep("CUOI", 1, _author)));
        var instance = await Submit(await DocumentDraft());
        Assert.True((await Decide(_author, instance.Id, _author, WorkflowTaskDecision.Approved)).IsSuccess);
    }

    [Fact]
    public async Task FR_SYS_004_author_cannot_approve_final_step_even_through_delegation()
    {
        await RealAuthor();
        var c = await NewUser("c");
        await Process(Steps(true, UsersStep("CUOI", 1, c)));
        var instance = await Submit(await DocumentDraft());
        await _app.Send(new CreateDelegationCommand(c, _author, "All", _app.Clock.Now.AddDays(-1), _app.Clock.Now.AddDays(5)));

        var result = await Decide(_author, instance.Id, c, WorkflowTaskDecision.Approved);
        Assert.Equal("WORKFLOW_SELF_APPROVAL_FORBIDDEN", result.Error.Code);
    }

    [Fact]
    public async Task FR_ORG_department_manager_step_resolves_manager_of_submitter_at_submit_time()
    {
        // Người lập là nhân viên Khoa Nội; trưởng Khoa Nội có tài khoản riêng.
        var managerEmployee = (await _app.Send(new CreateEmployeeCommand("NV-TK", "Trưởng khoa", null, null, null, null, null))).Value;
        var staff = (await _app.Send(new CreateEmployeeCommand("NV-01", "Điều dưỡng", null, null, null, null, null))).Value;
        var department = (await _app.Send(new CreateDepartmentCommand("KN", "Khoa Nội", null, null, new DateOnly(2020, 1, 1), null, managerEmployee.Id))).Value;
        await _app.ApproveAsync("Department", department.Id);
        var position = (await _app.Send(new CreatePositionCommand(department.Id, "DD", "Điều dưỡng", 10, null))).Value;
        await _app.Send(new CreateAssignmentCommand(staff.Id, position.Id, department.Id, true, new DateOnly(2025, 1, 1), null));
        var managerUser = await NewUser("truongkhoa", managerEmployee.Id);

        var authorUser = await NewUser("dieuduong", staff.Id);
        _app.User.UserId = authorUser;
        await Process("""{ "steps": [ { "code": "QUAN_LY", "order": 1, "approver": { "type": "DepartmentManager" } } ] }""");

        var authorBackup = authorUser;
        var document = (await _app.Send(new CreateDocumentCommand("QT-KN", "Quy trình khoa", "Quy_Trinh", "Noi_Bo"))).Value;
        await _app.Send(new UploadDocumentVersionCommand(document.Id, "a.pdf", new MemoryStream("%PDF-x"u8.ToArray()), null, null));
        var instance = (await _app.Send(new SubmitDocumentCommand(document.Id))).Value;

        Assert.Equal("In_Review", instance.Status);
        Assert.Equal(managerUser, Assert.Single(await Tasks(instance.Id)).AssignedUserId);
        Assert.NotEqual(authorBackup, managerUser);
    }

    // ---------- FR-IAM-006: ủy quyền ----------

    [Fact]
    public async Task FR_IAM_006_delegate_decides_within_period_and_both_people_are_recorded()
    {
        var c = await NewUser("c");
        var d = await NewUser("d");
        await Process(Steps(true, UsersStep("S1", 1, c)));
        var instance = await Submit(await DocumentDraft());
        var delegation = (await _app.Send(new CreateDelegationCommand(c, d, "Document", _app.Clock.Now.AddDays(-1), _app.Clock.Now.AddDays(3)))).Value;

        _app.User.UserId = d;
        var queue = (await _app.Send(new ListMyWorkflowTasksQuery(null))).Value;
        Assert.Equal(delegation.Id, Assert.Single(queue).ViaDelegationId);

        var decided = await Decide(d, instance.Id, c, WorkflowTaskDecision.Approved);
        Assert.True(decided.IsSuccess);
        Assert.Equal(c, decided.Value.AssignedUserId);       // người được giao
        Assert.Equal(delegation.Id, decided.Value.DelegationId);
        var audit = await _app.Sys(db => db.AuditLogs.SingleAsync(l => l.Action == "Decide_By_Delegation"));
        Assert.Equal(d, audit.ActorUserId);                   // người thực hiện
        Assert.Contains(c.ToString(), audit.BeforeAfter);
    }

    [Fact]
    public async Task FR_IAM_006_expired_revoked_or_out_of_scope_delegation_gives_no_right()
    {
        var c = await NewUser("c");
        var d = await NewUser("d");
        await Process(Steps(true, UsersStep("S1", 1, c)));
        var instance = await Submit(await DocumentDraft());

        // Hết hạn.
        await _app.Send(new CreateDelegationCommand(c, d, "All", _app.Clock.Now.AddDays(-5), _app.Clock.Now.AddDays(-1)));
        Assert.Equal("WORKFLOW_TASK_NOT_ASSIGNED", (await Decide(d, instance.Id, c, WorkflowTaskDecision.Approved)).Error.Code);

        // Bị thu hồi.
        var active = (await _app.Send(new CreateDelegationCommand(c, d, "All", _app.Clock.Now.AddDays(-1), _app.Clock.Now.AddDays(1)))).Value;
        await _app.Send(new RevokeDelegationCommand(active.Id, Convert.FromBase64String(active.RowVersion)));
        Assert.Equal("WORKFLOW_TASK_NOT_ASSIGNED", (await Decide(d, instance.Id, c, WorkflowTaskDecision.Approved)).Error.Code);

        // Không ủy quyền nối tiếp: c → d → e không cho e quyết.
        var e = await NewUser("e");
        await _app.Send(new CreateDelegationCommand(c, d, "All", _app.Clock.Now.AddDays(-1), _app.Clock.Now.AddDays(1)));
        await _app.Send(new CreateDelegationCommand(d, e, "All", _app.Clock.Now.AddDays(-1), _app.Clock.Now.AddDays(1)));
        Assert.Equal("WORKFLOW_TASK_NOT_ASSIGNED", (await Decide(e, instance.Id, c, WorkflowTaskDecision.Approved)).Error.Code);
    }

    /// <summary>Chốt 2026-11-12: người ủy quyền bị khóa → ủy quyền dừng; người được ủy quyền không thấy/không quyết việc thay.</summary>
    [Fact]
    public async Task FR_IAM_006_delegation_stops_when_the_delegator_is_locked()
    {
        var c = await NewUser("c");
        var d = await NewUser("d");
        await Process(Steps(true, UsersStep("S1", 1, c)));
        var instance = await Submit(await DocumentDraft());
        await _app.Send(new CreateDelegationCommand(c, d, "All", _app.Clock.Now.AddDays(-1), _app.Clock.Now.AddDays(3)));

        var user = await _app.Sec(db => db.Users.SingleAsync(u => u.Id == c));
        Assert.True((await _app.Send(new LockUserCommand(c, user.RowVersion, "Nghỉ việc"))).IsSuccess);

        var author = _app.User.UserId;
        _app.User.UserId = d;
        Assert.Empty((await _app.Send(new ListMyWorkflowTasksQuery(null))).Value);
        _app.User.UserId = author;
        Assert.Equal("WORKFLOW_TASK_NOT_ASSIGNED", (await Decide(d, instance.Id, c, WorkflowTaskDecision.Approved)).Error.Code);
    }

    [Fact]
    public async Task FR_IAM_006_delegation_validation()
    {
        var c = await NewUser("c");
        var self = await _app.Send(new CreateDelegationCommand(c, c, "All", _app.Clock.Now, _app.Clock.Now.AddDays(1)));
        // Loại hồ sơ không phân hệ nào đăng ký (tên giả định – không đổi khi thêm phân hệ).
        var badScope = await _app.Send(new CreateDelegationCommand(c, await NewUser("d"), "Not_Registered_Type", _app.Clock.Now, _app.Clock.Now.AddDays(1)));
        Assert.Equal(ErrorType.Validation, self.Error.Type);
        Assert.Equal(ErrorType.Validation, badScope.Error.Type);
    }

    // ---------- FR-IAM-004: phạm vi xem quy trình ----------

    [Fact]
    public async Task Self_scope_sees_own_and_assigned_processes_only()
    {
        var a = await NewUser("a");
        var outsider = await NewUser("x");
        await Process(Steps(true, UsersStep("S1", 1, a)));
        var instance = await Submit(await DocumentDraft());
        _app.Permissions.Scopes[PlatformPermissions.Instance.Read] = [new PermissionScope(ScopeTypes.Self, null)];

        _app.User.UserId = a;
        Assert.True((await _app.Send(new GetWorkflowInstanceQuery(instance.Id))).IsSuccess); // được giao bước
        _app.User.UserId = outsider;
        Assert.Equal(ErrorType.NotFound, (await _app.Send(new GetWorkflowInstanceQuery(instance.Id))).Error.Type);
        Assert.Empty((await _app.Send(new ListWorkflowInstancesQuery(new PageRequest(), null, null, null))).Value.Items);
    }

    // ---------- "Đang chờ ai" (2026-11-28) ----------

    [Fact]
    public async Task Progress_shows_current_step_and_who_is_waiting_then_moves_to_next_level()
    {
        var a = await NewUser("nguoiduyet1");
        var c = await NewUser("nguoiduyet2");
        await Process(Steps(true, UsersStep("CAP_1", 1, a), UsersStep("CAP_2", 2, c)));
        var document = await DocumentDraft();

        Assert.Null((await _app.Send(new GetWorkflowProgressQuery("Document", document))).Value.Current); // chưa trình

        var instance = await Submit(document);
        var progress = (await _app.Send(new GetWorkflowProgressQuery("Document", document))).Value.Current!;
        Assert.Equal(instance.Id, progress.InstanceId);
        Assert.False(progress.ApproversMissing);
        Assert.Equal(["CAP_1", "CAP_2"], progress.Steps.Select(s => s.Code));
        Assert.Equal([WorkflowStepStates.Current, WorkflowStepStates.Upcoming], progress.Steps.Select(s => s.State));
        Assert.Equal("nguoiduyet1", Assert.Single(progress.Steps[0].Assignees).Name); // tài khoản không gắn nhân viên → tên đăng nhập

        Assert.True((await Decide(a, instance.Id, a, WorkflowTaskDecision.Approved)).IsSuccess);
        _app.User.UserId = _author;
        progress = (await _app.Send(new GetWorkflowProgressQuery("Document", document))).Value.Current!;
        Assert.Equal([WorkflowStepStates.Done, WorkflowStepStates.Current], progress.Steps.Select(s => s.State));
        Assert.Equal("Approved", progress.Steps[0].Assignees[0].Decision);
    }

    [Fact]
    public async Task Progress_needs_read_access_to_the_record_unless_submitter_or_assignee()
    {
        var a = await NewUser("a");
        var outsider = await NewUser("x");
        await Process(Steps(true, UsersStep("S1", 1, a)));
        var document = await DocumentDraft();
        await Submit(document);
        _app.Permissions.Denied.Add(Ems.Modules.Documents.Application.DocumentPermissions.Read);

        _app.User.UserId = a; // được giao bước
        Assert.True((await _app.Send(new GetWorkflowProgressQuery("Document", document))).IsSuccess);
        _app.User.UserId = outsider;
        Assert.Equal(ErrorType.NotFound, (await _app.Send(new GetWorkflowProgressQuery("Document", document))).Error.Type);
        Assert.Equal(ErrorType.NotFound, (await _app.Send(new GetWorkflowProgressQuery("Khong_Co", document))).Error.Type);
    }

    [Fact]
    public async Task Progress_flags_missing_approvers()
    {
        await RealAuthor();
        await RoleWith("CHI_MINH_TOI", _author);
        await Process(Steps(true, RoleStep("CUOI", 1, "CHI_MINH_TOI")));
        var document = await DocumentDraft();
        await Submit(document);

        var progress = (await _app.Send(new GetWorkflowProgressQuery("Document", document))).Value.Current!;
        Assert.True(progress.ApproversMissing);
        Assert.Empty(progress.Steps);
    }

    public void Dispose() => _app.Dispose();
}
