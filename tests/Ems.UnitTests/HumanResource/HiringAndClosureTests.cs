using System.Reflection;
using Ems.BuildingBlocks.Application.Workflow;
using Ems.BuildingBlocks.Infrastructure.Outbox;
using Ems.Modules.Asset.Application.Assets;
using Ems.Modules.Finance.Contracts;
using Ems.Modules.HumanResource.Application;
using Ems.Modules.HumanResource.Application.Employees;
using Ems.Modules.HumanResource.Application.Personnel;
using Ems.Modules.HumanResource.Domain;
using Ems.Modules.Organization.Application.Departments;
using Ems.Modules.Organization.Application.Positions;
using Ems.Modules.Platform.Domain;
using Ems.Modules.Security.Application.Users;
using Ems.Modules.Security.Domain;
using Ems.Modules.Security.Domain.Permissions;
using Ems.Modules.Security.Domain.Roles;
using Ems.Modules.Security.Domain.Users;
using Ems.SharedKernel.Domain;
using Ems.SharedKernel.Results;
using Ems.UnitTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Ems.UnitTests.HumanResource;

/// <summary>
/// Rà soát luồng nghiệp vụ 2026-12-11 (chốt 2026-12-12): B10 (việc bàn giao không có người phụ trách), B13 (nhánh từ chối hồ sơ nhân viên, quyết định
/// nghỉ việc), C2 (SQ01/AC01 – việc tiếp nhận nhân viên mới), C3 (SQ02/AC01 – đóng hồ sơ nghỉ việc). Đồng hồ: 10/11/2026 10:00 giờ Việt Nam.
/// </summary>
public sealed class HiringAndClosureTests : IDisposable
{
    private static AdvanceBalanceDto[] _advances = [];
    private readonly TestApp _app = new(configure: s => s.AddScoped(_ => FinanceStub.Create(() => _advances)));
    private Guid _author, _approver, _unit, _position;

    private static readonly DateOnly Today = new(2026, 11, 10);

    private static byte[] V(string rowVersion) => Convert.FromBase64String(rowVersion);

    private async Task SeedAsync()
    {
        _advances = [];
        _author = _app.User.UserId;
        _unit = (await _app.Send(new CreateDepartmentCommand("KKB", "Khoa Khám bệnh", null, null, new DateOnly(2020, 1, 1), null, null))).Value.Id;
        await _app.ApproveAsync("Department", _unit);
        _position = (await _app.Send(new CreatePositionCommand(_unit, "DD", "Điều dưỡng", 5, null))).Value.Id;
        _approver = await _app.Sec(async db =>
        {
            var user = User.Create(_app.User.CompanyId, "duyet-hr", UserType.Service, null, null);
            db.Users.Add(user);
            await db.SaveChangesAsync();
            return user.Id;
        });
        foreach (var type in new[] { "Employee_Contract", "Employee_Decision" })
        {
            var definition = (await _app.Send(new Ems.Modules.Platform.Application.Definitions.CreateWorkflowDefinitionCommand($"QT-{type}", $"Duyệt {type}",
                type))).Value;
            var json = $$"""{ "steps": [ { "code": "DUYET", "order": 1, "approver": { "type": "Users", "userIds": ["{{_approver}}"] } } ] }""";
            var draft = (await _app.Send(new Ems.Modules.Platform.Application.Definitions.CreateWorkflowVersionCommand(definition.Id, json,
                _app.Clock.Now.AddDays(-1)))).Value;
            await _app.Send(new Ems.Modules.Platform.Application.Definitions.ActivateWorkflowVersionCommand(draft.Id, V(draft.RowVersion)));
        }
    }

    /// <summary>Nhân viên nháp có phân công chính tại khoa (chưa duyệt).</summary>
    private async Task<Guid> DraftEmployee(string code)
    {
        var id = (await _app.Send(new CreateEmployeeCommand(code, $"Nhân viên {code}", null, null, null, null, null))).Value.Id;
        await _app.Send(new CreateAssignmentCommand(id, _position, _unit, true, new DateOnly(2025, 1, 1), null));
        return id;
    }

    private async Task<Guid> ApprovedEmployee(string code)
    {
        var id = await DraftEmployee(code);
        await _app.ApproveAsync("Employee", id);
        return id;
    }

    private Task<List<EmployeeHiringTask>> HiringTasks(Guid employee) =>
        _app.Hr(db => db.EmployeeHiringTasks.AsNoTracking().Where(t => t.EmployeeId == employee).OrderBy(t => t.Type).ToListAsync());

