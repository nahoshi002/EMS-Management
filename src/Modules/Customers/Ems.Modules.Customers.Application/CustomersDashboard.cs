using Ems.BuildingBlocks.Application.Dashboard;
using Ems.BuildingBlocks.Application.Security;
using Ems.Modules.Customers.Application.Care;
using Ems.Modules.Customers.Domain;
using Ems.SharedKernel.Time;
using Microsoft.EntityFrameworkCore;

namespace Ems.Modules.Customers.Application;

/// <summary>
/// Trang tổng quan – CRM trong phạm vi (như danh sách): việc chăm sóc đến hạn hôm nay + quá hạn, khách hàng mới tháng này, điểm hài lòng 30 ngày (khảo sát qua
/// đường dẫn, phạm vi báo cáo).
/// </summary>
internal sealed class CustomersDashboard(ICustomersDbContext db, IPermissionService permissions, CustomerAccess access, ICurrentUser currentUser, TimeProvider clock)
    : IDashboardContributor
{
    public string Module => "CRM";

    public async Task<IReadOnlyList<DashboardWidgetDto>> GetWidgetsAsync(CancellationToken cancellationToken)
    {
        var widgets = new List<DashboardWidgetDto>();
        var now = clock.GetUtcNow();
        var today = clock.GetLocalToday();
        if (await permissions.HasPermissionAsync(CustomerPermissions.CustomerRead, cancellationToken))
        {
            var ids = (await access.CustomerIdsAsync(db, CustomerPermissions.CustomerRead, cancellationToken))?.ToList();
            var me = currentUser.UserId;
            var endOfToday = EmsTime.StartOfLocalDayUtc(today.AddDays(1));
            var due = await db.CustomerCareTasks.AsNoTracking()
                .Where(t => t.Status == CustomerCareTaskStatus.Open && t.DueAt < endOfToday && (ids == null || ids.Contains(t.CustomerId) || t.OwnerUserId == me))
                .Select(t => t.DueAt).ToListAsync(cancellationToken);
            var overdue = due.Count(d => d < now);
            widgets.Add(new("CRM.Care_Tasks_Due", "Customer", due.Count,
                overdue > 0 ? DashboardSeverity.Danger : DashboardSeverity.When(due.Count), $"/crm/care?Due_Before={today:yyyy-MM-dd}&Mine=false",
                Series: [new("Overdue", overdue), new("Due_Today", due.Count - overdue)]));

            var monthStart = EmsTime.StartOfLocalDayUtc(new DateOnly(today.Year, today.Month, 1));
            var created = await db.Customers.AsNoTracking()
                .CountAsync(c => c.CreatedAt >= monthStart && c.Status != CustomerStatus.Merged && (ids == null || ids.Contains(c.Id)), cancellationToken);
            widgets.Add(new("CRM.New_Customers_Month", "Customer", created, DashboardSeverity.Info, $"/crm/customers?Created_From={today:yyyy-MM}-01"));
        }
        if (await permissions.HasPermissionAsync(CustomerPermissions.ReportRead, cancellationToken))
        {
            var scope = await access.CustomerIdsAsync(db, CustomerPermissions.ReportRead, cancellationToken);
            var customers = scope?.ToList() ?? await db.Customers.AsNoTracking().Select(c => c.Id).ToListAsync(cancellationToken);
            var stats = await SurveyStats.ComputeAsync(db, customers, now.AddDays(-30), now, cancellationToken);
            widgets.Add(new("CRM.Satisfaction_30d", "Customer", stats.AverageScore,
                stats.AverageScore is null ? DashboardSeverity.Info : stats.AverageScore < 3 ? DashboardSeverity.Danger : stats.AverageScore < 4 ? DashboardSeverity.Warning
                    : DashboardSeverity.Ok, "/crm/care-programs", 5, stats.ByScore.Select(s => new DashboardPointDto(s.Key, s.Value)).ToList()));
        }
        return widgets;
    }
}
