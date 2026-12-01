using Ems.BuildingBlocks.Application.Errors;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Persistence;
using Ems.BuildingBlocks.Application.Security;
using Ems.BuildingBlocks.Application.Validation;
using Ems.Modules.HumanResource.Contracts;
using Ems.Modules.Platform.Domain;
using Ems.Modules.Security.Contracts;
using Ems.SharedKernel.Results;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace Ems.Modules.Platform.Application.Override;

// Mức 2 – gỡ kẹt quy trình duyệt (chốt 2026-11-28, ADR-0009). Mức 3 – lối tắt tài khoản. Bắt buộc lý do, ghi Admin_Override.*.

/// <param name="Problems">MissingApprovers (giữ chờ thiếu người duyệt), InactiveAssignee (người được giao bị khóa), Overdue (chờ quá hạn).</param>
public sealed record StuckWorkflowDto(Guid InstanceId, string ResourceType, Guid ResourceId, string Status, string? SubmittedBy,
    DateTimeOffset SubmittedAt, DateTimeOffset? WaitingSince, IReadOnlyList<StuckTaskDto> PendingTasks, IReadOnlyList<string> Problems,
    string RowVersion);

public sealed record StuckTaskDto(Guid TaskId, string StepCode, Guid AssignedUserId, string AssignedTo, bool AssigneeActive, string Status);

[AllowAuthenticated]
public sealed record ListStuckWorkflowsQuery(int? OverdueDays) : IQuery<IReadOnlyList<StuckWorkflowDto>>;

[AllowAuthenticated]
public sealed record ReassignWorkflowTaskCommand(Guid TaskId, Guid NewUserId, string Reason) : ICommand<StuckTaskDto>;

[AllowAuthenticated]
public sealed record OverrideCancelWorkflowCommand(Guid InstanceId, byte[] RowVersion, string Reason) : ICommand<string>;

[AllowAuthenticated]
public sealed record OverrideResolveApproversCommand(Guid InstanceId, string Reason) : ICommand<string>;

[AllowAuthenticated]
public sealed record OverrideUnlockUserCommand(Guid UserId, string Reason) : ICommand<string>;

[AllowAuthenticated]
public sealed record OverrideGrantRoleCommand(Guid UserId, Guid RoleId, DateTimeOffset EffectiveTo, string Reason) : ICommand<Guid>;

internal sealed class ReassignWorkflowTaskValidator : AbstractValidator<ReassignWorkflowTaskCommand>
{
    public ReassignWorkflowTaskValidator() { RuleFor(x => x.NewUserId).RequiredId(); RuleFor(x => x.Reason).Reason(1000); }
}

internal sealed class OverrideCancelWorkflowValidator : AbstractValidator<OverrideCancelWorkflowCommand>
{
    public OverrideCancelWorkflowValidator() => RuleFor(x => x.Reason).Reason(1000);
}

internal sealed class OverrideResolveApproversValidator : AbstractValidator<OverrideResolveApproversCommand>
{
    public OverrideResolveApproversValidator() => RuleFor(x => x.Reason).Reason(1000);
}

internal sealed class OverrideUnlockUserValidator : AbstractValidator<OverrideUnlockUserCommand>
{
    public OverrideUnlockUserValidator() { RuleFor(x => x.UserId).RequiredId(); RuleFor(x => x.Reason).Reason(1000); }
}

internal sealed class OverrideGrantRoleValidator : AbstractValidator<OverrideGrantRoleCommand>
{
    public OverrideGrantRoleValidator()
    {
        RuleFor(x => x.UserId).RequiredId();
        RuleFor(x => x.RoleId).RequiredId();
        RuleFor(x => x.Reason).Reason(1000);
    }
}

