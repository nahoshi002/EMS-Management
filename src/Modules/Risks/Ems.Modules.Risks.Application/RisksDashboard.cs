using Ems.BuildingBlocks.Application.Dashboard;
using Ems.Modules.Risks.Domain;
using Ems.SharedKernel.Time;
using Microsoft.EntityFrameworkCore;

namespace Ems.Modules.Risks.Application;

/// <summary>
/// Trang tổng quan – RSK trong phạm vi (như danh sách): rủi ro đến hạn xem lại (cùng điều kiện bộ lọc "Đến hạn xem lại"), hành động khắc phục quá hạn, sự cố
/// tháng này theo trạng thái.
/// </summary>
internal sealed class RisksDashboard(IRisksDbContext db, RiskAccess access) : IDashboardContributor
{
    public string Module => "RSK";

    public async Task<IReadOnlyList<DashboardWidgetDto>> GetWidgetsAsync(CancellationToken cancellationToken)
    {
        var widgets = new List<DashboardWidgetDto>();
        var today = access.Today;
        if (await access.HasAsync(RiskPermissions.RiskRead, cancellationToken))
        {
            var due = db.RiskReviews.Where(r => (r.Status == RiskReviewStatus.Approved || r.Status == RiskReviewStatus.Recorded) && r.NextReviewDate != null)
                .GroupBy(r => r.RiskId).Select(g => new { RiskId = g.Key, Date = g.OrderByDescending(r => r.CreatedAt).Select(r => r.NextReviewDate).First() })
                .Where(x => x.Date <= today).Select(x => x.RiskId);
            var reviewDue = await (await access.RisksAsync(db, RiskPermissions.RiskRead, cancellationToken)).AsNoTracking()
                .CountAsync(r => r.Status == RiskStatus.Monitoring && due.Contains(r.Id), cancellationToken);
            widgets.Add(new("RSK.Risks_Review_Due", "Risk", reviewDue, DashboardSeverity.When(reviewDue), "/rsk/risks?ReviewDue=true"));
        }
        if (await access.HasAsync(RiskPermissions.ActionRead, cancellationToken))
        {
            var overdue = await (await access.ActionsAsync(db, RiskPermissions.ActionRead, cancellationToken)).AsNoTracking()
                .CountAsync(a => (a.Status == CorrectiveActionStatus.Open || a.Status == CorrectiveActionStatus.In_Progress) && a.DueDate < today, cancellationToken);
            widgets.Add(new("RSK.Actions_Overdue", "Risk", overdue, DashboardSeverity.When(overdue, DashboardSeverity.Danger), "/rsk/actions?Overdue=true"));
        }
        if (await access.HasAsync(RiskPermissions.IncidentRead, cancellationToken))
        {
            var monthStart = EmsTime.StartOfLocalDayUtc(new DateOnly(today.Year, today.Month, 1));
            var incidents = await (await access.IncidentsAsync(db, RiskPermissions.IncidentRead, cancellationToken)).AsNoTracking()
                .Where(i => i.OccurredAt >= monthStart && i.Status != IncidentStatus.Cancelled)
                .GroupBy(i => i.Status).Select(g => new { g.Key, Count = g.Count() }).ToListAsync(cancellationToken);
            widgets.Add(new("RSK.Incidents_Month", "Risk", incidents.Sum(x => x.Count), DashboardSeverity.Info, $"/rsk/incidents?Occurred_From={today:yyyy-MM}-01",
                Series: incidents.OrderBy(x => x.Key).Select(x => new DashboardPointDto(x.Key.ToString(), x.Count)).ToList()));
        }
        return widgets;
    }
}