    /// <summary>Tài khoản có một quyền với phạm vi vai trò cho trước (IAM thật – GrantResolver).</summary>
    private Task<Guid> Holder(string login, string permissionCode, RoleScopeType scope, Guid? scopeId) => _app.Sec(async db =>
    {
        var companyId = _app.User.CompanyId;
        var user = User.Create(companyId, login, UserType.Employee, null, null);
        var role = Role.Create(companyId, $"R-{login}", $"Vai trò {login}");
        var parts = permissionCode.Split('.');
        var permission = await db.Permissions.FirstOrDefaultAsync(p => p.Code == permissionCode)
            ?? Permission.Create(companyId, permissionCode, parts[1], parts[2], null);
        if (db.Entry(permission).State == EntityState.Detached) db.Permissions.Add(permission);
        db.AddRange(user, role);
        db.AddRange(RolePermission.Create(companyId, role.Id, permission.Id, scope == RoleScopeType.Company ? "Company" : "Department"),
            UserRole.Create(companyId, user.Id, role.Id, scope, scopeId, _app.Clock.Now.AddDays(-1), null));
        await db.SaveChangesAsync();
        return user.Id;
    });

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

    /// <summary>Giả lập Worker cho một loại sự kiện của HR (bộ xử lý thật của module HR, dựng từ DI của TestApp).</summary>
    private async Task<int> RunHrOutbox(string eventType)
    {
        var events = await _app.Sys(db => db.OutboxEvents.Where(e => e.State == "Pending" && e.Payload.Contains($"\"{eventType}\"")).ToListAsync());
        foreach (var e in events)
        {
            var message = new ClaimedOutboxEvent(e.Id, e.CompanyId, e.SourceType, e.SourceId, e.Payload, e.CreatedAt, e.CreatedByUserId);
            await _app.WithScope(async sp =>
            {
                IOutboxMessageHandler handler = eventType == nameof(OffboardingClosed)
                    ? ActivatorUtilities.CreateInstance<Ems.Modules.HumanResource.Infrastructure.OffboardingClosedHandler>(sp)
                    : ActivatorUtilities.CreateInstance<Ems.Modules.HumanResource.Infrastructure.EmployeeHiringTaskAssignedHandler>(sp);
                await handler.HandleAsync(message, CancellationToken.None);
                return 0;
            });
            await _app.Sys(async db =>
            {
                var row = await db.OutboxEvents.SingleAsync(x => x.Id == e.Id);
                db.Entry(row).Property(x => x.State).CurrentValue = "Done";
                return await db.SaveChangesAsync();
            });
        }
        return events.Count;
    }

    private async Task<Guid> ApprovedTermination(Guid employee, string number)
    {
        var decision = (await _app.Send(new CreateDecisionCommand(employee, "Nghi_Viec", number, Today.AddDays(2), null))).Value;
        var submitted = (await _app.Send(new SubmitDecisionCommand(decision.Decision.Id))).Value;
        await Decide(submitted.Id, WorkflowTaskDecision.Approved);
        return decision.Decision.Id;
    }

    private async Task WaiveAllOffboardingTasks(Guid employee)
    {
        foreach (var task in (await _app.Send(new GetOffboardingQuery(employee))).Value.OpenTasks)
            Assert.True((await _app.Send(new WaiveOffboardingTaskCommand(task.Id, V(task.RowVersion), "Không phát sinh"))).IsSuccess);
    }

    // ---- C2: việc tiếp nhận (SQ01 "Tạo việc cấp quyền và bàn giao, Ghi việc đào tạo tiếp nhận"; AC01 "Giao đồng thời các việc theo checklist") ----

