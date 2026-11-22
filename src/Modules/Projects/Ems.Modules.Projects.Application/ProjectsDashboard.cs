using Ems.BuildingBlocks.Application.Dashboard;
using Ems.BuildingBlocks.Application.Security;
using Ems.Modules.Projects.Domain;
using Ems.Modules.Security.Contracts;
using Ems.SharedKernel.Time;
using Microsoft.EntityFrameworkCore;

namespace Ems.Modules.Projects.Application;

/// <summary>Trang tổng quan – PRJ trong phạm vi dự án được xem: dự án đang chạy, công việc trễ hạn; giờ công tuần này của tôi.</summary>
internal sealed class ProjectsDashboard(IProjectsDbContext db, IPermissionService permissions, ProjectAccess access, ICurrentUser currentUser,
    ISecurityModuleApi security, TimeProvider clock) : IDashboardContributor
{
    public string Module => "PRJ";

    public async Task<IReadOnlyList<DashboardWidgetDto>> GetWidgetsAsync(CancellationToken cancellationToken)
    {
        var widgets = new List<DashboardWidgetDto>();
        var now = clock.GetUtcNow();
        if (await permissions.HasPermissionAsync(ProjectPermissions.ProjectRead, cancellationToken))
        {
            var ids = (await access.ProjectIdsAsync(db, ProjectPermissions.ProjectRead, cancellationToken))?.ToList();
            var active = await db.Projects.AsNoTracking().CountAsync(p => p.Status == ProjectStatus.Active && (ids == null || ids.Contains(p.Id)), cancellationToken);
            widgets.Add(new("PRJ.Projects_Active", "Project", active, DashboardSeverity.Info, "/prj/projects?Status=Active"));
            var me = currentUser.UserId;
            var late = await db.ProjectTasks.AsNoTracking()
                .CountAsync(t => (t.Status == ProjectTaskStatus.Not_Started || t.Status == ProjectTaskStatus.In_Progress) && t.DueAt != null && t.DueAt < now
                                 && (ids == null || (t.ProjectId != null && ids.Contains(t.ProjectId.Value)) || t.OwnerUserId == me), cancellationToken);
            widgets.Add(new("PRJ.Tasks_Overdue", "Project", late, DashboardSeverity.When(late, DashboardSeverity.Danger), "/prj/projects"));
        }
        if (await permissions.HasPermissionAsync(ProjectPermissions.TimesheetRead, cancellationToken)
            && await security.GetLinkedEmployeeIdAsync(currentUser.UserId, cancellationToken) is { } employee)
        {
            var today = clock.GetLocalToday();
            var monday = today.AddDays(-(((int)today.DayOfWeek + 6) % 7));
            var minutes = await db.Timesheets.AsNoTracking()
                .Where(t => t.EmployeeId == employee && t.WorkDate >= monday && t.WorkDate <= today && t.Status != TimesheetStatus.Cancelled)
                .SumAsync(t => (int?)t.Minutes, cancellationToken) ?? 0;
            widgets.Add(new("PRJ.My_Hours_Week", "Me", Math.Round(minutes / 60m, 1), DashboardSeverity.Info, "/prj/timesheets", Unit: "h"));
        }
        return widgets;
    }
}
