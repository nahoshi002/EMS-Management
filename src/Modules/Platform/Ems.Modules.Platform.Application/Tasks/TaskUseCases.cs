using Ems.BuildingBlocks.Application.Errors;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Security;
using Ems.Modules.Platform.Contracts;
using Ems.Modules.Platform.Domain;
using Ems.Modules.Security.Contracts;
using Ems.SharedKernel.Results;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace Ems.Modules.Platform.Application.Tasks;

// API-SYS-07 · FR-SYS-003 (duyệt, từ chối, trả bổ sung có lý do; không duyệt lặp), FR-SYS-004 (không tự duyệt cuối),
// BR-WF-01 (duyệt gắn phiên bản hồ sơ), FR-IAM-006 (quyết thay theo ủy quyền, ghi cả hai người).

/// <summary>Hàng đợi của người gọi: bước giao cho mình và bước của người đã ủy quyền cho mình còn hiệu lực.</summary>
[RequirePermission(PlatformPermissions.Task.Decide)]
public sealed record ListMyWorkflowTasksQuery(WorkflowTaskStatus? Status) : IQuery<IReadOnlyList<WorkflowTaskQueueItemDto>>;

[RequirePermission(PlatformPermissions.Task.Decide)]
public sealed record DecideWorkflowTaskCommand(Guid TaskId, WorkflowTaskDecision Decision, string? Reason) : ICommand<WorkflowTaskDto>;

internal sealed class DecideWorkflowTaskValidator : AbstractValidator<DecideWorkflowTaskCommand>
{
    public DecideWorkflowTaskValidator()
    {
        RuleFor(x => x.Reason).MaximumLength(1000);
        RuleFor(x => x.Reason).Must(r => !string.IsNullOrWhiteSpace(r)).When(x => x.Decision != WorkflowTaskDecision.Approved)
            .WithMessage(_ => Texts.T("Từ chối hoặc trả bổ sung phải có lý do (FR-SYS-003)."));
    }
}

