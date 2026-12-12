using System.Security.Cryptography;
using System.Text;
using Ems.BuildingBlocks.Application.Errors;
using Ems.BuildingBlocks.Application.Persistence;
using Ems.BuildingBlocks.Application.Security;
using Ems.BuildingBlocks.Application.Workflow;
using Ems.Modules.Projects.Contracts;
using Ems.Modules.Projects.Domain;
using Ems.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Ems.Modules.Projects.Application.Plans;

/// <summary>
/// Phiên bản kế hoạch là hồ sơ nguồn quy trình duyệt (Resource_Type = "Project_Baseline", WF10 bước 1 và 4, SQ13). Duyệt → bản trước Superseded (giữ để
/// so sánh), dự án áp thời hạn mới (bản 1: chuyển thực hiện – FR-PRJ-001), mốc được tạo/đổi hạn/bỏ theo kế hoạch. Từ chối/trả/hủy quy trình → về nháp.
/// Phiên bản hồ sơ = mã băm nội dung (<see cref="PlanJson.VersionOf"/>); số tiền = kinh phí dự kiến (điều kiện mức tiền của bước duyệt).
/// </summary>
internal sealed class BaselineWorkflow(IProjectsDbContext db, ICurrentUser currentUser, TimeProvider clock, ILogger<BaselineWorkflow> logger)
    : IWorkflowResourceProvider, IWorkflowOutcomeHandler
{
    public const string Type = "Project_Baseline";

    public string ResourceType => Type;

    public async Task<Result<WorkflowResourceSnapshot>> GetSnapshotAsync(Guid resourceId, CancellationToken cancellationToken = default)
    {
        var baseline = await db.ProjectBaselines.AsNoTracking().FirstOrDefaultAsync(b => b.Id == resourceId, cancellationToken);
        if (baseline is null) return CommonErrors.NotFound(nameof(ProjectBaseline));
        if (!baseline.IsPending) return ProjectErrors.BaselineNotDraft;
        var project = await db.Projects.AsNoTracking().FirstAsync(p => p.Id == baseline.ProjectId, cancellationToken);
        if (!project.IsOpen || baseline.VersionNumber != project.BaselineVersion + 1) return ProjectErrors.BaselineOutOfSequence;
        return new WorkflowResourceSnapshot(PlanJson.VersionOf(baseline), baseline.UpdatedByUserId ?? baseline.CreatedByUserId, baseline.BudgetAmount);
    }

    public async Task ApplyAsync(WorkflowCompletion completion, CancellationToken cancellationToken = default)
    {
        var baseline = await db.ProjectBaselines.FirstOrDefaultAsync(b => b.Id == completion.ResourceId, cancellationToken);
        if (baseline is null || baseline.Status != ProjectBaselineStatus.Submitted) return; // đã xử lý (gọi lại an toàn)
        var project = await db.Projects.FirstAsync(p => p.Id == baseline.ProjectId, cancellationToken);
        if (completion.Outcome != WorkflowOutcome.Approved || PlanJson.VersionOf(baseline) != completion.ResourceVersion)
        {
            if (completion.Outcome == WorkflowOutcome.Approved)
                logger.LogWarning("Kế hoạch {BaselineId} đổi sau khi trình (quy trình {InstanceId}): về nháp.", baseline.Id, completion.InstanceId);
            baseline.BackToDraft();
            await db.SaveChangesAsync(cancellationToken);
            return;
        }

        var plan = PlanJson.Read(baseline.PlanSnapshot);
        var milestones = await db.ProjectMilestones.Where(m => m.ProjectId == project.Id && m.Status != ProjectMilestoneStatus.Cancelled)
            .ToListAsync(cancellationToken);
        // Mốc đã trình/đã nghiệm thu sau thời điểm trình mà kế hoạch đổi hoặc bỏ → không áp được, về nháp để lập lại.
        var conflict = milestones.Where(m => !m.IsPlanned).Any(m =>
            plan.Milestones.FirstOrDefault(x => x.MilestoneId == m.Id) is not { } kept || kept.Name != m.Name || kept.DueDate != m.DueDate);
        if (conflict || !project.IsOpen || baseline.VersionNumber != project.BaselineVersion + 1)
        {
            logger.LogWarning("Kế hoạch {BaselineId} không áp được (mốc đã trình/nghiệm thu bị đổi hoặc dự án đổi trạng thái): về nháp.", baseline.Id);
            baseline.BackToDraft();
            await db.SaveChangesAsync(cancellationToken);
            return;
        }

        var applied = new List<PlanMilestoneDto>();
        foreach (var item in plan.Milestones)
        {
            if (item.MilestoneId is { } id)
            {
                var milestone = milestones.First(m => m.Id == id);
                if (milestone.IsPlanned && (milestone.Name != item.Name || milestone.DueDate != item.DueDate)) milestone.Replan(item.Name, item.DueDate);
                applied.Add(item);
            }
            else
            {
                var created = ProjectMilestone.Create(currentUser.CompanyId, project.Id, item.Name, item.DueDate);
                db.ProjectMilestones.Add(created);
                applied.Add(item with { MilestoneId = created.Id });
            }
        }
        foreach (var dropped in milestones.Where(m => m.IsPlanned && plan.Milestones.All(x => x.MilestoneId != m.Id))) dropped.Cancel();

        var previous = await db.ProjectBaselines.FirstOrDefaultAsync(b => b.ProjectId == project.Id && b.Status == ProjectBaselineStatus.Approved,
            cancellationToken);
        previous?.Supersede();
        baseline.Approve(clock.GetUtcNow(), PlanJson.Write(plan with { Milestones = applied }));
        project.ApplyBaseline(baseline.VersionNumber, baseline.StartDate, baseline.EndDate);
        db.LockForUpdate(project);
        await db.SaveChangesAsync(cancellationToken);
    }
}