    [Fact]
    public async Task C2_SQ01_approving_employee_creates_three_tasks_owned_by_permission_holders_covering_the_department()
    {
        await SeedAsync();
        var otherUnit = (await _app.Send(new CreateDepartmentCommand("KNOI", "Khoa Nội", null, null, new DateOnly(2020, 1, 1), null, null))).Value.Id;
        var admin = await Holder("it01", HiringTaskOwners.AccountProvisioning, RoleScopeType.Company, null);
        var otherAssetManager = await Holder("ts-noi", HiringTaskOwners.EquipmentHandover, RoleScopeType.Department, otherUnit);
        var assetManager = await Holder("ts-kkb", HiringTaskOwners.EquipmentHandover, RoleScopeType.Department, _unit);
        var trainer = await Holder("dt01", HiringTaskOwners.InductionTraining, RoleScopeType.Company, null);

        var employee = await ApprovedEmployee("NV10");
        var tasks = await HiringTasks(employee);
        Assert.Equal([EmployeeHiringTaskType.Account_Provisioning, EmployeeHiringTaskType.Equipment_Handover, EmployeeHiringTaskType.Induction_Training],
            tasks.Select(t => t.Type).Order());
        Assert.All(tasks, t => Assert.Equal(EmployeeHiringTaskStatus.Open, t.Status));
        Assert.Equal(admin, tasks.Single(t => t.Type == EmployeeHiringTaskType.Account_Provisioning).OwnerUserId);
        Assert.Equal(assetManager, tasks.Single(t => t.Type == EmployeeHiringTaskType.Equipment_Handover).OwnerUserId); // không phải quản lý khoa khác
        Assert.NotEqual(otherAssetManager, assetManager);
        Assert.Equal(trainer, tasks.Single(t => t.Type == EmployeeHiringTaskType.Induction_Training).OwnerUserId);

        // Thông báo qua Outbox: mỗi việc một sự kiện, bộ xử lý gửi thông báo cho người phụ trách.
        Assert.Equal(3, await RunHrOutbox(nameof(EmployeeHiringTaskAssigned)));
        Assert.True(await _app.Eml(db => db.Notifications.AnyAsync(n => n.UserId == assetManager)));
        Assert.Equal(0, await RunHrOutbox(nameof(EmployeeHiringTaskAssigned)));
    }

    [Fact]
    public async Task C2_department_scoped_holder_is_preferred_over_company_wide_holder()
    {
        await SeedAsync();
        // Người có quyền toàn công ty tạo trước (Guid nhỏ hơn) vẫn không được chọn khi khoa của nhân viên có người phụ trách riêng.
        var companyWide = await Holder("ts-all", HiringTaskOwners.EquipmentHandover, RoleScopeType.Company, null);
        var departmentManager = await Holder("ts-kkb2", HiringTaskOwners.EquipmentHandover, RoleScopeType.Department, _unit);

        var employee = await ApprovedEmployee("NV12");
        var handover = (await HiringTasks(employee)).Single(t => t.Type == EmployeeHiringTaskType.Equipment_Handover);
        Assert.Equal(departmentManager, handover.OwnerUserId);
        Assert.NotEqual(companyWide, handover.OwnerUserId);
    }

    [Fact]
    public async Task C2_no_permission_holder_falls_back_to_the_preparer_with_audit_and_rerun_is_idempotent()
    {
        await SeedAsync();
        var employee = await ApprovedEmployee("NV10");
        var tasks = await HiringTasks(employee);
        Assert.Equal(3, tasks.Count);
        Assert.All(tasks, t => Assert.Equal(_author, t.OwnerUserId));
        Assert.Equal(3, await _app.Sys(db => db.AuditLogs.CountAsync(a => a.ResourceType == "EmployeeHiringTask" && a.Action == "Owner_Fallback_To_Preparer")));

        // Kết quả duyệt đến lại (Worker chạy lại) – không tạo trùng.
        Assert.Equal(0, await _app.WithScope(sp => sp.GetRequiredService<HiringTaskPlanner>().PlanAsync(_app.User.CompanyId, employee, _author,
            CancellationToken.None)));
        Assert.Equal(3, (await HiringTasks(employee)).Count);
    }