internal sealed class TaskHandlers(
    IPlatformDbContext db,
    ICurrentUser currentUser,
    TimeProvider clock,
    WorkflowSubmission submission,
    ISecurityModuleApi security) :
    IQueryHandler<ListMyWorkflowTasksQuery, IReadOnlyList<WorkflowTaskQueueItemDto>>,
    ICommandHandler<DecideWorkflowTaskCommand, WorkflowTaskDto>
{
    public async Task<Result<IReadOnlyList<WorkflowTaskQueueItemDto>>> Handle(ListMyWorkflowTasksQuery query, CancellationToken cancellationToken)
    {
        var me = currentUser.UserId;
        var grants = await security.GetEffectiveDelegationsToAsync(me, clock.GetUtcNow(), cancellationToken);
        var delegators = grants.Select(g => g.FromUserId).Distinct().ToList();
        var status = query.Status ?? WorkflowTaskStatus.Pending;
        // Việc đã xong của người ủy quyền: chỉ việc chính mình quyết qua ủy quyền đó – lọc ngay trong SQL (trước đây nạp cả lịch sử của người ủy quyền).
        var pending = status == WorkflowTaskStatus.Pending;
        var delegationIds = grants.Select(g => (Guid?)g.DelegationId).Distinct().ToList();

        var rows = await (from t in db.WorkflowTasks
                          join i in db.WorkflowInstances on t.WorkflowInstanceId equals i.Id
                          where t.Status == status && (t.AssignedUserId == me
                                || (pending ? delegators.Contains(t.AssignedUserId) : delegationIds.Contains(t.DelegationId)))
                          orderby t.CreatedAt
                          select new { Task = t, i.ResourceType, i.ResourceId })
            .AsNoTracking().ToListAsync(cancellationToken);

        var items = new List<WorkflowTaskQueueItemDto>();
        foreach (var row in rows)
        {
            if (row.Task.AssignedUserId == me)
            {
                items.Add(new WorkflowTaskQueueItemDto(row.Task.ToDto(), row.ResourceType, row.ResourceId, null));
                continue;
            }
            var grant = grants.FirstOrDefault(g => g.FromUserId == row.Task.AssignedUserId && (g.ScopeType == "All" || g.ScopeType == row.ResourceType));
            // FR-IAM-006: người được ủy quyền thấy việc ĐANG CHỜ của người ủy quyền; việc đã xong chỉ thấy việc chính mình quyết qua ủy quyền đó.
            if (grant is not null && status != WorkflowTaskStatus.Pending && row.Task.DelegationId != grant.DelegationId) grant = null;
            if (grant is not null) items.Add(new WorkflowTaskQueueItemDto(row.Task.ToDto(), row.ResourceType, row.ResourceId, grant.DelegationId));
        }
        return Result.Success<IReadOnlyList<WorkflowTaskQueueItemDto>>(items);
    }

    public async Task<Result<WorkflowTaskDto>> Handle(DecideWorkflowTaskCommand command, CancellationToken cancellationToken)
    {
        var task = await db.WorkflowTasks.FirstOrDefaultAsync(t => t.Id == command.TaskId, cancellationToken);
        if (task is null) return CommonErrors.NotFound(nameof(WorkflowTask));
        var instance = await db.WorkflowInstances.FirstAsync(i => i.Id == task.WorkflowInstanceId, cancellationToken);

        // Người quyết: người được giao, hoặc người được ủy quyền trực tiếp còn hiệu lực (không ủy quyền nối tiếp).
        var now = clock.GetUtcNow();
        var actor = currentUser.UserId;
        Guid? delegationId = null;
        if (task.AssignedUserId != actor)
        {
            delegationId = await security.FindEffectiveDelegationAsync(task.AssignedUserId, actor, instance.ResourceType, now, cancellationToken);
            if (delegationId is null) return PlatformErrors.TaskNotAssigned;
        }

        // FR-SYS-003: chỉ bước đang chờ, của quy trình đang duyệt, mới quyết được – không duyệt lặp.
        if (task.Status != WorkflowTaskStatus.Pending || instance.Status != WorkflowInstanceStatus.In_Review) return PlatformErrors.TaskNotPending;

        var plan = (await db.WorkflowVersions.FirstAsync(v => v.Id == instance.WorkflowVersionId, cancellationToken)).GetPlan();
        var tasks = await db.WorkflowTasks.Where(t => t.WorkflowInstanceId == instance.Id).ToListAsync(cancellationToken);
        task = tasks.Single(t => t.Id == task.Id);

        if (command.Decision == WorkflowTaskDecision.Approved)
        {
            var provider = submission.Resource(instance.ResourceType);
            var snapshot = provider is null ? null : await provider.GetSnapshotAsync(instance.ResourceId, cancellationToken);
            // BR-WF-01: hồ sơ đổi sau khi trình (hoặc không còn trình được) → không duyệt phiên bản cũ.
            if (snapshot is null || snapshot.IsFailure || snapshot.Value.Version != instance.ResourceVersion) return PlatformErrors.ResourceChanged;

            // FR-SYS-004: người trình/người lập không duyệt nhóm bước cuối – kể cả khi quyết thay theo ủy quyền.
            if (plan.ForbidSelfFinalApproval && WorkflowProgress.IsFinalGroup(plan, tasks, task)
                && (actor == instance.CreatedByUserId || actor == snapshot.Value.PreparedByUserId))
                return PlatformErrors.SelfApprovalForbidden;
        }

        task.Decide(command.Decision, command.Reason, now, delegationId);
        WorkflowProgress.Apply(instance, plan, tasks, task);
        // Khóa lạc quan trên quy trình: hai người cùng bước/cùng nhóm quyết song song → một người nhận 412.
        db.LockForUpdate(instance);
        if (delegationId is not null)
            db.RecordAccess("Workflow_Task", task.Id, "Decide_By_Delegation",
                new { delegationId, assignedUserId = task.AssignedUserId, actorUserId = actor, decision = command.Decision.ToString() });
        await db.SaveChangesAsync(cancellationToken);
        return task.ToDto();
    }
}
