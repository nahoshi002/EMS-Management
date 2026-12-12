using System.Globalization;
using Ems.BuildingBlocks.Application.Errors;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Paging;
using Ems.BuildingBlocks.Application.Persistence;
using Ems.BuildingBlocks.Application.Security;
using Ems.BuildingBlocks.Application.Validation;
using Ems.Modules.Platform.Contracts;
using Ems.Modules.Projects.Contracts;
using Ems.Modules.Projects.Domain;
using Ems.Modules.Security.Contracts;
using Ems.SharedKernel.Results;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace Ems.Modules.Projects.Application.Plans;

// FR-PRJ-001 (đề xuất mục tiêu, phạm vi, đầu ra, chủ trì, ngân sách; chỉ thực hiện sau phê duyệt – UAT-093), FR-PRJ-005 (thay đổi phạm vi/thời hạn/kinh phí
// trình duyệt, giữ kế hoạch gốc, so sánh phiên bản – UAT-097), FR-PRJ-007 (đóng dự án qua duyệt), API-PRJ-01..05, SQ13, AC10, WF10.

[RequirePermission(ProjectPermissions.ProjectRead)]
public sealed record ListProjectsQuery(PageRequest Page, string? Search, ProjectStatus? Status) : IQuery<PagedResult<ProjectDto>>;

[RequirePermission(ProjectPermissions.ProjectRead)]
public sealed record GetProjectQuery(Guid Id) : IQuery<ProjectDetailDto>;

/// <summary>API-PRJ-02: đề xuất (Draft) kèm bản kế hoạch nháp 1.</summary>
[RequirePermission(ProjectPermissions.ProjectCreate)]
public sealed record CreateProjectCommand(string Code, string Name, Guid OwnerUserId, SavePlanRequest Plan) : ICommand<ProjectDetailDto>;

/// <summary>API-PRJ-04 (If-Match): tên; chủ trì chỉ khi còn là đề xuất.</summary>
[RequirePermission(ProjectPermissions.ProjectCreate)]
public sealed record UpdateProjectCommand(Guid Id, byte[] RowVersion, string Name, Guid OwnerUserId) : ICommand<ProjectDetailDto>;

/// <summary>Hủy đề xuất chưa duyệt (If-Match).</summary>
[RequirePermission(ProjectPermissions.ProjectCreate)]
public sealed record CancelProjectCommand(Guid Id, byte[] RowVersion) : ICommand<ProjectDetailDto>;

/// <summary>FR-PRJ-005: lập bản thay đổi kế hoạch (nháp N+1) cho dự án đang thực hiện.</summary>
[RequirePermission(ProjectPermissions.ProjectManage)]
public sealed record CreateBaselineChangeCommand(Guid ProjectId, SavePlanRequest Plan) : ICommand<BaselineViewDto>;

/// <summary>Sửa bản kế hoạch nháp (If-Match theo phiên bản kế hoạch). Bản 1 của đề xuất: quyền lập đề xuất; bản thay đổi: quyền quản lý.</summary>
[RequirePermission(ProjectPermissions.ProjectCreate)]
public sealed record UpdateBaselineCommand(Guid ProjectId, Guid BaselineId, byte[] RowVersion, SavePlanRequest Plan) : ICommand<BaselineViewDto>;

[RequirePermission(ProjectPermissions.ProjectCreate)]
public sealed record CancelBaselineChangeCommand(Guid ProjectId, Guid BaselineId, byte[] RowVersion) : ICommand<BaselineViewDto>;

[RequirePermission(ProjectPermissions.ProjectRead)]
public sealed record ListBaselinesQuery(Guid ProjectId) : IQuery<IReadOnlyList<BaselineViewDto>>;

[RequirePermission(ProjectPermissions.ProjectRead)]
public sealed record CompareBaselinesQuery(Guid ProjectId, int FromVersion, int ToVersion) : IQuery<BaselineComparisonDto>;

/// <summary>API-PRJ-05: trình bản kế hoạch đang soạn (bản 1 = đề xuất; bản sau = thay đổi) qua SYS (202).</summary>
[RequirePermission(ProjectPermissions.ProjectSubmit)]
public sealed record SubmitProjectCommand(Guid Id) : ICommand<WorkflowInstanceDto>;

