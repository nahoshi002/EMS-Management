using Ems.BuildingBlocks.Application.Errors;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Paging;
using Ems.BuildingBlocks.Application.Security;
using Ems.Modules.Finance.Contracts;
using Ems.Modules.HumanResource.Contracts;
using Ems.Modules.Inventory.Contracts;
using Ems.Modules.Projects.Contracts;
using Ems.Modules.Projects.Domain;
using Ems.Modules.Purchase.Contracts;
using Ems.SharedKernel.Results;
using Ems.SharedKernel.Time;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace Ems.Modules.Projects.Application.Reports;

// FR-PRJ-006 (chi phí truy về nguồn; không cộng trùng giao dịch đã phân bổ – UAT-098), FR-PRJ-008 (quá hạn, mốc, tải nguồn lực; báo cáo ghi thời điểm cập
// nhật và cơ sở tính phần trăm – UAT-100), API-PRJ-06, SQ13 "đối chiếu chi phí từ nguồn".

[RequirePermission(ProjectPermissions.CostRead)]
public sealed record GetProjectCostQuery(Guid ProjectId) : IQuery<ProjectCostDto>;

/// <summary>Kỳ [From, To] (tính cả ngày To) cho tải nguồn lực; tình trạng tiến độ/quá hạn tại thời điểm lập.</summary>
[RequirePermission(ProjectPermissions.ProjectReport)]
public sealed record GetProjectReportQuery(DateOnly From, DateOnly To, Guid? ProjectId) : IQuery<ProjectProgressReportDto>;

internal sealed class GetProjectReportValidator : AbstractValidator<GetProjectReportQuery>
{
    public GetProjectReportValidator() => RuleFor(x => x.To).GreaterThanOrEqualTo(x => x.From).WithMessage(_ => Texts.T("To phải không trước From."));
}

