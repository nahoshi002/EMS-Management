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
    Policies.WorkflowPolicyResolver policies)
{
    public IWorkflowResourceProvider? Resource(string resourceType) => resources.FirstOrDefault(r => r.ResourceType == resourceType);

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
        return instance;
    }

    /// <summary>Draft → Submitted → (đủ người duyệt) In_Review. Người trình = người tạo quy trình.</summary>
    public async Task<Result> SubmitAsync(WorkflowInstance instance, CancellationToken cancellationToken)
    {
        var provider = Resource(instance.ResourceType);
        if (provider is null) return PlatformErrors.ResourceTypeNotSupported(instance.ResourceType);
        var snapshot = await provider.GetSnapshotAsync(instance.ResourceId, cancellationToken);
        if (snapshot.IsFailure) return snapshot.Error;

        var version = await SelectVersionAsync(instance.ResourceType, cancellationToken);
        if (version is null) return PlatformErrors.NoActiveVersion;
        // Chế độ trình duyệt (chốt 2026-11-28, ADR-0010): tắt duyệt → duyệt ngay; "tối đa N cấp" → chỉ N nhóm bước đầu.
        var policy = await policies.GetAsync(instance.ResourceType, cancellationToken);
        var steps = Policies.WorkflowPolicyResolver.Limit(version.GetPlan().ApplicableSteps(snapshot.Value.Amount, snapshot.Value.Category), policy.MaxLevels);
        if (policy.ApprovalEnabled && steps.Count == 0) return PlatformErrors.NoApplicableStep;

        instance.Submit(version.Id, snapshot.Value.Version);
        if (!policy.ApprovalEnabled)
        {
            // Mọi kiểm tra nghiệp vụ khi trình đã chạy (GetSnapshotAsync của phân hệ); kết quả Approved đi Outbox như duyệt thường.
            instance.StartReview();
            instance.Complete(WorkflowInstanceStatus.Approved);
            db.RecordAccess("Workflow_Instance", instance.Id, "Auto_Approve", new
            {
                reason = policy.GlobalOff ? "Tắt trình duyệt toàn hệ thống" : "Tắt trình duyệt cho loại hồ sơ này",
                resourceType = instance.ResourceType,
                resourceId = instance.ResourceId,
            });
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

        // Duyệt theo cấp (chốt 2026-11-28): cấp quản lý mà người được xác định là chính người trình, hoặc đã là người duyệt ở cấp quản lý
        // trước đó, thì bỏ qua cấp đó (vd trưởng khoa tự trình → lên thẳng cấp trên). Bỏ qua hết → thiếu người duyệt như cũ.
        var resolved = new List<(WorkflowStep Step, IReadOnlyList<Guid> Users)>();
        var managerApprovers = new HashSet<Guid>();
        foreach (var step in steps)
        {
            var users = (await CandidatesAsync(step.Approver, submitter, cancellationToken)).Distinct().ToList();
            var isManagerStep = step.Approver.Type is ApproverTypes.ManagerLevel or ApproverTypes.DepartmentManager;
            if (step.Approver.Type == ApproverTypes.ManagerLevel && users.Count == 1
                && (users[0] == submitter || managerApprovers.Contains(users[0])))
                continue;
            if (isManagerStep) managerApprovers.UnionWith(users);
            resolved.Add((step, users));
        }
        if (resolved.Count == 0)
        {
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

    private async Task<IReadOnlyList<Guid>> CandidatesAsync(ApproverRule rule, Guid submitter, CancellationToken cancellationToken)
    {
        switch (rule.Type)
        {
            case ApproverTypes.Users:
                return await security.GetActiveUserIdsAsync(rule.UserIds.ToList(), cancellationToken);
            case ApproverTypes.Role:
                return await security.GetActiveUserIdsInRoleAsync(rule.RoleCode!, clock.GetUtcNow(), cancellationToken);
            case ApproverTypes.DepartmentManager:
            {
                // Người trình → nhân viên → đơn vị công tác chính hôm nay → người phụ trách → tài khoản.
                var employee = await security.GetLinkedEmployeeIdAsync(submitter, cancellationToken);
                if (employee is null) return [];
                var placement = await humanResource.GetPrimaryPlacementAsync(employee.Value, clock.GetLocalToday(), cancellationToken);
                if (placement is null) return [];
                var manager = await organization.GetDepartmentManagerEmployeeIdAsync(placement.DepartmentId, cancellationToken);
                if (manager is null) return [];
                var user = await security.FindActiveUserIdByEmployeeAsync(manager.Value, cancellationToken);
                return user is null ? [] : [user.Value];
            }
            case ApproverTypes.ManagerLevel:
            {
                // Người trình → nhân viên → đơn vị công tác chính hôm nay → người phụ trách theo cấp → tài khoản.
                var employee = await security.GetLinkedEmployeeIdAsync(submitter, cancellationToken);
                if (employee is null) return [];
                var placement = await humanResource.GetPrimaryPlacementAsync(employee.Value, clock.GetLocalToday(), cancellationToken);
                if (placement is null) return [];
                var chain = await organization.GetManagerChainAsync(placement.DepartmentId, cancellationToken);
                var manager = rule.Level switch
                {
                    ManagerLevels.Unit => chain.Unit,
                    ManagerLevels.Parent => chain.Parent,
                    ManagerLevels.Top => chain.Top,
                    ManagerLevels.Branch => chain.Branch,
                    _ => null,
                };
                if (manager is null) return [];
                var user = await security.FindActiveUserIdByEmployeeAsync(manager.Value, cancellationToken);
                return user is null ? [] : [user.Value];
            }
            default:
                return [];
        }
    }
}