/// <summary>
/// FR-PRJ-007: trình đóng dự án qua SYS (202) khi đủ mốc đã nghiệm thu, không còn công việc / hành động khắc phục đang mở (C13).
/// If-Match = Row_Version của dự án (quy tắc 9, B6).
/// </summary>
[RequirePermission(ProjectPermissions.ProjectSubmit)]
public sealed record SubmitProjectClosureCommand(Guid Id, byte[] RowVersion) : ICommand<WorkflowInstanceDto>;

internal sealed class PlanValidator : AbstractValidator<SavePlanRequest>
{
    public PlanValidator()
    {
        RuleFor(x => x.Objective).RequiredText(2000);
        RuleFor(x => x.Scope).RequiredText(4000);
        RuleFor(x => x.Deliverables).RequiredText(4000);
        RuleFor(x => x.ChangeReason).MaximumLength(1000);
        RuleFor(x => x.BudgetAmount).GreaterThanOrEqualTo(0);
        RuleFor(x => x.Milestones).NotEmpty().WithMessage(_ => Texts.T("Kế hoạch cần ít nhất một mốc nghiệm thu (đầu ra – FR-PRJ-001)."));
        RuleForEach(x => x.Milestones).ChildRules(m => m.RuleFor(x => x.Name).RequiredText(200));
        RuleFor(x => x.Milestones).Must(m => m is null || m.Where(x => x.MilestoneId is not null).Select(x => x.MilestoneId).Distinct().Count()
                == m.Count(x => x.MilestoneId is not null))
            .WithMessage(_ => Texts.T("Mốc trùng nhau."));
    }
}

internal sealed class CreateProjectValidator : AbstractValidator<CreateProjectCommand>
{
    public CreateProjectValidator()
    {
        RuleFor(x => x.Code).RequiredText(30);
        RuleFor(x => x.Name).RequiredText(200);
        RuleFor(x => x.OwnerUserId).RequiredId();
        RuleFor(x => x.Plan).NotNull().SetValidator(new PlanValidator());
    }
}

internal sealed class UpdateProjectValidator : AbstractValidator<UpdateProjectCommand>
{
    public UpdateProjectValidator()
    {
        RuleFor(x => x.Name).RequiredText(200);
        RuleFor(x => x.OwnerUserId).RequiredId();
    }
}

internal sealed class CreateBaselineChangeValidator : AbstractValidator<CreateBaselineChangeCommand>
{
    public CreateBaselineChangeValidator() => RuleFor(x => x.Plan).NotNull().SetValidator(new PlanValidator());
}

internal sealed class UpdateBaselineValidator : AbstractValidator<UpdateBaselineCommand>
{
    public UpdateBaselineValidator() => RuleFor(x => x.Plan).NotNull().SetValidator(new PlanValidator());
}

