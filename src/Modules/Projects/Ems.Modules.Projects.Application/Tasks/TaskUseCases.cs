using Ems.BuildingBlocks.Application.Errors;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Paging;
using Ems.BuildingBlocks.Application.Persistence;
using Ems.BuildingBlocks.Application.Security;
using Ems.BuildingBlocks.Application.Validation;
using Ems.Modules.Documents.Contracts;
using Ems.Modules.Platform.Contracts;
using Ems.Modules.Projects.Application.Plans;
using Ems.Modules.Projects.Contracts;
using Ems.Modules.Projects.Domain;
using Ems.Modules.Security.Contracts;
using Ems.SharedKernel.Results;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace Ems.Modules.Projects.Application.Tasks;

// FR-PRJ-002 (giai đoạn, mốc, người phụ trách, phụ thuộc; chặn vòng lặp; đổi thời hạn ghi lý do – UAT-094), FR-PRJ-003 (tiến độ, trao đổi, tệp,
// vướng mắc; người phối hợp chỉ cập nhật phạm vi được giao – UAT-095), FR-PRJ-007 (nghiệm thu mốc – UAT-099), NV-08, UI-PRJ-02/03.

[RequirePermission(ProjectPermissions.ProjectRead)]
public sealed record ListProjectTasksQuery(Guid ProjectId) : IQuery<IReadOnlyList<ProjectTaskDto>>;

[RequirePermission(ProjectPermissions.ProjectRead)]
public sealed record GetProjectTaskQuery(Guid Id) : IQuery<ProjectTaskDetailDto>;

[RequirePermission(ProjectPermissions.ProjectManage)]
public sealed record CreateProjectTaskCommand(Guid ProjectId, Guid? ParentTaskId, string Name, Guid OwnerUserId, DateTimeOffset? DueAt)
    : ICommand<ProjectTaskDetailDto>;

/// <summary>If-Match. Dự án đang thực hiện: đổi thời hạn phải có lý do (ghi Audit_Log – FR-PRJ-002).</summary>
[RequirePermission(ProjectPermissions.ProjectManage)]
public sealed record UpdateProjectTaskCommand(Guid Id, byte[] RowVersion, Guid? ParentTaskId, string Name, Guid OwnerUserId, DateTimeOffset? DueAt,
    string? Reason) : ICommand<ProjectTaskDetailDto>;

/// <summary>CL10 Project_Task_Complete(): người phụ trách/người phối hợp; công việc trước phải xong (NV-08). Không đồng nghĩa nghiệm thu.</summary>
[RequirePermission(ProjectPermissions.TaskUpdate)]
public sealed record CompleteProjectTaskCommand(Guid Id, byte[] RowVersion) : ICommand<ProjectTaskDetailDto>;

[RequirePermission(ProjectPermissions.ProjectManage)]
public sealed record ReopenProjectTaskCommand(Guid Id, byte[] RowVersion) : ICommand<ProjectTaskDetailDto>;

[RequirePermission(ProjectPermissions.ProjectManage)]
public sealed record CancelProjectTaskCommand(Guid Id, byte[] RowVersion, string Reason) : ICommand<ProjectTaskDetailDto>;

/// <summary>FR-PRJ-003: cập nhật chỉ thêm (tiến độ, trao đổi, vướng mắc, giải quyết vướng mắc). Tệp gắn qua DOC Document_Link nguồn Project_Task.</summary>
[RequirePermission(ProjectPermissions.TaskUpdate)]
public sealed record AddTaskUpdateCommand(Guid TaskId, string Kind, decimal? Progress, string? Note, Guid? RelatedUpdateId) : ICommand<ProjectTaskDetailDto>;

/// <summary>NV-08: phụ thuộc kết thúc → bắt đầu, cùng dự án, chặn vòng lặp (UAT-094).</summary>
[RequirePermission(ProjectPermissions.ProjectManage)]
public sealed record AddTaskDependencyCommand(Guid SuccessorTaskId, Guid PredecessorTaskId) : ICommand<ProjectTaskDetailDto>;