/// <summary>
/// Nghiệm thu mốc (Resource_Type = "Project_Milestone", FR-PRJ-007, WF10 bước 5): trình kèm tài liệu bằng chứng và kết luận đề nghị; duyệt → Accepted,
/// từ chối/trả/hủy → Planned. Phiên bản hồ sơ = tài liệu + kết luận.
/// </summary>
internal sealed class MilestoneWorkflow(IProjectsDbContext db, ILogger<MilestoneWorkflow> logger) : IWorkflowResourceProvider, IWorkflowOutcomeHandler
{
    public const string Type = "Project_Milestone";

    public string ResourceType => Type;

    public static string VersionOf(ProjectMilestone milestone) => $"{milestone.DocumentId:N}|{milestone.AcceptanceResult}";

    public async Task<Result<WorkflowResourceSnapshot>> GetSnapshotAsync(Guid resourceId, CancellationToken cancellationToken = default)
    {
        var milestone = await db.ProjectMilestones.AsNoTracking().FirstOrDefaultAsync(m => m.Id == resourceId, cancellationToken);
        if (milestone is null) return CommonErrors.NotFound(nameof(ProjectMilestone));
        if (milestone.Status != ProjectMilestoneStatus.Submitted) return ProjectErrors.MilestoneNotSubmitted;
        return new WorkflowResourceSnapshot(VersionOf(milestone), milestone.UpdatedByUserId ?? milestone.CreatedByUserId, null);
    }

    public async Task ApplyAsync(WorkflowCompletion completion, CancellationToken cancellationToken = default)
    {
        var milestone = await db.ProjectMilestones.FirstOrDefaultAsync(m => m.Id == completion.ResourceId, cancellationToken);
        if (milestone is null || milestone.Status != ProjectMilestoneStatus.Submitted) return; // đã xử lý
        if (completion.Outcome == WorkflowOutcome.Approved && VersionOf(milestone) == completion.ResourceVersion) milestone.Accept();
        else
        {
            if (completion.Outcome == WorkflowOutcome.Approved)
                logger.LogWarning("Mốc {MilestoneId} đổi sau khi trình (quy trình {InstanceId}): về chờ nghiệm thu.", milestone.Id, completion.InstanceId);
            milestone.Return();
        }
        await db.SaveChangesAsync(cancellationToken);
    }
}