internal sealed class WorkflowOverrideHandlers(
    IPlatformDbContext db,
    OverrideAccess access,
    WorkflowSubmission submission,
    ISecurityModuleApi security,
    IHumanResourceModuleApi humanResource,
    TimeProvider clock) :
    IQueryHandler<ListStuckWorkflowsQuery, IReadOnlyList<StuckWorkflowDto>>,
    ICommandHandler<ReassignWorkflowTaskCommand, StuckTaskDto>,
    ICommandHandler<OverrideCancelWorkflowCommand, string>,
    ICommandHandler<OverrideResolveApproversCommand, string>,
    ICommandHandler<OverrideUnlockUserCommand, string>,
    ICommandHandler<OverrideGrantRoleCommand, Guid>
{
    public const int DefaultOverdueDays = 3;

    public async Task<Result<IReadOnlyList<StuckWorkflowDto>>> Handle(ListStuckWorkflowsQuery query, CancellationToken cancellationToken)
    {
        if ((await access.RequireAsync(OverrideLevel.Workflow, cancellationToken)) is { IsFailure: true } denied) return denied.Error;
        var overdueBefore = clock.GetUtcNow().AddDays(-Math.Clamp(query.OverdueDays ?? DefaultOverdueDays, 0, 365));

        var running = await db.WorkflowInstances.AsNoTracking()
            .Where(i => i.Status == WorkflowInstanceStatus.Submitted || i.Status == WorkflowInstanceStatus.In_Review)
            .OrderBy(i => i.CreatedAt).Take(1000).ToListAsync(cancellationToken);
        var ids = running.Select(i => i.Id).ToList();
        var tasks = await db.WorkflowTasks.AsNoTracking()
            .Where(t => ids.Contains(t.WorkflowInstanceId) && t.Status == WorkflowTaskStatus.Pending).ToListAsync(cancellationToken);
        var assignees = tasks.Select(t => t.AssignedUserId).Distinct().ToList();
        var active = (await security.GetActiveUserIdsAsync(assignees, cancellationToken)).ToHashSet();
        var names = await humanResource.GetUserDisplayNamesAsync(
            assignees.Concat(running.Select(i => i.CreatedByUserId ?? Guid.Empty)).Where(x => x != Guid.Empty).Distinct().ToList(), cancellationToken);
        string NameOf(Guid id) => names.TryGetValue(id, out var n) ? n.Name : "—";

        var result = new List<StuckWorkflowDto>();
        foreach (var instance in running)
        {
            var pending = tasks.Where(t => t.WorkflowInstanceId == instance.Id).ToList();
            var since = pending.Count > 0 ? pending.Min(t => t.UpdatedAt ?? t.CreatedAt) : instance.UpdatedAt ?? instance.CreatedAt;
            var problems = new List<string>();
            if (instance.Status == WorkflowInstanceStatus.Submitted) problems.Add("MissingApprovers");
            if (pending.Count > 0 && pending.All(t => !active.Contains(t.AssignedUserId))) problems.Add("InactiveAssignee");
            if (since < overdueBefore) problems.Add("Overdue");
            if (problems.Count == 0) continue;
            result.Add(new StuckWorkflowDto(instance.Id, instance.ResourceType, instance.ResourceId, instance.Status.ToString(),
                instance.CreatedByUserId is { } by ? NameOf(by) : null, instance.CreatedAt, since,
                pending.Select(t => new StuckTaskDto(t.Id, t.StepCode, t.AssignedUserId, NameOf(t.AssignedUserId), active.Contains(t.AssignedUserId),
                    t.Status.ToString())).ToList(),
                problems, Convert.ToBase64String(instance.RowVersion)));
        }
        return result;
    }

    public async Task<Result<StuckTaskDto>> Handle(ReassignWorkflowTaskCommand command, CancellationToken cancellationToken)
    {
        if ((await access.RequireAsync(OverrideLevel.Workflow, cancellationToken)) is { IsFailure: true } denied) return denied.Error;
        var task = await db.WorkflowTasks.FirstOrDefaultAsync(t => t.Id == command.TaskId, cancellationToken);
        if (task is null) return CommonErrors.NotFound(nameof(WorkflowTask));
        var instance = await db.WorkflowInstances.FirstAsync(i => i.Id == task.WorkflowInstanceId, cancellationToken);
        if (instance.Status != WorkflowInstanceStatus.In_Review) return PlatformErrors.TaskNotPending;

        var tasks = await db.WorkflowTasks.Where(t => t.WorkflowInstanceId == instance.Id).ToListAsync(cancellationToken);
        if (tasks.Any(t => t.StepCode == task.StepCode && t.AssignedUserId == command.NewUserId && t.Id != task.Id))
            return Error.Conflict("OVERRIDE_ALREADY_ASSIGNED", "Người này đã được giao bước này.");
        // FR-SYS-004: người trình/người lập vẫn không được duyệt nhóm bước cuối dù giao lại bằng công cụ.
        var plan = (await db.WorkflowVersions.FirstAsync(v => v.Id == instance.WorkflowVersionId, cancellationToken)).GetPlan();
        if (plan.ForbidSelfFinalApproval && WorkflowProgress.IsFinalGroup(plan, tasks, task) && command.NewUserId == instance.CreatedByUserId)
            return PlatformErrors.SelfApprovalForbidden;
        if ((await security.GetActiveUserIdsAsync([command.NewUserId], cancellationToken)).Count == 0)
            return CommonErrors.ReferenceNotFound("User", "newUserId");

        var from = task.AssignedUserId;
        task.Reassign(command.NewUserId);
        db.LockForUpdate(instance);
        db.RecordAccess("Workflow_Task", task.Id, "Admin_Override.Workflow",
            new { level = 2, tool = "Reassign", instanceId = instance.Id, from, to = command.NewUserId, reason = command.Reason.Trim() });
        await db.SaveChangesAsync(cancellationToken);
        var names = await humanResource.GetUserDisplayNamesAsync([command.NewUserId], cancellationToken);
        return new StuckTaskDto(task.Id, task.StepCode, task.AssignedUserId, names.TryGetValue(task.AssignedUserId, out var n) ? n.Name : "—", true,
            task.Status.ToString());
    }

    public async Task<Result<string>> Handle(OverrideCancelWorkflowCommand command, CancellationToken cancellationToken)
    {
        if ((await access.RequireAsync(OverrideLevel.Workflow, cancellationToken)) is { IsFailure: true } denied) return denied.Error;
        var instance = await db.WorkflowInstances.FirstOrDefaultAsync(i => i.Id == command.InstanceId, cancellationToken);
        if (instance is null) return CommonErrors.NotFound(nameof(WorkflowInstance));
        var version = db.CheckAndTrackVersion(instance, command.RowVersion);
        if (version.IsFailure) return version.Error;

        instance.Cancel();
        WorkflowProgress.CloseOpen(await db.WorkflowTasks.Where(t => t.WorkflowInstanceId == instance.Id).ToListAsync(cancellationToken));
        db.RecordAccess("Workflow_Instance", instance.Id, "Admin_Override.Workflow", new { level = 2, tool = "Cancel", reason = command.Reason.Trim() });
        await db.SaveChangesAsync(cancellationToken);
        return instance.Status.ToString();
    }

    public async Task<Result<string>> Handle(OverrideResolveApproversCommand command, CancellationToken cancellationToken)
    {
        if ((await access.RequireAsync(OverrideLevel.Workflow, cancellationToken)) is { IsFailure: true } denied) return denied.Error;
        var instance = await db.WorkflowInstances.FirstOrDefaultAsync(i => i.Id == command.InstanceId, cancellationToken);
        if (instance is null) return CommonErrors.NotFound(nameof(WorkflowInstance));
        var resolved = await submission.ResolveApproversAsync(instance, cancellationToken);
        if (resolved.IsFailure) return resolved.Error;
        db.LockForUpdate(instance);
        db.RecordAccess("Workflow_Instance", instance.Id, "Admin_Override.Workflow", new { level = 2, tool = "Resolve_Approvers", reason = command.Reason.Trim() });
        await db.SaveChangesAsync(cancellationToken);
        return instance.Status.ToString();
    }

    public async Task<Result<string>> Handle(OverrideUnlockUserCommand command, CancellationToken cancellationToken)
    {
        if ((await access.RequireAsync(OverrideLevel.Edit, cancellationToken)) is { IsFailure: true } denied) return denied.Error;
        if (command.UserId == access.Me) return OverrideErrors.SelfProtected(Texts.T("Không dùng công cụ vượt quyền cho tài khoản của chính mình."));
        var result = await security.OverrideUnlockUserAsync(command.UserId, command.Reason.Trim(), cancellationToken);
        return result.IsFailure ? result.Error : "Active";
    }

    public async Task<Result<Guid>> Handle(OverrideGrantRoleCommand command, CancellationToken cancellationToken)
    {
        if ((await access.RequireAsync(OverrideLevel.Edit, cancellationToken)) is { IsFailure: true } denied) return denied.Error;
        if (command.UserId == access.Me) return OverrideErrors.SelfProtected(Texts.T("Không tự cấp vai trò cho chính mình – nhờ quản trị khác."));
        return await security.OverrideGrantRoleAsync(command.UserId, command.RoleId, command.EffectiveTo, command.Reason.Trim(), cancellationToken);
    }
}