[RequirePermission(ProjectPermissions.ProjectManage)]
public sealed record RemoveTaskDependencyCommand(Guid Id, byte[] RowVersion) : ICommand<ProjectTaskDetailDto>;

[RequirePermission(ProjectPermissions.ProjectRead)]
public sealed record ListProjectMilestonesQuery(Guid ProjectId) : IQuery<IReadOnlyList<ProjectMilestoneDto>>;

/// <summary>FR-PRJ-007: trình nghiệm thu mốc qua SYS (202) kèm tài liệu bằng chứng.</summary>
[RequirePermission(ProjectPermissions.ProjectSubmit)]
public sealed record SubmitMilestoneCommand(Guid Id, Guid DocumentId, string Conclusion) : ICommand<WorkflowInstanceDto>;

internal sealed class CreateProjectTaskValidator : AbstractValidator<CreateProjectTaskCommand>
{
    public CreateProjectTaskValidator()
    {
        RuleFor(x => x.ProjectId).RequiredId();
        RuleFor(x => x.Name).RequiredText(300);
        RuleFor(x => x.OwnerUserId).RequiredId();
    }
}

internal sealed class UpdateProjectTaskValidator : AbstractValidator<UpdateProjectTaskCommand>
{
    public UpdateProjectTaskValidator()
    {
        RuleFor(x => x.Name).RequiredText(300);
        RuleFor(x => x.OwnerUserId).RequiredId();
        RuleFor(x => x.Reason).MaximumLength(1000);
    }
}

internal sealed class CancelProjectTaskValidator : AbstractValidator<CancelProjectTaskCommand>
{
    public CancelProjectTaskValidator() => RuleFor(x => x.Reason).RequiredText(1000);
}

internal sealed class AddTaskUpdateValidator : AbstractValidator<AddTaskUpdateCommand>
{
    public AddTaskUpdateValidator()
    {
        RuleFor(x => x.Kind).IsEnumName(typeof(ProjectTaskUpdateKind), caseSensitive: true)
            .WithMessage(_ => Texts.T("Progress, Comment, Issue hoặc Issue_Resolved."));
        RuleFor(x => x.Note).MaximumLength(2000);
    }
}

internal sealed class SubmitMilestoneValidator : AbstractValidator<SubmitMilestoneCommand>
{
    public SubmitMilestoneValidator()
    {
        RuleFor(x => x.DocumentId).RequiredId();
        RuleFor(x => x.Conclusion).RequiredText(100);
    }
}