internal sealed class ProjectReportHandlers(
    IProjectsDbContext db,
    ProjectAccess access,
    IFinanceModuleApi finance,
    IPurchaseModuleApi purchase,
    IInventoryModuleApi inventory,
    IHumanResourceModuleApi humanResource,
    TimeProvider clock) :
    IQueryHandler<GetProjectCostQuery, ProjectCostDto>,
    IQueryHandler<GetProjectReportQuery, ProjectProgressReportDto>
{
    public const string CostBasis =
        "Tổng = thực chi FIN của ngân sách gắn dự án + nhân công (phút timesheet đã duyệt × đơn giá chức danh tại ngày làm việc), theo từng tiền tệ, "
        + "không quy đổi. Cam kết FIN, nhu cầu mua PUR và vật tư INV (số lượng, chưa có giá xuất) trình bày riêng, không cộng vào tổng để tránh đếm trùng.";

    public const string ProgressBasis =
        "Tiến độ dự án = trung bình cộng tiến độ (%) các công việc lá chưa hủy, trọng số bằng nhau; quá hạn tính tại thời điểm lập báo cáo.";

    public async Task<Result<ProjectCostDto>> Handle(GetProjectCostQuery query, CancellationToken cancellationToken)
    {
        var project = await db.Projects.AsNoTracking().FirstOrDefaultAsync(p => p.Id == query.ProjectId, cancellationToken);
        if (project is null || !await access.CanAccessAsync(db, ProjectPermissions.CostRead, project.Id, cancellationToken))
            return CommonErrors.NotFound(nameof(Project));

        var budgets = (await finance.GetProjectBudgetsAsync(project.Id, cancellationToken))
            .Select(b => new ProjectBudgetCostDto(b.BudgetId, b.Code, b.VersionNumber, b.Status, b.CurrencyCode, b.TotalAmount, b.CommittedAmount, b.ActualAmount))
            .ToList();
        var requests = (await purchase.GetProjectPurchaseRequestsAsync(project.Id, cancellationToken))
            .Select(r => new ProjectPurchaseRequestRefDto(r.Id, r.Number, r.Status)).ToList();
        var materials = (await inventory.GetProjectConsumptionAsync(project.Id, cancellationToken))
            .Select(m => new ProjectMaterialDto(m.ItemId, m.ItemCode, m.BaseUnit, m.IssuedQuantity, m.ReturnedQuantity, m.IssuedQuantity - m.ReturnedQuantity))
            .ToList();
        var labor = await LaborAsync(project.Id, cancellationToken);

        // Chỉ ngân sách đã duyệt có thực chi; bản nháp không có giao dịch.
        var totals = budgets.Where(b => b.ActualAmount != 0).Select(b => new CurrencyAmountDto(b.CurrencyCode, b.ActualAmount))
            .Concat(labor.Amounts ?? [])
            .GroupBy(a => a.CurrencyCode).Select(g => new CurrencyAmountDto(g.Key, g.Sum(a => a.Amount))).OrderBy(a => a.CurrencyCode).ToList();
        return new ProjectCostDto(project.Id, project.Code, clock.GetUtcNow(), budgets, requests, materials, labor, totals, CostBasis);
    }

    /// <summary>Nhân công: đơn giá theo chức danh của phân công chính tại ngày làm việc; không có phân công/đơn giá → ghi thiếu, không tính 0.</summary>
    private async Task<ProjectLaborCostDto> LaborAsync(Guid projectId, CancellationToken cancellationToken)
    {
        var taskIds = db.ProjectTasks.Where(t => t.ProjectId == projectId).Select(t => t.Id);
        var approved = await db.Timesheets.AsNoTracking().Where(t => taskIds.Contains(t.ProjectTaskId) && t.Status == TimesheetStatus.Approved)
            .ToListAsync(cancellationToken);
        var rates = await db.ProjectLaborRates.AsNoTracking().ToListAsync(cancellationToken);
        var amounts = new Dictionary<string, decimal>();
        var gaps = new List<LaborGapDto>();
        // Phân công chính theo ngày: nạp một lần cho mọi người trong khoảng ngày của bảng công (trước đây mỗi (người, ngày) một truy vấn).
        var timeline = approved.Count == 0 ? new PlacementTimeline([])
            : await humanResource.GetPrimaryPlacementTimelineAsync(approved.Select(t => t.EmployeeId).Distinct().ToList(),
                approved.Min(t => t.WorkDate), approved.Max(t => t.WorkDate), cancellationToken);
        foreach (var day in approved.GroupBy(t => (t.EmployeeId, t.WorkDate)))
        {
            var minutes = day.Sum(t => t.Minutes);
            var placement = timeline.At(day.Key.EmployeeId, day.Key.WorkDate);
            if (placement is null)
            {
                gaps.Add(new LaborGapDto(day.Key.EmployeeId, day.Key.WorkDate, minutes, "Không có phân công chính tại ngày làm việc"));
                continue;
            }
            var rate = rates.FirstOrDefault(r => r.PositionId == placement.PositionId && r.Covers(day.Key.WorkDate));
            if (rate is null)
            {
                gaps.Add(new LaborGapDto(day.Key.EmployeeId, day.Key.WorkDate, minutes, "Chức danh chưa có đơn giá tại ngày làm việc"));
                continue;
            }
            amounts[rate.CurrencyCode] = amounts.GetValueOrDefault(rate.CurrencyCode) + Math.Round(minutes * rate.HourlyRate / 60m, 2, MidpointRounding.AwayFromZero);
        }
        return new ProjectLaborCostDto(approved.Sum(t => t.Minutes),
            amounts.OrderBy(a => a.Key).Select(a => new CurrencyAmountDto(a.Key, a.Value)).ToList(), gaps.Sum(g => g.Minutes),
            gaps.OrderBy(g => g.WorkDate).ToList());
    }

    public async Task<Result<ProjectProgressReportDto>> Handle(GetProjectReportQuery query, CancellationToken cancellationToken)
    {
        var scope = (await access.ProjectIdsAsync(db, ProjectPermissions.ProjectReport, cancellationToken))?.ToList();
        var projects = await db.Projects.AsNoTracking()
            .WhereIf(scope is not null, p => scope!.Contains(p.Id))
            .WhereIf(query.ProjectId is not null, p => p.Id == query.ProjectId)
            .Where(p => p.Status != ProjectStatus.Cancelled).OrderBy(p => p.Code).ToListAsync(cancellationToken);
        var projectIds = projects.Select(p => (Guid?)p.Id).ToList();
        var ids = projects.Select(p => p.Id).ToList();
        var tasks = await db.ProjectTasks.AsNoTracking().Where(t => projectIds.Contains(t.ProjectId)).ToListAsync(cancellationToken);
        var milestones = await db.ProjectMilestones.AsNoTracking().Where(m => ids.Contains(m.ProjectId)).ToListAsync(cancellationToken);
        var taskIds = tasks.Select(t => t.Id).ToList();
        var updates = await db.ProjectTaskUpdates.AsNoTracking().Where(u => taskIds.Contains(u.ProjectTaskId)).ToListAsync(cancellationToken);
        var now = clock.GetUtcNow();
        var today = clock.GetLocalToday();
        var resolved = updates.Where(u => u.Kind == ProjectTaskUpdateKind.Issue_Resolved).Select(u => u.RelatedUpdateId).ToHashSet();

        var rows = projects.Select(p =>
        {
            var own = tasks.Where(t => t.ProjectId == p.Id).ToList();
            var live = own.Where(t => t.Status != ProjectTaskStatus.Cancelled).ToList();
            var leaves = live.Where(t => live.All(c => c.ParentTaskId != t.Id)).ToList();
            var progress = leaves.Count == 0 ? 0 : Math.Round(leaves.Average(t => t.Progress), 2, MidpointRounding.AwayFromZero);
            var ownMilestones = milestones.Where(m => m.ProjectId == p.Id && m.Status != ProjectMilestoneStatus.Cancelled).ToList();
            var ownTaskIds = own.Select(t => t.Id).ToHashSet();
            var ownUpdates = updates.Where(u => ownTaskIds.Contains(u.ProjectTaskId)).ToList();
            var lastUpdated = new[] { p.UpdatedAt ?? p.CreatedAt }
                .Concat(own.Select(t => t.UpdatedAt ?? t.CreatedAt)).Concat(ownUpdates.Select(u => u.CreatedAt))
                .Concat(ownMilestones.Select(m => m.UpdatedAt ?? m.CreatedAt)).Max();
            return new ProjectProgressRowDto(p.Id, p.Code, p.Name, p.Status.ToString(), p.BaselineVersion, progress,
                live.Count, live.Count(t => t.IsFinished), live.Count(t => !t.IsClosed && t.DueAt < now),
                ownMilestones.Count, ownMilestones.Count(m => m.Status == ProjectMilestoneStatus.Accepted),
                ownMilestones.Count(m => !m.IsSettled && m.DueDate < today),
                ownUpdates.Count(u => u.Kind == ProjectTaskUpdateKind.Issue && !resolved.Contains(u.Id)), lastUpdated);
        }).ToList();

        var timesheets = await db.Timesheets.AsNoTracking()
            .Where(t => taskIds.Contains(t.ProjectTaskId) && t.WorkDate >= query.From && t.WorkDate <= query.To
                        && (t.Status == TimesheetStatus.Approved || t.Status == TimesheetStatus.Submitted))
            .ToListAsync(cancellationToken);
        var projectOfTask = tasks.ToDictionary(t => t.Id, t => t.ProjectId);
        var load = timesheets.GroupBy(t => t.EmployeeId).Select(g => new ResourceLoadRowDto(g.Key,
                g.Where(t => t.Status == TimesheetStatus.Approved).Sum(t => t.Minutes),
                g.Where(t => t.Status == TimesheetStatus.Submitted).Sum(t => t.Minutes),
                g.Select(t => projectOfTask[t.ProjectTaskId]).Distinct().Count()))
            .OrderByDescending(r => r.ApprovedMinutes + r.SubmittedMinutes).ToList();
        return new ProjectProgressReportDto(now, query.From, query.To, ProgressBasis, rows, load);
    }
}