internal sealed class ProjectHandlers(
    IProjectsDbContext db,
    ICurrentUser currentUser,
    ProjectAccess access,
    ISecurityModuleApi security,
    IWorkflowModuleApi workflow,
    IModuleTransaction transaction) :
    IQueryHandler<ListProjectsQuery, PagedResult<ProjectDto>>,
    IQueryHandler<GetProjectQuery, ProjectDetailDto>,
    ICommandHandler<CreateProjectCommand, ProjectDetailDto>,
    ICommandHandler<UpdateProjectCommand, ProjectDetailDto>,
    ICommandHandler<CancelProjectCommand, ProjectDetailDto>,
    ICommandHandler<CreateBaselineChangeCommand, BaselineViewDto>,
    ICommandHandler<UpdateBaselineCommand, BaselineViewDto>,
    ICommandHandler<CancelBaselineChangeCommand, BaselineViewDto>,
    IQueryHandler<ListBaselinesQuery, IReadOnlyList<BaselineViewDto>>,
    IQueryHandler<CompareBaselinesQuery, BaselineComparisonDto>,
    ICommandHandler<SubmitProjectCommand, WorkflowInstanceDto>,
    ICommandHandler<SubmitProjectClosureCommand, WorkflowInstanceDto>
{
    private static readonly SortMap<Project> Sort = new SortMap<Project>().Add("code", p => p.Code).Add("startDate", p => p.StartDate)
        .Add("createdAt", p => p.CreatedAt).Default("code");

    public async Task<Result<PagedResult<ProjectDto>>> Handle(ListProjectsQuery query, CancellationToken cancellationToken)
    {
        var ids = (await access.ProjectIdsAsync(db, ProjectPermissions.ProjectRead, cancellationToken))?.ToList();
        var search = query.Search?.Trim();
        return await db.Projects.AsNoTracking()
            .WhereIf(ids is not null, p => ids!.Contains(p.Id))
            .WhereIf(!string.IsNullOrEmpty(search), p => p.Code.Contains(search!) || p.Name.Contains(search!))
            .WhereIf(query.Status is not null, p => p.Status == query.Status)
            .ToPageAsync(query.Page, Sort, ProjectMappings.Projection, cancellationToken);
    }

    public async Task<Result<ProjectDetailDto>> Handle(GetProjectQuery query, CancellationToken cancellationToken)
    {
        var project = await FindAsync(query.Id, ProjectPermissions.ProjectRead, true, cancellationToken);
        return project is null ? CommonErrors.NotFound(nameof(Project)) : await ProjectDetails.BuildAsync(db, project, cancellationToken);
    }

    public async Task<Result<ProjectDetailDto>> Handle(CreateProjectCommand command, CancellationToken cancellationToken)
    {
        var owner = await CheckOwnerAsync(command.OwnerUserId, cancellationToken);
        if (owner.IsFailure) return owner.Error;
        // Phạm vi: Self chỉ đề xuất do mình chủ trì; Department – chủ trì thuộc đơn vị được giao.
        if (!await access.CanOwnAsync(ProjectPermissions.ProjectCreate, command.OwnerUserId, cancellationToken))
            return CommonErrors.ReferenceNotFound("User", "ownerUserId");
        var code = command.Code.Trim();
        if (await db.Projects.AnyAsync(p => p.Code == code, cancellationToken)) return CommonErrors.DuplicateCode(nameof(Project), code);
        if (command.Plan.Milestones.Any(m => m.MilestoneId is not null)) return Error.Validation("milestones", "Đề xuất mới chỉ có mốc mới (không nêu mã mốc).");

        var plan = command.Plan;
        var project = Project.Create(currentUser.CompanyId, code, command.Name, command.OwnerUserId, plan.StartDate, plan.EndDate);
        db.Projects.Add(project);
        db.ProjectBaselines.Add(ProjectBaseline.CreateDraft(currentUser.CompanyId, project.Id, 1, Content(plan), PlanJson.Write(PlanJson.FromInput(plan.Milestones))));
        await db.SaveChangesAsync(cancellationToken);
        return await ProjectDetails.BuildAsync(db, project, cancellationToken);
    }

    public async Task<Result<ProjectDetailDto>> Handle(UpdateProjectCommand command, CancellationToken cancellationToken)
    {
        var project = await FindAsync(command.Id, ProjectPermissions.ProjectCreate, false, cancellationToken);
        if (project is null) return CommonErrors.NotFound(nameof(Project));
        var version = db.CheckAndTrackVersion(project, command.RowVersion);
        if (version.IsFailure) return version.Error;
        if (!project.IsOpen) return ProjectErrors.ProjectNotOpen;
        if (command.OwnerUserId != project.OwnerUserId)
        {
            if (!project.IsDraft) return ProjectErrors.ProjectNotDraft;
            var owner = await CheckOwnerAsync(command.OwnerUserId, cancellationToken);
            if (owner.IsFailure) return owner.Error;
            if (!await access.CanOwnAsync(ProjectPermissions.ProjectCreate, command.OwnerUserId, cancellationToken))
                return CommonErrors.ReferenceNotFound("User", "ownerUserId");
            db.RecordAccess("Project", project.Id, "Change_Owner", new { from = project.OwnerUserId, to = command.OwnerUserId });
            project.SetOwner(command.OwnerUserId);
        }
        project.Rename(command.Name);
        await db.SaveChangesAsync(cancellationToken);
        return await ProjectDetails.BuildAsync(db, project, cancellationToken);
    }

    public async Task<Result<ProjectDetailDto>> Handle(CancelProjectCommand command, CancellationToken cancellationToken)
    {
        var project = await FindAsync(command.Id, ProjectPermissions.ProjectCreate, false, cancellationToken);
        if (project is null) return CommonErrors.NotFound(nameof(Project));
        var version = db.CheckAndTrackVersion(project, command.RowVersion);
        if (version.IsFailure) return version.Error;
        if (!project.IsDraft) return ProjectErrors.ProjectNotDraft;
        var pending = await db.ProjectBaselines.Where(b => b.ProjectId == project.Id && (b.Status == ProjectBaselineStatus.Draft
                                                                                         || b.Status == ProjectBaselineStatus.Submitted))
            .ToListAsync(cancellationToken);
        if (pending.Any(b => b.Status == ProjectBaselineStatus.Submitted)) return ProjectErrors.BaselinePendingExists; // đang trình: chờ kết quả
        foreach (var baseline in pending) baseline.Cancel();
        project.Cancel();
        await db.SaveChangesAsync(cancellationToken);
        return await ProjectDetails.BuildAsync(db, project, cancellationToken);
    }

    public async Task<Result<BaselineViewDto>> Handle(CreateBaselineChangeCommand command, CancellationToken cancellationToken)
    {
        var project = await FindAsync(command.ProjectId, ProjectPermissions.ProjectManage, false, cancellationToken);
        if (project is null) return CommonErrors.NotFound(nameof(Project));
        if (!project.IsActive) return ProjectErrors.ProjectNotActive;
        if (await db.ProjectBaselines.AnyAsync(b => b.ProjectId == project.Id
                                                    && (b.Status == ProjectBaselineStatus.Draft || b.Status == ProjectBaselineStatus.Submitted),
                cancellationToken))
            return ProjectErrors.BaselinePendingExists;
        var milestones = await CheckMilestonesAsync(project.Id, command.Plan.Milestones, cancellationToken);
        if (milestones.IsFailure) return milestones.Error;

        var next = await db.ProjectBaselines.Where(b => b.ProjectId == project.Id).MaxAsync(b => b.VersionNumber, cancellationToken) + 1;
        var baseline = ProjectBaseline.CreateDraft(currentUser.CompanyId, project.Id, next, Content(command.Plan),
            PlanJson.Write(PlanJson.FromInput(command.Plan.Milestones)));
        db.ProjectBaselines.Add(baseline);
        db.LockForUpdate(project); // hai bản thay đổi lập song song: một bên 409
        await db.SaveChangesAsync(cancellationToken);
        return ProjectDetails.View(baseline);
    }

    public async Task<Result<BaselineViewDto>> Handle(UpdateBaselineCommand command, CancellationToken cancellationToken)
    {
        var project = await FindAsync(command.ProjectId, ProjectPermissions.ProjectCreate, false, cancellationToken);
        var baseline = await db.ProjectBaselines.FirstOrDefaultAsync(b => b.Id == command.BaselineId && b.ProjectId == command.ProjectId, cancellationToken);
        if (project is null || baseline is null) return CommonErrors.NotFound(nameof(ProjectBaseline));
        if (baseline.VersionNumber > 1 && !await access.CanAccessAsync(db, ProjectPermissions.ProjectManage, project.Id, cancellationToken))
            return CommonErrors.NotFound(nameof(ProjectBaseline)); // bản thay đổi của dự án đang thực hiện: quyền quản lý
        var version = db.CheckAndTrackVersion(baseline, command.RowVersion);
        if (version.IsFailure) return version.Error;
        if (!baseline.IsDraft) return ProjectErrors.BaselineNotDraft;
        if (baseline.VersionNumber == 1 && command.Plan.Milestones.Any(m => m.MilestoneId is not null))
            return Error.Validation("milestones", "Đề xuất chỉ có mốc mới (không nêu mã mốc).");
        var milestones = await CheckMilestonesAsync(project.Id, command.Plan.Milestones, cancellationToken);
        if (milestones.IsFailure) return milestones.Error;

        baseline.Set(Content(command.Plan), PlanJson.Write(PlanJson.FromInput(command.Plan.Milestones)));
        if (project.IsDraft) project.SetPlannedDates(command.Plan.StartDate, command.Plan.EndDate); // đề xuất: thời hạn theo bản nháp 1
        await db.SaveChangesAsync(cancellationToken);
        return ProjectDetails.View(baseline);
    }

    public async Task<Result<BaselineViewDto>> Handle(CancelBaselineChangeCommand command, CancellationToken cancellationToken)
    {
        var project = await FindAsync(command.ProjectId, ProjectPermissions.ProjectManage, false, cancellationToken);
        var baseline = await db.ProjectBaselines.FirstOrDefaultAsync(b => b.Id == command.BaselineId && b.ProjectId == command.ProjectId, cancellationToken);
        if (project is null || baseline is null) return CommonErrors.NotFound(nameof(ProjectBaseline));
        var version = db.CheckAndTrackVersion(baseline, command.RowVersion);
        if (version.IsFailure) return version.Error;
        if (baseline.VersionNumber == 1) return ProjectErrors.BaselineOutOfSequence; // đề xuất: hủy cả dự án (CancelProject)
        baseline.Cancel();
        await db.SaveChangesAsync(cancellationToken);
        return ProjectDetails.View(baseline);
    }

    public async Task<Result<IReadOnlyList<BaselineViewDto>>> Handle(ListBaselinesQuery query, CancellationToken cancellationToken)
    {
        if (await FindAsync(query.ProjectId, ProjectPermissions.ProjectRead, true, cancellationToken) is null) return CommonErrors.NotFound(nameof(Project));
        return (await db.ProjectBaselines.AsNoTracking().Where(b => b.ProjectId == query.ProjectId).OrderBy(b => b.VersionNumber).ToListAsync(cancellationToken))
            .Select(ProjectDetails.View).ToList();
    }

    public async Task<Result<BaselineComparisonDto>> Handle(CompareBaselinesQuery query, CancellationToken cancellationToken)
    {
        if (await FindAsync(query.ProjectId, ProjectPermissions.ProjectRead, true, cancellationToken) is null) return CommonErrors.NotFound(nameof(Project));
        var versions = await db.ProjectBaselines.AsNoTracking()
            .Where(b => b.ProjectId == query.ProjectId && (b.VersionNumber == query.FromVersion || b.VersionNumber == query.ToVersion))
            .ToListAsync(cancellationToken);
        var from = versions.FirstOrDefault(b => b.VersionNumber == query.FromVersion);
        var to = versions.FirstOrDefault(b => b.VersionNumber == query.ToVersion);
        if (from is null || to is null) return CommonErrors.NotFound(nameof(ProjectBaseline));
        return BaselineComparer.Compare(from, to);
    }

    public async Task<Result<WorkflowInstanceDto>> Handle(SubmitProjectCommand command, CancellationToken cancellationToken)
    {
        var project = await FindAsync(command.Id, ProjectPermissions.ProjectSubmit, false, cancellationToken);
        if (project is null) return CommonErrors.NotFound(nameof(Project));
        if (!project.IsOpen) return ProjectErrors.ProjectNotOpen;
        var baseline = await db.ProjectBaselines.FirstOrDefaultAsync(b => b.ProjectId == project.Id && b.Status == ProjectBaselineStatus.Draft,
            cancellationToken);
        if (baseline is null) return ProjectErrors.BaselineNoDraft;
        var milestones = await CheckMilestonesAsync(project.Id, PlanJson.Read(baseline.PlanSnapshot).Milestones
            .Select(m => new PlanMilestoneInput(m.MilestoneId, m.Name, m.DueDate)).ToList(), cancellationToken);
        if (milestones.IsFailure) return milestones.Error;

        // B2 (SQ00): quy trình SYS + bản kế hoạch "đã trình" trong cùng một giao dịch – lỗi giữa chừng không để quy trình chạy trên bản còn nháp.
        return await transaction.RunAsync(db, async () =>
        {
            var submitted = await workflow.SubmitAsync(BaselineWorkflow.Type, baseline.Id, cancellationToken);
            if (submitted.IsFailure) return submitted;
            // Chụp hạn công việc lúc trình để so sánh giữa các phiên bản duyệt (FR-PRJ-005).
            var tasks = await db.ProjectTasks.AsNoTracking().Where(t => t.ProjectId == project.Id && t.Status != ProjectTaskStatus.Cancelled)
                .OrderBy(t => t.CreatedAt).Select(t => new PlanTaskDto(t.Id, t.Name, t.DueAt, t.OwnerUserId, t.Status.ToString()))
                .ToListAsync(cancellationToken);
            baseline.Submit(PlanJson.Write(PlanJson.Read(baseline.PlanSnapshot) with { Tasks = tasks }));
            await db.SaveChangesAsync(cancellationToken);
            return submitted;
        }, cancellationToken);
    }

    public async Task<Result<WorkflowInstanceDto>> Handle(SubmitProjectClosureCommand command, CancellationToken cancellationToken)
    {
        var project = await FindAsync(command.Id, ProjectPermissions.ProjectSubmit, false, cancellationToken);
        if (project is null) return CommonErrors.NotFound(nameof(Project));
        var version = project.EnsureVersion(command.RowVersion);
        if (version.IsFailure) return version.Error;
        return await workflow.SubmitAsync(ClosureWorkflow.Type, project.Id, cancellationToken); // điều kiện đóng (FR-PRJ-007, C13) kiểm ở ClosureWorkflow
    }

    private async Task<Project?> FindAsync(Guid id, string permission, bool readOnly, CancellationToken cancellationToken)
    {
        var query = readOnly ? db.Projects.AsNoTracking() : db.Projects;
        var project = await query.FirstOrDefaultAsync(p => p.Id == id, cancellationToken);
        return project is not null && await access.CanAccessAsync(db, permission, project.Id, cancellationToken) ? project : null;
    }

    private async Task<Result> CheckOwnerAsync(Guid ownerUserId, CancellationToken cancellationToken) =>
        (await security.GetActiveUserIdsAsync([ownerUserId], cancellationToken)).Contains(ownerUserId) ? Result.Success() : ProjectErrors.UserNotActive;

    /// <summary>Mốc nêu lại phải thuộc dự án và chưa hủy; mốc đã trình/đã nghiệm thu phải giữ nguyên tên và hạn, không được bỏ.</summary>
    private async Task<Result> CheckMilestonesAsync(Guid projectId, IReadOnlyList<PlanMilestoneInput> inputs, CancellationToken cancellationToken)
    {
        var existing = await db.ProjectMilestones.AsNoTracking().Where(m => m.ProjectId == projectId && m.Status != ProjectMilestoneStatus.Cancelled)
            .ToDictionaryAsync(m => m.Id, cancellationToken);
        foreach (var input in inputs.Where(i => i.MilestoneId is not null))
            if (!existing.ContainsKey(input.MilestoneId!.Value)) return CommonErrors.ReferenceNotFound(nameof(ProjectMilestone), "milestones");
        foreach (var locked in existing.Values.Where(m => !m.IsPlanned))
        {
            var input = inputs.FirstOrDefault(i => i.MilestoneId == locked.Id);
            if (input is null || input.Name.Trim() != locked.Name || input.DueDate != locked.DueDate) return ProjectErrors.MilestoneLocked;
        }
        return Result.Success();
    }

    private static ProjectPlanContent Content(SavePlanRequest plan) =>
        new(plan.Objective, plan.Scope, plan.Deliverables, plan.StartDate, plan.EndDate, plan.BudgetAmount, plan.CurrencyCode, plan.ChangeReason);

    internal static string Format(object? value) => value switch
    {
        null => null!,
        DateOnly d => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        decimal m => m.ToString(CultureInfo.InvariantCulture),
        _ => value.ToString()!,
    };
}