/// <summary>
/// Đóng dự án (Resource_Type = "Project", FR-PRJ-007, SQ13 "ghi kết quả và đóng dự án" – chốt 2026-11-12): chỉ khi mọi mốc đã nghiệm thu hoặc đã bỏ theo
/// kế hoạch duyệt, không còn phiên bản kế hoạch hay timesheet chờ duyệt. Hoàn thành công việc không tự đóng (UAT-099). Điều kiện kiểm lại khi áp kết quả.
/// </summary>
internal sealed class ClosureWorkflow(IProjectsDbContext db, Ems.Modules.Risks.Contracts.IRiskModuleApi risks, ILogger<ClosureWorkflow> logger)
    : IWorkflowResourceProvider, IWorkflowOutcomeHandler
{
    public const string Type = "Project";

    public string ResourceType => Type;

    public async Task<Result<WorkflowResourceSnapshot>> GetSnapshotAsync(Guid resourceId, CancellationToken cancellationToken = default)
    {
        var project = await db.Projects.AsNoTracking().FirstOrDefaultAsync(p => p.Id == resourceId, cancellationToken);
        if (project is null) return CommonErrors.NotFound(nameof(Project));
        if (!project.IsActive) return ProjectErrors.ProjectNotActive;
        var version = await ReadyAsync(project, cancellationToken);
        if (version.IsFailure) return version.Error;
        // Người lập = chủ trì (ổn định giữa lúc trình và lúc duyệt; SYS tính lại ảnh chụp khi quyết định). Người trình đã bị SYS chặn tự duyệt
        // qua Created_By của quy trình – chủ trì cũng không tự duyệt đóng dự án của mình.
        return new WorkflowResourceSnapshot(version.Value, project.OwnerUserId, null);
    }

    public async Task ApplyAsync(WorkflowCompletion completion, CancellationToken cancellationToken = default)
    {
        var project = await db.Projects.FirstOrDefaultAsync(p => p.Id == completion.ResourceId, cancellationToken);
        if (project is null || !project.IsActive || completion.Outcome != WorkflowOutcome.Approved) return; // từ chối/trả: dự án tiếp tục thực hiện
        var ready = await ReadyAsync(project, cancellationToken);
        if (ready.IsFailure || ready.Value != completion.ResourceVersion)
        {
            logger.LogWarning("Dự án {ProjectId}: điều kiện đóng đổi sau khi trình (quy trình {InstanceId}) – không đóng.", project.Id, completion.InstanceId);
            return;
        }
        project.Close();
        db.LockForUpdate(project);
        await db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>
    /// Lỗi = chưa đủ điều kiện đóng; ngược lại là mã băm tình trạng mốc (phiên bản hồ sơ trình đóng). C13 (chốt 2026-12-12, AC10 hình thoi "Đủ mốc và
    /// điều kiện kết thúc"): thêm điều kiện không còn công việc đang mở (chưa hoàn thành, chưa hủy) và không còn hành động khắc phục (RSK) gắn công việc
    /// của dự án chưa đóng/chưa hủy – kiểm lúc trình và kiểm lại khi áp kết quả duyệt.
    /// </summary>
    private async Task<Result<string>> ReadyAsync(Project project, CancellationToken cancellationToken)
    {
        var milestones = await db.ProjectMilestones.AsNoTracking().Where(m => m.ProjectId == project.Id).OrderBy(m => m.Id).ToListAsync(cancellationToken);
        if (milestones.Any(m => !m.IsSettled)) return ProjectErrors.CloseConditionsNotMet;
        if (await db.ProjectBaselines.AnyAsync(b => b.ProjectId == project.Id
                                                    && (b.Status == ProjectBaselineStatus.Draft || b.Status == ProjectBaselineStatus.Submitted),
                cancellationToken))
            return ProjectErrors.CloseConditionsNotMet;
        var taskIds = db.ProjectTasks.Where(t => t.ProjectId == project.Id).Select(t => t.Id);
        if (await db.Timesheets.AnyAsync(t => taskIds.Contains(t.ProjectTaskId) && t.Status == TimesheetStatus.Submitted, cancellationToken))
            return ProjectErrors.CloseConditionsNotMet;
        if (await db.ProjectTasks.AnyAsync(t => t.ProjectId == project.Id
                                                && (t.Status == ProjectTaskStatus.Not_Started || t.Status == ProjectTaskStatus.In_Progress), cancellationToken))
            return ProjectErrors.CloseTasksOpen;
        var allTasks = await taskIds.ToListAsync(cancellationToken);
        if (allTasks.Count > 0
            && (await risks.GetProjectRisksAsync(project.Id, allTasks, cancellationToken)).Actions.Any(a => a.Status is not ("Closed" or "Cancelled")))
            return ProjectErrors.CloseActionsOpen;
        var text = $"{project.BaselineVersion}|" + string.Join(";", milestones.Select(m => $"{m.Id:N}:{m.Status}"));
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
    }
}
