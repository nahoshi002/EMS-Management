using Ems.BuildingBlocks.Application.Dashboard;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Security;
using Ems.Modules.Cases.Application.Reports;
using Ems.Modules.Cases.Domain;
using Ems.SharedKernel.Time;
using Microsoft.EntityFrameworkCore;

namespace Ems.Modules.Cases.Application;

/// <summary>
/// Trang tổng quan – CASE: hồ sơ đang xử lý theo trạng thái (phạm vi danh sách), hồ sơ tôi chủ trì, hồ sơ chưa giải quyết đã quá hạn SLA (báo cáo CASE, hồ sơ
/// tiếp nhận trong 12 tháng – phạm vi báo cáo).
/// </summary>
internal sealed class CasesDashboard(ICasesDbContext db, IPermissionService permissions, CaseAccess access, ISender sender, TimeProvider clock) : IDashboardContributor
{
    private static readonly CaseStatus[] Open = [CaseStatus.Received, CaseStatus.In_Progress, CaseStatus.Waiting_Info, CaseStatus.Pending_Approval];

    public string Module => "CASE";

    public async Task<IReadOnlyList<DashboardWidgetDto>> GetWidgetsAsync(CancellationToken cancellationToken)
    {
        var widgets = new List<DashboardWidgetDto>();
        if (await permissions.HasPermissionAsync(CasePermissions.CaseRead, cancellationToken))
        {
            var visible = (await access.VisibleAsync(db, CasePermissions.CaseRead, cancellationToken)).AsNoTracking().Where(c => Open.Contains(c.Status));
            var byStatus = await visible.GroupBy(c => c.Status).Select(g => new { g.Key, Count = g.Count() }).ToListAsync(cancellationToken);
            widgets.Add(new("CASE.Open", "Customer", byStatus.Sum(x => x.Count), DashboardSeverity.Info, "/case/cases",
                Series: byStatus.OrderBy(x => x.Key).Select(x => new DashboardPointDto(x.Key.ToString(), x.Count)).ToList()));
            var me = access.Me;
            var mine = await visible.CountAsync(c => c.OwnerUserId == me, cancellationToken);
            widgets.Add(new("CASE.My_Open", "Me", mine, DashboardSeverity.When(mine, DashboardSeverity.Info), "/case/cases"));
        }
        if (await permissions.HasPermissionAsync(CasePermissions.ReportRead, cancellationToken))
        {
            var today = clock.GetLocalToday();
            var report = await sender.Send(new GetCaseReportQuery(today.AddYears(-1), today, null), cancellationToken);
            if (report.IsSuccess)
                widgets.Add(new("CASE.Sla_Overdue", "Customer", report.Value.OpenOverdueNow,
                    DashboardSeverity.When(report.Value.OpenOverdueNow, DashboardSeverity.Danger), "/case/report"));
        }
        return widgets;
    }
}