    [Fact]
    public async Task C2_first_main_contract_approval_plans_tasks_once_and_later_contracts_do_not()
    {
        await SeedAsync();
        // Nhân viên chuyển từ dữ liệu cũ (đang hoạt động, chưa có việc tiếp nhận): hợp đồng chính đầu tiên được duyệt là tiếp nhận.
        var employee = await _app.Hr(async db =>
        {
            var migrated = Employee.CreateMigrated(_app.User.CompanyId, "NV20", "Nhân viên chuyển", null, null, null, null, null);
            db.Employees.Add(migrated);
            await db.SaveChangesAsync();
            db.EmployeeAssignments.Add(EmployeeAssignment.Create(_app.User.CompanyId, migrated.Id, _position, _unit, true, new DateOnly(2025, 1, 1), null));
            await db.SaveChangesAsync();
            return migrated.Id;
        });
        Assert.Empty(await HiringTasks(employee));

        async Task<Guid> ApproveContract(string number, DateOnly from, DateOnly to)
        {
            var document = (await _app.Send(new Ems.Modules.Documents.Application.Documents.CreateDocumentCommand($"VB-{number}", "Hợp đồng", "Hop_Dong",
                "Noi_Bo"))).Value.Id;
            var contract = (await _app.Send(new CreateContractCommand(employee, null, number, "Xac_Dinh_Thoi_Han", from, to, document))).Value;
            var submitted = (await _app.Send(new SubmitContractCommand(contract.Id))).Value;
            await Decide(submitted.Id, WorkflowTaskDecision.Approved);
            return contract.Id;
        }

        await ApproveContract("HD-01", Today, Today.AddMonths(6).AddDays(-1));
        var tasks = await HiringTasks(employee);
        Assert.Equal(3, tasks.Count);
        Assert.All(tasks, t => Assert.Equal(_author, t.OwnerUserId));

        // Hoàn thành một việc rồi duyệt hợp đồng tiếp theo: không lập lại việc nào.
        await _app.Send(new WaiveHiringTaskCommand(tasks[0].Id, tasks[0].RowVersion, "Đã có tài khoản"));
        await ApproveContract("HD-02", Today.AddMonths(6), Today.AddYears(2));
        Assert.Equal(3, (await HiringTasks(employee)).Count);
    }

    [Fact]
    public async Task C2_owner_completes_task_others_are_forbidden_and_manager_can_waive_with_reason()
    {
        await SeedAsync();
        var admin = await Holder("it01", HiringTaskOwners.AccountProvisioning, RoleScopeType.Company, null);
        var employee = await ApprovedEmployee("NV10");
        var account = (await HiringTasks(employee)).Single(t => t.Type == EmployeeHiringTaskType.Account_Provisioning);
        var training = (await HiringTasks(employee)).Single(t => t.Type == EmployeeHiringTaskType.Induction_Training);

        // Người khác, không có quyền quản lý → 403.
        _app.User.UserId = Guid.NewGuid();
        _app.Permissions.Denied.Add(HumanResourcePermissions.Probation.Manage);
        Assert.Equal(ErrorType.Forbidden, (await _app.Send(new CompleteHiringTaskCommand(account.Id, account.RowVersion, null))).Error.Type);
        // Người phụ trách hoàn thành được; việc của tôi.
        _app.User.UserId = admin;
        Assert.Single((await _app.Send(new ListHiringTasksQuery(null, true, true))).Value);
        Assert.Equal(ErrorType.PreconditionFailed, (await _app.Send(new CompleteHiringTaskCommand(account.Id, [9, 9], null))).Error.Type);
        var done = (await _app.Send(new CompleteHiringTaskCommand(account.Id, account.RowVersion, null))).Value;
        Assert.Equal("Done", done.Task.Status);
        Assert.Equal("HR_TASK_NOT_OPEN", (await _app.Send(new CompleteHiringTaskCommand(account.Id, V(done.RowVersion), null))).Error.Code);
        _app.Permissions.Denied.Clear();
        _app.User.UserId = _author;

        Assert.Equal(ErrorType.Validation, (await _app.Send(new WaiveHiringTaskCommand(training.Id, training.RowVersion, " "))).Error.Type);
        Assert.Equal("Waived", (await _app.Send(new WaiveHiringTaskCommand(training.Id, training.RowVersion, "Đã học ở đơn vị cũ"))).Value.Task.Status);
        Assert.True(await _app.Sys(db => db.AuditLogs.AnyAsync(a => a.ResourceType == "EmployeeHiringTask" && a.Action == "Waive")));
    }

