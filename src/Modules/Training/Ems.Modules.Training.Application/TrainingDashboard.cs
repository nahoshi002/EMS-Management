using Ems.BuildingBlocks.Application.Dashboard;
using Ems.BuildingBlocks.Application.Security;
using Ems.Modules.Training.Domain;
using Microsoft.EntityFrameworkCore;

namespace Ems.Modules.Training.Application;

/// <summary>Trang tổng quan – TRN (danh sách TRN không chia phạm vi): khóa sắp khai giảng 30 ngày, nhu cầu đào tạo đang mở, cam kết theo trạng thái.</summary>
internal sealed class TrainingDashboard(ITrainingDbContext db, IPermissionService permissions, TimeProvider clock) : IDashboardContributor
{
    public string Module => "TRN";

    public async Task<IReadOnlyList<DashboardWidgetDto>> GetWidgetsAsync(CancellationToken cancellationToken)
    {
        var widgets = new List<DashboardWidgetDto>();
        var now = clock.GetUtcNow();
        if (await permissions.HasPermissionAsync(TrainingPermissions.CourseRead, cancellationToken))
        {
            var soon = now.AddDays(30);
            var upcoming = await db.TrainingCourses.AsNoTracking()
                .CountAsync(c => c.Status == TrainingCourseStatus.Approved && c.StartAt >= now && c.StartAt <= soon, cancellationToken);
            widgets.Add(new("TRN.Courses_Upcoming", "Training", upcoming, DashboardSeverity.Info, "/trn/courses?Starting_Within_Days=30"));
        }
        if (await permissions.HasPermissionAsync(TrainingPermissions.NeedRead, cancellationToken))
        {
            var open = await db.TrainingNeeds.AsNoTracking().CountAsync(n => n.Status == TrainingNeedStatus.Open, cancellationToken);
            widgets.Add(new("TRN.Needs_Open", "Training", open, DashboardSeverity.When(open, DashboardSeverity.Info), "/trn/needs?Status=Open"));
        }
        if (await permissions.HasPermissionAsync(TrainingPermissions.CommitmentRead, cancellationToken))
        {
            var rows = await db.TrainingCommitments.AsNoTracking().Where(c => c.Status != TrainingCommitmentStatus.Draft)
                .GroupBy(c => c.Status).Select(g => new { g.Key, Count = g.Count() }).ToListAsync(cancellationToken);
            var breached = rows.Where(x => x.Key == TrainingCommitmentStatus.Breached).Sum(x => x.Count);
            widgets.Add(new("TRN.Commitments", "Training", rows.Where(x => x.Key == TrainingCommitmentStatus.Active).Sum(x => x.Count),
                DashboardSeverity.When(breached, DashboardSeverity.Warning), "/trn/commitments?Status=Active",
                Series: rows.OrderBy(x => x.Key).Select(x => new DashboardPointDto(x.Key.ToString(), x.Count)).ToList()));
        }
        return widgets;
    }
}