internal sealed class TaskHandlers(
    IProjectsDbContext db,
    ICurrentUser currentUser,
    ProjectAccess access,
    ISecurityModuleApi security,
    IDocumentsModuleApi documents,
    IWorkflowModuleApi workflow) :
    IQueryHandler<ListProjectTasksQuery, IReadOnlyList<ProjectTaskDto>>,
    IQueryHandler<GetProjectTaskQuery, ProjectTaskDetailDto>,
    ICommandHandler<CreateProjectTaskCommand, ProjectTaskDetailDto>,
    ICommandHandler<UpdateProjectTaskCommand, ProjectTaskDetailDto>,
    ICommandHandler<CompleteProjectTaskCommand, ProjectTaskDetailDto>,
    ICommandHandler<ReopenProjectTaskCommand, ProjectTaskDetailDto>,
    ICommandHandler<CancelProjectTaskCommand, ProjectTaskDetailDto>,
    ICommandHandler<AddTaskUpdateCommand, ProjectTaskDetailDto>,
    ICommandHandler<AddTaskDependencyCommand, ProjectTaskDetailDto>,
    ICommandHandler<RemoveTaskDependencyCommand, ProjectTaskDetailDto>,
    IQueryHandler<ListProjectMilestonesQuery, IReadOnlyList<ProjectMilestoneDto>>,
    ICommandHandler<SubmitMilestoneCommand, WorkflowInstanceDto>
{
    public async Task<Result<IReadOnlyList<ProjectTaskDto>>> Handle(ListProjectTasksQuery query, CancellationToken cancellationToken)
    {
        if (!await access.CanAccessAsync(db, ProjectPermissions.ProjectRead, query.ProjectId, cancellationToken)
            || !await db.Projects.AnyAsync(p => p.Id == query.ProjectId, cancellationToken))
            return CommonErrors.NotFound(nameof(Project));
        return await db.ProjectTasks.AsNoTracking().Where(t => t.ProjectId == query.ProjectId).OrderBy(t => t.DueAt == null).ThenBy(t => t.DueAt)
            .ThenBy(t => t.CreatedAt).Select(ProjectTaskMappings.Projection).ToListAsync(cancellationToken);
    }

    public async Task<Result<ProjectTaskDetailDto>> Handle(GetProjectTaskQuery query, CancellationToken cancellationToken)
    {
        var task = await db.ProjectTasks.AsNoTracking().FirstOrDefaultAsync(t => t.Id == query.Id, cancellationToken);
        if (task?.ProjectId is not { } projectId || !await access.CanAccessAsync(db, ProjectPermissions.ProjectRead, projectId, cancellationToken))
            return CommonErrors.NotFound(nameof(ProjectTask));
        return await TaskDetails.BuildAsync(db, task, cancellationToken);
    }

    public async Task<Result<ProjectTaskDetailDto>> Handle(CreateProjectTaskCommand command, CancellationToken cancellationToken)
    {
        var project = await db.Projects.FirstOrDefaultAsync(p => p.Id == command.ProjectId, cancellationToken);
        if (project is null || !await access.CanAccessAsync(db, ProjectPermissions.ProjectManage, project.Id, cancellationToken))
            return CommonErrors.ReferenceNotFound(nameof(Project), "projectId");
        if (!project.IsOpen) return ProjectErrors.ProjectNotOpen;
        var parent = await CheckParentAsync(project.Id, null, command.ParentTaskId, cancellationToken);
        if (parent.IsFailure) return parent.Error;
        var owner = await CheckUserAsync(command.OwnerUserId, cancellationToken);
        if (owner.IsFailure) return owner.Error;

        var task = ProjectTask.Create(currentUser.CompanyId, project.Id, command.ParentTaskId, command.Name, command.OwnerUserId, command.DueAt);
        db.ProjectTasks.Add(task);
        await db.SaveChangesAsync(cancellationToken);
        return await TaskDetails.BuildAsync(db, task, cancellationToken);
    }

    public async Task<Result<ProjectTaskDetailDto>> Handle(UpdateProjectTaskCommand command, CancellationToken cancellationToken)
    {
        var (task, project) = await FindAsync(command.Id, ProjectPermissions.ProjectManage, cancellationToken);
        if (task is null || project is null) return CommonErrors.NotFound(nameof(ProjectTask));
        var version = db.CheckAndTrackVersion(task, command.RowVersion);
        if (version.IsFailure) return version.Error;
        if (!project.IsOpen) return ProjectErrors.ProjectNotOpen;
        if (task.IsClosed) return ProjectErrors.TaskClosed;
        var parent = await CheckParentAsync(project.Id, task.Id, command.ParentTaskId, cancellationToken);
        if (parent.IsFailure) return parent.Error;
        if (command.OwnerUserId != task.OwnerUserId)
        {
            var owner = await CheckUserAsync(command.OwnerUserId, cancellationToken);
            if (owner.IsFailure) return owner.Error;
        }
        if (command.DueAt != task.DueAt)
        {
            // FR-PRJ-002 "thay thời hạn ghi nhận lý do": bắt buộc khi dự án đang thực hiện; luôn ghi vết trước/sau.
            if (project.IsActive && string.IsNullOrWhiteSpace(command.Reason)) return ProjectErrors.DueChangeReasonRequired;
            db.RecordAccess("Project_Task", task.Id, "Change_Due", new { from = task.DueAt, to = command.DueAt, reason = command.Reason?.Trim() });
        }
        task.Set(command.ParentTaskId, command.Name, command.OwnerUserId, command.DueAt);
        await db.SaveChangesAsync(cancellationToken);
        return await TaskDetails.BuildAsync(db, task, cancellationToken);
    }

    public async Task<Result<ProjectTaskDetailDto>> Handle(CompleteProjectTaskCommand command, CancellationToken cancellationToken)
    {
        var (task, project) = await FindAsync(command.Id, null, cancellationToken);
        if (task is null || project is null) return CommonErrors.NotFound(nameof(ProjectTask));
        if (!await access.CanCollaborateAsync(db, task, cancellationToken)) return ProjectErrors.NotTaskCollaborator;
        var version = db.CheckAndTrackVersion(task, command.RowVersion);
        if (version.IsFailure) return version.Error;
        if (!project.IsActive) return ProjectErrors.ProjectNotActive;
        if (!await PredecessorsFinishedAsync(task.Id, cancellationToken)) return ProjectErrors.PredecessorNotFinished;
        task.Complete();
        db.ProjectTaskUpdates.Add(ProjectTaskUpdate.Create(currentUser.CompanyId, task.Id, ProjectTaskUpdateKind.Progress, 100, "Hoàn thành", null));
        await db.SaveChangesAsync(cancellationToken);
        return await TaskDetails.BuildAsync(db, task, cancellationToken);
    }

    public async Task<Result<ProjectTaskDetailDto>> Handle(ReopenProjectTaskCommand command, CancellationToken cancellationToken)
    {
        var (task, project) = await FindAsync(command.Id, ProjectPermissions.ProjectManage, cancellationToken);
        if (task is null || project is null) return CommonErrors.NotFound(nameof(ProjectTask));
        var version = db.CheckAndTrackVersion(task, command.RowVersion);
        if (version.IsFailure) return version.Error;
        if (!project.IsActive) return ProjectErrors.ProjectNotActive;
        task.Reopen();
        await db.SaveChangesAsync(cancellationToken);
        return await TaskDetails.BuildAsync(db, task, cancellationToken);
    }

    public async Task<Result<ProjectTaskDetailDto>> Handle(CancelProjectTaskCommand command, CancellationToken cancellationToken)
    {
        var (task, project) = await FindAsync(command.Id, ProjectPermissions.ProjectManage, cancellationToken);
        if (task is null || project is null) return CommonErrors.NotFound(nameof(ProjectTask));
        var version = db.CheckAndTrackVersion(task, command.RowVersion);
        if (version.IsFailure) return version.Error;
        if (!project.IsOpen) return ProjectErrors.ProjectNotOpen;
        task.Cancel();
        db.RecordAccess("Project_Task", task.Id, "Cancel", new { reason = command.Reason.Trim() });
        await db.SaveChangesAsync(cancellationToken);
        return await TaskDetails.BuildAsync(db, task, cancellationToken);
    }

    public async Task<Result<ProjectTaskDetailDto>> Handle(AddTaskUpdateCommand command, CancellationToken cancellationToken)
    {
        var (task, project) = await FindAsync(command.TaskId, null, cancellationToken);
        if (task is null || project is null) return CommonErrors.NotFound(nameof(ProjectTask));
        if (!await access.CanCollaborateAsync(db, task, cancellationToken)) return ProjectErrors.NotTaskCollaborator; // UAT-095
        if (!project.IsActive) return ProjectErrors.ProjectNotActive;
        var kind = Enum.Parse<ProjectTaskUpdateKind>(command.Kind);
        if (kind == ProjectTaskUpdateKind.Issue_Resolved)
        {
            var related = command.RelatedUpdateId;
            var open = await db.ProjectTaskUpdates.AnyAsync(u => u.Id == related && u.ProjectTaskId == task.Id && u.Kind == ProjectTaskUpdateKind.Issue,
                           cancellationToken)
                       && !await db.ProjectTaskUpdates.AnyAsync(u => u.RelatedUpdateId == related && u.Kind == ProjectTaskUpdateKind.Issue_Resolved,
                           cancellationToken);
            if (!open) return ProjectErrors.IssueNotOpen;
        }
        var update = ProjectTaskUpdate.Create(currentUser.CompanyId, task.Id, kind, command.Progress, command.Note, command.RelatedUpdateId);
        if (kind == ProjectTaskUpdateKind.Progress)
        {
            if (command.Progress > 0 && !await PredecessorsFinishedAsync(task.Id, cancellationToken)) return ProjectErrors.PredecessorNotFinished;
            task.SetProgress(command.Progress!.Value);
        }
        db.ProjectTaskUpdates.Add(update);
        db.LockForUpdate(task); // giải quyết vướng mắc/cập nhật tiến độ song song: một bên 409
        await db.SaveChangesAsync(cancellationToken);
        return await TaskDetails.BuildAsync(db, task, cancellationToken);
    }

    public async Task<Result<ProjectTaskDetailDto>> Handle(AddTaskDependencyCommand command, CancellationToken cancellationToken)
    {
        var (task, project) = await FindAsync(command.SuccessorTaskId, ProjectPermissions.ProjectManage, cancellationToken);
        if (task is null || project is null) return CommonErrors.NotFound(nameof(ProjectTask));
        if (!project.IsOpen) return ProjectErrors.ProjectNotOpen;
        var predecessor = await db.ProjectTasks.AsNoTracking().FirstOrDefaultAsync(t => t.Id == command.PredecessorTaskId, cancellationToken);
        if (predecessor is null) return CommonErrors.ReferenceNotFound(nameof(ProjectTask), "predecessorTaskId");
        if (predecessor.ProjectId != task.ProjectId) return ProjectErrors.DependencyCrossProject;
        if (task.Status == ProjectTaskStatus.Cancelled || predecessor.Status == ProjectTaskStatus.Cancelled) return ProjectErrors.TaskClosed;

        var projectTaskIds = db.ProjectTasks.Where(t => t.ProjectId == project.Id).Select(t => t.Id);
        var edges = await db.ProjectTaskDependencies.AsNoTracking()
            .Where(d => d.Status == ProjectTaskDependencyStatus.Active && projectTaskIds.Contains(d.SuccessorTaskId)).ToListAsync(cancellationToken);
        if (edges.Any(d => d.PredecessorTaskId == predecessor.Id && d.SuccessorTaskId == task.Id)) return ProjectErrors.DependencyExists;
        if (Reaches(edges, task.Id, predecessor.Id)) return ProjectErrors.DependencyCycle; // UAT-094

        db.ProjectTaskDependencies.Add(ProjectTaskDependency.Create(currentUser.CompanyId, predecessor.Id, task.Id));
        db.LockForUpdate(project); // hai phụ thuộc song song có thể cùng tạo vòng: tuần tự hóa theo dự án
        await db.SaveChangesAsync(cancellationToken);
        return await TaskDetails.BuildAsync(db, task, cancellationToken);
    }

    public async Task<Result<ProjectTaskDetailDto>> Handle(RemoveTaskDependencyCommand command, CancellationToken cancellationToken)
    {
        var dependency = await db.ProjectTaskDependencies.FirstOrDefaultAsync(d => d.Id == command.Id, cancellationToken);
        if (dependency is null) return CommonErrors.NotFound(nameof(ProjectTaskDependency));
        var (task, project) = await FindAsync(dependency.SuccessorTaskId, ProjectPermissions.ProjectManage, cancellationToken);
        if (task is null || project is null) return CommonErrors.NotFound(nameof(ProjectTaskDependency));
        var version = db.CheckAndTrackVersion(dependency, command.RowVersion);
        if (version.IsFailure) return version.Error;
        dependency.Remove();
        await db.SaveChangesAsync(cancellationToken);
        return await TaskDetails.BuildAsync(db, task, cancellationToken);
    }

    public async Task<Result<IReadOnlyList<ProjectMilestoneDto>>> Handle(ListProjectMilestonesQuery query, CancellationToken cancellationToken)
    {
        if (!await access.CanAccessAsync(db, ProjectPermissions.ProjectRead, query.ProjectId, cancellationToken)
            || !await db.Projects.AnyAsync(p => p.Id == query.ProjectId, cancellationToken))
            return CommonErrors.NotFound(nameof(Project));
        return await db.ProjectMilestones.AsNoTracking().Where(m => m.ProjectId == query.ProjectId).OrderBy(m => m.DueDate)
            .Select(ProjectMilestoneMappings.Projection).ToListAsync(cancellationToken);
    }

    public async Task<Result<WorkflowInstanceDto>> Handle(SubmitMilestoneCommand command, CancellationToken cancellationToken)
    {
        var milestone = await db.ProjectMilestones.FirstOrDefaultAsync(m => m.Id == command.Id, cancellationToken);
        if (milestone is null || !await access.CanAccessAsync(db, ProjectPermissions.ProjectSubmit, milestone.ProjectId, cancellationToken))
            return CommonErrors.NotFound(nameof(ProjectMilestone));
        var project = await db.Projects.AsNoTracking().FirstAsync(p => p.Id == milestone.ProjectId, cancellationToken);
        if (!project.IsActive) return ProjectErrors.ProjectNotActive;
        if (!milestone.IsPlanned) return ProjectErrors.MilestoneNotPlanned;
        if (!await documents.DocumentExistsAsync(command.DocumentId, cancellationToken)) return CommonErrors.ReferenceNotFound("Document", "documentId");

        milestone.Submit(command.DocumentId, command.Conclusion);
        await db.SaveChangesAsync(cancellationToken); // SYS chụp phiên bản hồ sơ từ bản đã lưu
        Result<WorkflowInstanceDto> submitted;
        try
        {
            submitted = await workflow.SubmitAsync(MilestoneWorkflow.Type, milestone.Id, cancellationToken);
        }
        catch
        {
            await RevertAsync(milestone);
            throw;
        }
        if (submitted.IsFailure) await RevertAsync(milestone);
        return submitted;
    }

    /// <summary>Bù trừ khi SYS không nhận hồ sơ: mốc về chờ nghiệm thu.</summary>
    private async Task RevertAsync(ProjectMilestone milestone)
    {
        milestone.Return();
        await db.SaveChangesAsync(CancellationToken.None);
    }

    /// <summary>Công việc và dự án của nó; <paramref name="permission"/> null = chỉ cần quyền xem dự án (kiểm tra người phối hợp riêng).</summary>
    private async Task<(ProjectTask? Task, Project? Project)> FindAsync(Guid taskId, string? permission, CancellationToken cancellationToken)
    {
        var task = await db.ProjectTasks.FirstOrDefaultAsync(t => t.Id == taskId, cancellationToken);
        if (task?.ProjectId is not { } projectId) return (null, null);
        var allowed = permission is null
            ? await access.CanAccessAsync(db, ProjectPermissions.ProjectRead, projectId, cancellationToken) || await access.CanCollaborateAsync(db, task, cancellationToken)
            : await access.CanAccessAsync(db, permission, projectId, cancellationToken);
        if (!allowed) return (null, null);
        return (task, await db.Projects.FirstOrDefaultAsync(p => p.Id == projectId, cancellationToken));
    }

    private async Task<Result> CheckParentAsync(Guid projectId, Guid? taskId, Guid? parentTaskId, CancellationToken cancellationToken)
    {
        if (parentTaskId is not { } parentId) return Result.Success();
        var parent = await db.ProjectTasks.AsNoTracking().FirstOrDefaultAsync(t => t.Id == parentId, cancellationToken);
        if (parent is null || parent.ProjectId != projectId || parent.Status == ProjectTaskStatus.Cancelled) return ProjectErrors.TaskParentInvalid;
        if (taskId is null) return Result.Success();
        // Đổi cha: không chọn chính nó hoặc công việc con cháu của nó.
        var current = parent;
        var visited = new HashSet<Guid>();
        while (current is not null && visited.Add(current.Id))
        {
            if (current.Id == taskId) return ProjectErrors.TaskParentCycle;
            if (current.ParentTaskId is not { } next) break;
            current = await db.ProjectTasks.AsNoTracking().FirstOrDefaultAsync(t => t.Id == next, cancellationToken);
        }
        return Result.Success();
    }

    private async Task<Result> CheckUserAsync(Guid userId, CancellationToken cancellationToken) =>
        (await security.GetActiveUserIdsAsync([userId], cancellationToken)).Contains(userId) ? Result.Success() : ProjectErrors.UserNotActive;

    /// <summary>NV-08: mọi công việc trước (phụ thuộc còn hiệu lực) đã hoàn thành hoặc đã hủy.</summary>
    private async Task<bool> PredecessorsFinishedAsync(Guid taskId, CancellationToken cancellationToken)
    {
        var predecessors = db.ProjectTaskDependencies.Where(d => d.SuccessorTaskId == taskId && d.Status == ProjectTaskDependencyStatus.Active)
            .Select(d => d.PredecessorTaskId);
        return !await db.ProjectTasks.AnyAsync(t => predecessors.Contains(t.Id) && !(t.Status == ProjectTaskStatus.Completed
                                                                                     || t.Status == ProjectTaskStatus.Cancelled), cancellationToken);
    }

    /// <summary>Có đường từ <paramref name="from"/> tới <paramref name="to"/> theo chiều trước → sau.</summary>
    internal static bool Reaches(IReadOnlyList<ProjectTaskDependency> edges, Guid from, Guid to)
    {
        var next = edges.ToLookup(d => d.PredecessorTaskId, d => d.SuccessorTaskId);
        var stack = new Stack<Guid>([from]);
        var seen = new HashSet<Guid>();
        while (stack.Count > 0)
        {
            var node = stack.Pop();
            if (node == to) return true;
            if (!seen.Add(node)) continue;
            foreach (var successor in next[node]) stack.Push(successor);
        }
        return false;
    }
}

internal static class TaskDetails
{
    public static async Task<ProjectTaskDetailDto> BuildAsync(IProjectsDbContext db, ProjectTask task, CancellationToken cancellationToken)
    {
        var updates = await db.ProjectTaskUpdates.AsNoTracking().Where(u => u.ProjectTaskId == task.Id).OrderBy(u => u.CreatedAt)
            .Select(ProjectTaskUpdateMappings.Projection).ToListAsync(cancellationToken);
        var dependencies = await db.ProjectTaskDependencies.AsNoTracking()
            .Where(d => d.Status == ProjectTaskDependencyStatus.Active && (d.SuccessorTaskId == task.Id || d.PredecessorTaskId == task.Id))
            .Select(ProjectTaskDependencyMappings.Projection).ToListAsync(cancellationToken);
        var resolved = updates.Where(u => u.Kind == nameof(ProjectTaskUpdateKind.Issue_Resolved)).Select(u => u.RelatedUpdateId).ToHashSet();
        var openIssues = updates.Where(u => u.Kind == nameof(ProjectTaskUpdateKind.Issue) && !resolved.Contains(u.Id)).Select(u => u.Id).ToList();
        return new ProjectTaskDetailDto(task.ToDto(), updates, dependencies, openIssues);
    }
}