    [Fact]
    public void C2_hiring_task_state_machine_allows_open_to_done_or_waived_only()
    {
        var task = EmployeeHiringTask.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), EmployeeHiringTaskType.Equipment_Handover, null, []);
        task.Complete(null);
        Assert.Equal(EmployeeHiringTaskStatus.Done, task.Status);
        Assert.Throws<DomainException>(() => task.Waive());
        Assert.Throws<DomainException>(() => task.Complete(null));
    }

    // ---- B13: nhánh từ chối (AGENTS quy tắc 2) ----

    [Fact]
    public async Task B13_SQ01_rejected_employee_profile_stays_draft_and_creates_no_hiring_tasks()
    {
        await SeedAsync();
        var employee = await DraftEmployee("NV10");
        await _app.WithScope(async sp =>
        {
            var handler = sp.GetServices<IWorkflowOutcomeHandler>().Single(h => h.ResourceType == "Employee");
            var snapshot = await sp.GetServices<IWorkflowResourceProvider>().Single(p => p.ResourceType == "Employee").GetSnapshotAsync(employee);
            await handler.ApplyAsync(new WorkflowCompletion(Guid.NewGuid(), "Employee", employee, snapshot.Value.Version, WorkflowOutcome.Rejected));
            return 0;
        });
        Assert.Equal("Draft", (await _app.Send(new GetEmployeeQuery(employee))).Value.Status);
        Assert.Empty(await HiringTasks(employee));
    }

    [Fact]
    public async Task B13_SQ02_rejected_termination_decision_returns_to_draft_without_checklist_or_lock()
    {
        await SeedAsync();
        var employee = await ApprovedEmployee("NV10");
        var user = (await _app.Send(new CreateUserCommand("nv10", "Employee", employee, null))).Value.Id;
        var decision = (await _app.Send(new CreateDecisionCommand(employee, "Nghi_Viec", "QD-NV", Today, null))).Value;
        var submitted = (await _app.Send(new SubmitDecisionCommand(decision.Decision.Id))).Value;
        await Decide(submitted.Id, WorkflowTaskDecision.Rejected);
        var rejected = (await _app.Send(new GetDecisionQuery(decision.Decision.Id))).Value;
        Assert.Equal("Draft", rejected.Decision.Status);
        Assert.Empty(rejected.Tasks);
        Assert.Equal(0, await _app.WithScope(sp => sp.GetRequiredService<PersonnelLifecycleService>().RunAsync(CancellationToken.None)));
        Assert.Equal(UserStatus.Active, await _app.Sec(db => db.Users.Where(u => u.Id == user).Select(u => u.Status).SingleAsync()));
        Assert.Equal("HR_OFFBOARDING_NO_DECISION", (await _app.Send(new CloseOffboardingCommand(employee, null))).Error.Code);
    }

    // ---- B10: việc bàn giao không có người phụ trách ----

    [Fact]
    public async Task B10_handover_task_without_role_holder_goes_to_decision_maker_and_is_logged()
    {
        await SeedAsync();
        var employee = await ApprovedEmployee("NV10");
        var decision = await ApprovedTermination(employee, "QD-NV");
        var view = (await _app.Send(new GetDecisionQuery(decision))).Value;
        Assert.Equal(2, view.Tasks.Count); // không bỏ qua việc nào
        Assert.All(view.Tasks, t => Assert.Equal(_author, t.OwnerUserId));
        Assert.Equal(2, await _app.Sys(db => db.AuditLogs.CountAsync(a => a.ResourceType == "Offboarding_Task"
            && a.Action == "Owner_Fallback_To_Decision_Maker")));
    }

    // ---- C3: đóng hồ sơ nghỉ việc (SQ02 "Tất cả hoàn thành → khóa quyền, đóng hồ sơ"; AC01 "Chỉ đóng khi đủ bằng chứng") ----

    [Fact]
    public async Task C3_close_is_blocked_by_open_tasks_held_equipment_and_unsettled_advances()
    {
        await SeedAsync();
        var employee = await ApprovedEmployee("NV10");
        Assert.Equal("HR_OFFBOARDING_NO_DECISION", (await _app.Send(new CloseOffboardingCommand(employee, null))).Error.Code);
        await ApprovedTermination(employee, "QD-NV");
        Assert.False((await _app.Send(new GetOffboardingQuery(employee))).Value.CanClose);
        Assert.Equal("HR_OFFBOARDING_OPEN_TASKS", (await _app.Send(new CloseOffboardingCommand(employee, null))).Error.Code);
        await WaiveAllOffboardingTasks(employee);

        // Thiết bị còn giữ (AST qua IAssetModuleApi).
        var type = (await _app.Send(new CreateEquipmentTypeCommand("MT", "Máy tính"))).Value.Id;
        var equipment = (await _app.Send(new CreateEquipmentCommand(type, "TB-01", "Laptop", "M1", "SN-1"))).Value.Id;
        var assignment = await _app.Asset(async db =>
        {
            var a = Ems.Modules.Asset.Domain.EquipmentAssignment.Create(_app.User.CompanyId, equipment, employee, _unit, _app.Clock.Now.AddDays(-30), null);
            a.Accept();
            db.EquipmentAssignments.Add(a);
            await db.SaveChangesAsync();
            return a.Id;
        });
        Assert.Equal("HR_OFFBOARDING_EQUIPMENT_HELD", (await _app.Send(new CloseOffboardingCommand(employee, null))).Error.Code);
        await _app.Asset(async db =>
        {
            (await db.EquipmentAssignments.SingleAsync(a => a.Id == assignment)).Return(_app.Clock.Now, _app.Clock.Now);
            return await db.SaveChangesAsync();
        });

        // Tạm ứng chưa quyết toán (FIN qua IFinanceModuleApi) – cả khi công ty còn nợ nhân viên (số dư âm).
        _advances = [new AdvanceBalanceDto(employee, "VND", 0, 500_000, 0, 0, -500_000, "Payable", [], _app.Clock.Now)];
        Assert.Equal("HR_OFFBOARDING_ADVANCE_OUTSTANDING", (await _app.Send(new CloseOffboardingCommand(employee, null))).Error.Code);
        _advances = [new AdvanceBalanceDto(employee, "VND", 1_000_000, 0, 1_000_000, 0, 0, "Settled", [], _app.Clock.Now)];
        Assert.True((await _app.Send(new GetOffboardingQuery(employee))).Value.CanClose);
        Assert.True((await _app.Send(new CloseOffboardingCommand(employee, "Đủ bằng chứng"))).IsSuccess);
    }

    [Fact]
    public async Task C3_closing_is_a_logged_step_that_locks_the_account_via_outbox_and_cannot_repeat()
    {
        await SeedAsync();
        var employee = await ApprovedEmployee("NV10");
        var user = (await _app.Send(new CreateUserCommand("nv10", "Employee", employee, null))).Value.Id;
        await ApprovedTermination(employee, "QD-NV");
        await WaiveAllOffboardingTasks(employee);

        _app.User.UserId = Guid.NewGuid();
        _app.Permissions.Denied.Add(HumanResourcePermissions.Offboarding.Manage);
        Assert.Equal(ErrorType.Forbidden, (await _app.Send(new CloseOffboardingCommand(employee, null))).Error.Type);
        _app.Permissions.Denied.Clear();
        _app.User.UserId = _author;

        var closed = (await _app.Send(new CloseOffboardingCommand(employee, "Đủ bằng chứng"))).Value;
        Assert.NotNull(closed.Closure);
        Assert.Equal(("Đủ bằng chứng", false), (closed.Closure!.Note, closed.CanClose));
        Assert.True(await _app.Sys(db => db.AuditLogs.AnyAsync(a => a.ResourceType == "Offboarding_Closure" && a.Action == "Close")));
        Assert.Equal("HR_OFFBOARDING_CLOSED", (await _app.Send(new CloseOffboardingCommand(employee, null))).Error.Code);

        // Khóa tài khoản do Worker xử lý sự kiện OffboardingClosed (không gọi IAM trong transaction HR).
        Assert.Equal(UserStatus.Active, await _app.Sec(db => db.Users.Where(u => u.Id == user).Select(u => u.Status).SingleAsync()));
        Assert.Equal(1, await RunHrOutbox(nameof(OffboardingClosed)));
        Assert.Equal(UserStatus.Locked, await _app.Sec(db => db.Users.Where(u => u.Id == user).Select(u => u.Status).SingleAsync()));
        Assert.Equal(1, await _app.Hr(db => db.OffboardingClosures.CountAsync(c => c.EmployeeId == employee)));
    }

    public void Dispose() => _app.Dispose();

    /// <summary>Thay IFinanceModuleApi: chỉ trả số dư tạm ứng cho trước; hàm khác không dùng trong các ca này.</summary>
    public class FinanceStub : DispatchProxy
    {
        private Func<AdvanceBalanceDto[]> _source = () => [];

        public static IFinanceModuleApi Create(Func<AdvanceBalanceDto[]> source)
        {
            var proxy = DispatchProxy.Create<IFinanceModuleApi, FinanceStub>();
            ((FinanceStub)(object)proxy)._source = source;
            return proxy;
        }

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) =>
            targetMethod?.Name == nameof(IFinanceModuleApi.GetEmployeeAdvanceBalancesAsync)
                ? Task.FromResult<IReadOnlyList<AdvanceBalanceDto>>(_source())
                : throw new NotSupportedException(targetMethod?.Name);
    }
}