internal static class ProjectDetails
{
    public static BaselineViewDto View(ProjectBaseline baseline) => new(baseline.ToDto(), PlanJson.Read(baseline.PlanSnapshot));

    public static async Task<ProjectDetailDto> BuildAsync(IProjectsDbContext db, Project project, CancellationToken cancellationToken)
    {
        var baselines = await db.ProjectBaselines.AsNoTracking().Where(b => b.ProjectId == project.Id
                                                                           && (b.Status == ProjectBaselineStatus.Approved
                                                                               || b.Status == ProjectBaselineStatus.Draft
                                                                               || b.Status == ProjectBaselineStatus.Submitted))
            .ToListAsync(cancellationToken);
        var current = baselines.FirstOrDefault(b => b.Status == ProjectBaselineStatus.Approved);
        var pending = baselines.FirstOrDefault(b => b.IsPending);
        var milestones = await db.ProjectMilestones.AsNoTracking().Where(m => m.ProjectId == project.Id).OrderBy(m => m.DueDate)
            .Select(ProjectMilestoneMappings.Projection).ToListAsync(cancellationToken);
        return new ProjectDetailDto(project.ToDto(), current is null ? null : View(current), pending is null ? null : View(pending), milestones);
    }
}

/// <summary>FR-PRJ-005: so sánh hai phiên bản kế hoạch – trường nội dung, mốc (theo mã mốc), hạn công việc chụp lúc trình.</summary>
internal static class BaselineComparer
{
    public static BaselineComparisonDto Compare(ProjectBaseline from, ProjectBaseline to)
    {
        var fields = new List<FieldChangeDto>();
        void Field(string name, object? a, object? b)
        {
            var (x, y) = (ProjectHandlers.Format(a), ProjectHandlers.Format(b));
            if (x != y) fields.Add(new FieldChangeDto(name, x, y));
        }
        Field("Objective", from.Objective, to.Objective);
        Field("Scope", from.Scope, to.Scope);
        Field("Deliverables", from.Deliverables, to.Deliverables);
        Field("StartDate", from.StartDate, to.StartDate);
        Field("EndDate", from.EndDate, to.EndDate);
        Field("BudgetAmount", from.BudgetAmount, to.BudgetAmount);
        Field("CurrencyCode", from.CurrencyCode, to.CurrencyCode);

        var a = PlanJson.Read(from.PlanSnapshot);
        var b = PlanJson.Read(to.PlanSnapshot);
        var milestones = new List<MilestoneChangeDto>();
        foreach (var m in b.Milestones)
        {
            var old = m.MilestoneId is null ? null : a.Milestones.FirstOrDefault(x => x.MilestoneId == m.MilestoneId);
            if (old is null) milestones.Add(new MilestoneChangeDto(m.MilestoneId, m.Name, "Added", null, m.DueDate));
            else if (old.DueDate != m.DueDate || old.Name != m.Name) milestones.Add(new MilestoneChangeDto(m.MilestoneId, m.Name, "Changed", old.DueDate, m.DueDate));
        }
        foreach (var m in a.Milestones.Where(m => m.MilestoneId is null || b.Milestones.All(x => x.MilestoneId != m.MilestoneId)))
            milestones.Add(new MilestoneChangeDto(m.MilestoneId, m.Name, "Removed", m.DueDate, null));

        var tasks = new List<TaskChangeDto>();
        foreach (var t in b.Tasks)
        {
            var old = a.Tasks.FirstOrDefault(x => x.TaskId == t.TaskId);
            if (old is null) tasks.Add(new TaskChangeDto(t.TaskId, t.Name, "Added", null, t.DueAt));
            else if (old.DueAt != t.DueAt || old.Status != t.Status) tasks.Add(new TaskChangeDto(t.TaskId, t.Name, "Changed", old.DueAt, t.DueAt));
        }
        foreach (var t in a.Tasks.Where(t => b.Tasks.All(x => x.TaskId != t.TaskId)))
            tasks.Add(new TaskChangeDto(t.TaskId, t.Name, "Removed", t.DueAt, null));
        return new BaselineComparisonDto(from.ProjectId, from.VersionNumber, to.VersionNumber, fields, milestones, tasks);
    }
}
