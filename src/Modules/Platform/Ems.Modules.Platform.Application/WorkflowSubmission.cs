using Ems.BuildingBlocks.Application.Security;
using Ems.BuildingBlocks.Application.Workflow;
using Ems.Modules.HumanResource.Contracts;
using Ems.Modules.Organization.Contracts;
using Ems.Modules.Platform.Domain;
using Ems.Modules.Security.Contracts;
using Ems.SharedKernel.Results;
using Ems.SharedKernel.Time;
using Microsoft.EntityFrameworkCore;

namespace Ems.Modules.Platform.Application;

/// <summary>
/// Trình hồ sơ vào quy trình (CL09 <c>Workflow_Service.Workflow_Start_Version()</c>):
/// chọn phiên bản đang hiệu lực (FR-SYS-002), chụp phiên bản hồ sơ (BR-WF-01), lọc bước theo mức tiền,
/// xác định người duyệt cho mọi bước ngay lúc trình (FR-ORG: quy trình đang chạy giữ người duyệt đã xác định).
/// Thiếu người duyệt ở bất kỳ bước nào → giữ Submitted và báo quản trị (FR-SYS-004).
/// </summary>
internal sealed class WorkflowSubmission(
    IPlatformDbContext db,
    ICurrentUser currentUser,
    TimeProvider clock,
    IEnumerable<IWorkflowResourceProvider> resources,
    ISecurityModuleApi security,
    IHumanResourceModuleApi humanResource,
    IOrganizationModuleApi organization,
    Policies.WorkflowPolicyResolver policies,
    IEnumerable<Ems.Modules.Platform.Contracts.IApproverAbsenceProvider> absences)
{
    public IWorkflowResourceProvider? Resource(string resourceType) => resources.FirstOrDefault(r => r.ResourceType == resourceType);

    // Cho lớp lồng LeaderResolver (tham số primary constructor không truy cập được từ lớp lồng).
    private TimeProvider Clock => clock;
    private ISecurityModuleApi Security => security;
    private IHumanResourceModuleApi HumanResource => humanResource;
    private IOrganizationModuleApi Organization => organization;
    private IEnumerable<Ems.Modules.Platform.Contracts.IApproverAbsenceProvider> Absences => absences;

    public Task<bool> HasRunningAsync(string resourceType, Guid resourceId, CancellationToken cancellationToken) =>
        db.WorkflowInstances.AnyAsync(i => i.ResourceType == resourceType && i.ResourceId == resourceId
                                           && (i.Status == WorkflowInstanceStatus.Draft || i.Status == WorkflowInstanceStatus.Submitted
                                               || i.Status == WorkflowInstanceStatus.In_Review), cancellationToken);

    /// <summary>FR-SYS-002: phiên bản Active của quy trình đang dùng cho loại hồ sơ, hiệu lực gần nhất trước thời điểm trình.</summary>
    public async Task<WorkflowVersion?> SelectVersionAsync(string resourceType, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        return await (from v in db.WorkflowVersions
                      join d in db.WorkflowDefinitions on v.WorkflowDefinitionId equals d.Id
                      where d.ResourceType == resourceType && d.Status == WorkflowDefinitionStatus.Active
                            && v.Status == WorkflowVersionStatus.Active && v.EffectiveFrom <= now
                      orderby v.EffectiveFrom descending, v.VersionNumber descending
                      select v).FirstOrDefaultAsync(cancellationToken);
    }

    /// <summary>Tạo quy trình nháp cho hồ sơ (chưa trình). Kiểm tra loại hồ sơ, hồ sơ tồn tại, không có quy trình đang chạy.</summary>
    public async Task<Result<WorkflowInstance>> CreateDraftAsync(string resourceType, Guid resourceId, CancellationToken cancellationToken)
    {
        var provider = Resource(resourceType);
        if (provider is null) return PlatformErrors.ResourceTypeNotSupported(resourceType);
        if (await HasRunningAsync(resourceType, resourceId, cancellationToken)) return PlatformErrors.AlreadyRunning;

        var snapshot = await provider.GetSnapshotAsync(resourceId, cancellationToken);
        if (snapshot.IsFailure) return snapshot.Error;
        var version = await SelectVersionAsync(resourceType, cancellationToken);
        if (version is null) return PlatformErrors.NoActiveVersion;

        var instance = WorkflowInstance.CreateDraft(currentUser.CompanyId, version.Id, resourceType, resourceId, snapshot.Value.Version);
        db.WorkflowInstances.Add(instance);
        _prepared = (instance, snapshot.Value, version);
        return instance;
    }

    /// <summary>Ảnh chụp hồ sơ + phiên bản quy trình vừa đọc khi tạo nháp – trình ngay trong cùng request thì dùng lại, không đọc lại lần hai.</summary>
    private (WorkflowInstance Instance, WorkflowResourceSnapshot Snapshot, WorkflowVersion Version)? _prepared;

    /// <summary>Draft → Submitted → (đủ người duyệt) In_Review. Người trình = người tạo quy trình.</summary>
    public async Task<Result> SubmitAsync(WorkflowInstance instance, CancellationToken cancellationToken, bool? approvalOverride = null)
    {
        var provider = Resource(instance.ResourceType);
        if (provider is null) return PlatformErrors.ResourceTypeNotSupported(instance.ResourceType);
        Result<WorkflowResourceSnapshot> snapshot;
        WorkflowVersion? version;
        if (_prepared is { } p && ReferenceEquals(p.Instance, instance))
        {
            (snapshot, version) = (p.Snapshot, p.Version);
            _prepared = null;
        }
        else
        {
            snapshot = await provider.GetSnapshotAsync(instance.ResourceId, cancellationToken);
            if (snapshot.IsFailure) return snapshot.Error;
            version = await SelectVersionAsync(instance.ResourceType, cancellationToken);
        }
        if (version is null) return PlatformErrors.NoActiveVersion;
        // Chế độ trình duyệt (chốt 2026-11-28, ADR-0010): tắt duyệt → duyệt ngay; "tối đa N cấp" → chỉ N nhóm bước đầu.
        var policy = await policies.GetAsync(instance.ResourceType, cancellationToken);
        // TN-12: phân hệ nguồn ghi đè theo hồ sơ (vd loại văn bản "Luôn duyệt" / "Không duyệt"); công tắc chung Tắt vẫn thắng.
        var overridden = approvalOverride is { } o && !policy.GlobalOff && o != policy.ApprovalEnabled;
        if (overridden) policy = policy with { ApprovalEnabled = approvalOverride!.Value };
        var steps = Policies.WorkflowPolicyResolver.Limit(version.GetPlan().ApplicableSteps(snapshot.Value.Amount, snapshot.Value.Category), policy.MaxLevels);
        if (policy.ApprovalEnabled && steps.Count == 0) return PlatformErrors.NoApplicableStep;

        instance.Submit(version.Id, snapshot.Value.Version);
        if (!policy.ApprovalEnabled)
        {
            AutoApprove(instance, policy.GlobalOff ? "Tắt trình duyệt toàn hệ thống"
                : overridden ? "Không cần duyệt theo cấu hình của hồ sơ (loại văn bản)" : "Tắt trình duyệt cho loại hồ sơ này");
            return Result.Success();
        }
        return await AssignApproversAsync(instance, version.GetPlan(), steps, snapshot.Value, cancellationToken);
    }

    /// <summary>Xác định lại người duyệt cho quy trình đang giữ chờ (Submitted, chưa có task).</summary>
    public async Task<Result> ResolveApproversAsync(WorkflowInstance instance, CancellationToken cancellationToken)
    {
        if (instance.Status != WorkflowInstanceStatus.Submitted) return PlatformErrors.InstanceNotSubmitted;

        var provider = Resource(instance.ResourceType);
        if (provider is null) return PlatformErrors.ResourceTypeNotSupported(instance.ResourceType);
        var snapshot = await provider.GetSnapshotAsync(instance.ResourceId, cancellationToken);
        if (snapshot.IsFailure || snapshot.Value.Version != instance.ResourceVersion) return PlatformErrors.ResourceChanged;

        var version = await db.WorkflowVersions.FirstAsync(v => v.Id == instance.WorkflowVersionId, cancellationToken);
        var plan = version.GetPlan();
        var policy = await policies.GetAsync(instance.ResourceType, cancellationToken);
        var steps = Policies.WorkflowPolicyResolver.Limit(plan.ApplicableSteps(snapshot.Value.Amount, snapshot.Value.Category), policy.MaxLevels);
        return await AssignApproversAsync(instance, plan, steps, snapshot.Value, cancellationToken);
    }

    private async Task<Result> AssignApproversAsync(WorkflowInstance instance, WorkflowPlan plan, IReadOnlyList<WorkflowStep> steps,
        WorkflowResourceSnapshot snapshot, CancellationToken cancellationToken)
    {
        var submitter = instance.CreatedByUserId ?? currentUser.UserId;
        var leaders = new LeaderResolver(this, submitter);

        // Lãnh đạo đơn vị (trưởng/phó của đơn vị công tác chính) tự trình (chốt 2026-11-28): duyệt luôn, trừ các bước "bắt buộc cả khi lãnh đạo trình".
        var submitterIsLeader = await leaders.SubmitterIsLeaderAsync(cancellationToken);
        if (submitterIsLeader)
        {
            steps = steps.Where(s => s.RequiredForLeaders).ToList();
            if (steps.Count == 0)
            {
                AutoApprove(instance, "Lãnh đạo đơn vị trình");
                return Result.Success();
            }
        }

        // Duyệt theo cấp (chốt 2026-11-28): ở bước cấp quản lý, bỏ người trình và người đã duyệt ở cấp quản lý trước; không còn ai thì bỏ qua
        // cấp đó (vd trưởng khoa tự trình → lên thẳng cấp trên). Bỏ qua hết → thiếu người duyệt như cũ (lãnh đạo trình → duyệt luôn).
        var resolved = new List<(WorkflowStep Step, IReadOnlyList<Guid> Users)>();
        var managerApprovers = new HashSet<Guid>();
        foreach (var step in steps)
        {
            var users = (await CandidatesAsync(step.Approver, submitter, leaders, cancellationToken)).Distinct().ToList();
            var isManagerStep = step.Approver.Type is ApproverTypes.ManagerLevel or ApproverTypes.DepartmentManager;
            if (step.Approver.Type == ApproverTypes.ManagerLevel && users.Count > 0)
            {
                var others = users.Where(u => u != submitter && !managerApprovers.Contains(u)).ToList();
                if (others.Count == 0) continue;
                users = others;
            }
            if (isManagerStep) managerApprovers.UnionWith(users);
            resolved.Add((step, users));
        }
        if (resolved.Count == 0)
        {
            if (submitterIsLeader)
            {
                AutoApprove(instance, "Lãnh đạo đơn vị trình");
                return Result.Success();
            }
            instance.HoldForApprovers(steps.Select(s => s.Code).ToList());
            return Result.Success();
        }

        var firstOrder = resolved.Min(s => s.Step.Order);
        var finalOrder = resolved.Max(s => s.Step.Order);
        // FR-SYS-004: nhóm cuối không giao cho người trình/người lập khi chính sách cấm tự duyệt.
        var excluded = plan.ForbidSelfFinalApproval
            ? new HashSet<Guid> { submitter, snapshot.PreparedByUserId ?? Guid.Empty }
            : [];

        var assignments = new List<(WorkflowStep Step, IReadOnlyList<Guid> Users)>();
        var missing = new List<string>();
        foreach (var (step, candidates) in resolved)
        {
            var users = candidates.Where(u => step.Order != finalOrder || !excluded.Contains(u)).ToList();
            if (users.Count == 0) missing.Add(step.Code);
            assignments.Add((step, users));
        }

        if (missing.Count > 0)
        {
            instance.HoldForApprovers(missing);
            return Result.Success();
        }

        foreach (var (step, users) in assignments)
        foreach (var user in users)
            db.WorkflowTasks.Add(WorkflowTask.Create(currentUser.CompanyId, instance.Id, user, step.Code, step.Order == firstOrder));
        instance.StartReview();
        return Result.Success();
    }

    /// <summary>Duyệt ngay (tắt duyệt – ADR-0010, hoặc lãnh đạo tự trình – ADR-0008): không giao bước nào, ghi nhật ký Auto_Approve.</summary>
    private void AutoApprove(WorkflowInstance instance, string reason)
    {
        // Mọi kiểm tra nghiệp vụ khi trình đã chạy (GetSnapshotAsync của phân hệ); kết quả Approved đi Outbox như duyệt thường.
        instance.StartReview();
        instance.Complete(WorkflowInstanceStatus.Approved);
        db.RecordAccess("Workflow_Instance", instance.Id, "Auto_Approve", new
        {
            reason,
            resourceType = instance.ResourceType,
            resourceId = instance.ResourceId,
        });
    }

    private async Task<IReadOnlyList<Guid>> CandidatesAsync(ApproverRule rule, Guid submitter, LeaderResolver leaders, CancellationToken cancellationToken)
    {
        switch (rule.Type)
        {
            case ApproverTypes.Users:
                return await security.GetActiveUserIdsAsync(rule.UserIds.ToList(), cancellationToken);
            case ApproverTypes.Role:
                return await security.GetActiveUserIdsInRoleAsync(rule.RoleCode!, clock.GetUtcNow(), cancellationToken);
            case ApproverTypes.DepartmentManager:
                // Lãnh đạo đơn vị công tác chính của người trình (trưởng; vắng thì phó), chốt lúc trình.
                return await leaders.ApproversAsync(ManagerLevels.Unit, cancellationToken);
            case ApproverTypes.ManagerLevel:
                return await leaders.ApproversAsync(rule.Level, cancellationToken);
            default:
                return [];
        }
    }

    /// <summary>
    /// Lãnh đạo đơn vị theo chức danh (chốt 2026-11-28, ADR-0008):
    /// <list type="bullet">
    /// <item>Trưởng = nhân viên đang có phân công (chính hoặc kiêm nhiệm) ở đơn vị vào chức danh vai trò Head; không có ai → người phụ trách
    /// (Manager_Employee_ID) như trước.</item>
    /// <item>Phó = nhân viên giữ chức danh vai trò Deputy ở đơn vị.</item>
    /// <item>Giao trưởng; trưởng vắng (không có, không có tài khoản hoạt động, hoặc có đơn nghỉ đã duyệt phủ ngày trình) → giao mọi phó, một người
    /// duyệt là xong bước.</item>
    /// </list>
    /// Đọc dữ liệu một lần cho mỗi lần trình.
    /// </summary>
    private sealed class LeaderResolver(WorkflowSubmission owner, Guid submitter)
    {
        private bool _loaded;
        private Guid? _employee;
        private DepartmentChain? _chain;
        private IReadOnlyList<LeadershipPosition> _positions = [];
        private readonly Dictionary<Guid, (IReadOnlyList<Guid> Heads, IReadOnlyList<Guid> Deputies)> _leaders = [];

        private DateOnly Today => owner.Clock.GetLocalToday();

        private async Task LoadAsync(CancellationToken cancellationToken)
        {
            if (_loaded) return;
            _loaded = true;
            _employee = await owner.Security.GetLinkedEmployeeIdAsync(submitter, cancellationToken);
            if (_employee is null) return;
            var placement = await owner.HumanResource.GetPrimaryPlacementAsync(_employee.Value, Today, cancellationToken);
            if (placement is null) return;
            _chain = await owner.Organization.GetDepartmentChainAsync(placement.DepartmentId, cancellationToken);
            _positions = await owner.Organization.GetLeadershipPositionsAsync(cancellationToken);
        }

        private async Task<(IReadOnlyList<Guid> Heads, IReadOnlyList<Guid> Deputies)> LeadersOfAsync(Guid departmentId, CancellationToken cancellationToken)
        {
            if (_leaders.TryGetValue(departmentId, out var cached)) return cached;
            // Chức danh vai trò lãnh đạo dùng chung được cho nhiều đơn vị: đơn vị lấy theo phân công, không theo đơn vị của chức danh.
            IReadOnlyList<Guid> Of(string role) => _positions.Where(p => p.Role == role).Select(p => p.PositionId).ToList();
            var heads = await owner.HumanResource.GetEmployeesInPositionsAsync(departmentId, Of("Head"), Today, cancellationToken);
            if (heads.Count == 0 && _chain!.Managers.TryGetValue(departmentId, out var manager) && manager is { } m) heads = [m];
            var deputies = (await owner.HumanResource.GetEmployeesInPositionsAsync(departmentId, Of("Deputy"), Today, cancellationToken))
                .Except(heads).ToList();
            return _leaders[departmentId] = (heads, deputies);
        }

        public async Task<bool> SubmitterIsLeaderAsync(CancellationToken cancellationToken)
        {
            await LoadAsync(cancellationToken);
            if (_employee is null || _chain is null) return false;
            var (heads, deputies) = await LeadersOfAsync(_chain.Unit, cancellationToken);
            return heads.Contains(_employee.Value) || deputies.Contains(_employee.Value);
        }

        public async Task<IReadOnlyList<Guid>> ApproversAsync(string? level, CancellationToken cancellationToken)
        {
            await LoadAsync(cancellationToken);
            if (_chain is null) return [];
            switch (level)
            {
                case ManagerLevels.Unit:
                    return await UnitApproversAsync(_chain.Unit, cancellationToken);
                case ManagerLevels.Parent:
                    // Đơn vị cha gần nhất có lãnh đạo (trưởng hoặc phó); cha trống thì đi tiếp lên trên.
                    foreach (var id in _chain.Ancestors)
                    {
                        var (heads, deputies) = await LeadersOfAsync(id, cancellationToken);
                        if (heads.Count > 0 || deputies.Count > 0) return await UnitApproversAsync(id, cancellationToken);
                    }
                    return [];
                case ManagerLevels.Top:
                    return _chain.Root == _chain.Unit || _chain.Ancestors.Contains(_chain.Root)
                        ? await UnitApproversAsync(_chain.Root, cancellationToken)
                        : [];
                case ManagerLevels.Branch:
                    if (_chain.BranchManager is not { } branch) return [];
                    var user = await owner.Security.FindActiveUserIdByEmployeeAsync(branch, cancellationToken);
                    return user is null ? [] : [user.Value];
                default:
                    return [];
            }
        }

        private async Task<IReadOnlyList<Guid>> UnitApproversAsync(Guid departmentId, CancellationToken cancellationToken)
        {
            var (heads, deputies) = await LeadersOfAsync(departmentId, cancellationToken);
            var absent = new HashSet<Guid>();
            foreach (var provider in owner.Absences)
                absent.UnionWith(await provider.GetAbsentEmployeeIdsAsync(heads, Today, cancellationToken));
            var present = await UsersAsync(heads.Where(h => !absent.Contains(h)), cancellationToken);
            return present.Count > 0 ? present : await UsersAsync(deputies, cancellationToken);
        }

        private async Task<IReadOnlyList<Guid>> UsersAsync(IEnumerable<Guid> employees, CancellationToken cancellationToken)
        {
            // Giữ thứ tự nhân viên; một truy vấn cho cả nhóm (trước đây mỗi người một truy vấn).
            var list = employees.ToList();
            var map = await owner.Security.GetActiveUserIdsByEmployeesAsync(list, cancellationToken);
            return list.Where(map.ContainsKey).Select(e => map[e]).ToList();
        }
    }
}
