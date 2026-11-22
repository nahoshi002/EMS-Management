using Ems.BuildingBlocks.Application.Dashboard;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Security;
using Ems.Modules.Security.Contracts;
using Ems.Modules.TimeAttendance.Application.Rosters;
using Ems.Modules.TimeAttendance.Application.TimeClocks;
using Ems.Modules.TimeAttendance.Domain;
using Ems.SharedKernel.Time;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Ems.Modules.TimeAttendance.Application;

/// <summary>
/// Trang tổng quan – TIME. Của tôi: ca 7 ngày tới, công tháng này, yêu cầu đổi ca chờ tôi đồng ý. Trong phạm vi quyền (khoa/công ty): chấm công hôm nay, nghỉ
/// phép hôm nay, ô thiếu định biên 7 ngày tới (tính như màn hình bảng phân ca), bảng phân ca tháng sau theo trạng thái, đổi ca chờ duyệt, máy chấm công mất
/// kết nối, kỳ công đang mở. Ô "trong phạm vi" chỉ hiện khi phạm vi rộng hơn chính mình (tránh trùng với ô "của tôi").
/// </summary>
internal sealed class TimeDashboard(ITimeDbContext db, IPermissionService permissions, ICurrentUser currentUser, ISecurityModuleApi security, TimeAccess access,
    RosterSupport rosters, ISender sender, IOptions<TimeOptions> options, TimeProvider clock) : IDashboardContributor
{
    public string Module => "TIME";

    public async Task<IReadOnlyList<DashboardWidgetDto>> GetWidgetsAsync(CancellationToken cancellationToken)
    {
        var widgets = new List<DashboardWidgetDto>();
        var today = clock.GetLocalToday();
        var week = today.AddDays(6);
        var monthStart = new DateOnly(today.Year, today.Month, 1);
        var me = await security.GetLinkedEmployeeIdAsync(currentUser.UserId, cancellationToken);
        bool Wider(IReadOnlyCollection<Guid>? scope) => scope is null || scope.Any(id => id != me);

        if (await permissions.HasPermissionAsync(TimePermissions.ShiftAssignmentRead, cancellationToken) && me is { } self)
        {
            var shifts = await db.ShiftAssignments.AsNoTracking()
                .CountAsync(s => s.EmployeeId == self && s.Status == ShiftAssignmentStatus.Planned && s.WorkDate >= today && s.WorkDate <= week, cancellationToken);
            widgets.Add(new("TIME.My_Shifts_Week", "Me", shifts, DashboardSeverity.Info, "/time/schedule"));
        }

        if (await permissions.HasPermissionAsync(TimePermissions.AttendanceRead, cancellationToken))
        {
            if (me is { } myId)
            {
                var mine = await db.Attendances.AsNoTracking().Where(a => a.EmployeeId == myId && a.WorkDate >= monthStart && a.WorkDate <= today)
                    .GroupBy(a => a.Status).Select(g => new { g.Key, Count = g.Count() }).ToListAsync(cancellationToken);
                var worked = mine.Where(x => x.Key is AttendanceStatus.Present or AttendanceStatus.Late_Or_Early).Sum(x => x.Count);
                widgets.Add(new("TIME.My_Attendance_Month", "Me", worked, DashboardSeverity.Info,
                    $"/time/attendance?From={monthStart:yyyy-MM-dd}&To={today:yyyy-MM-dd}&Employee_ID={myId}",
                    Series: mine.OrderBy(x => x.Key).Select(x => new DashboardPointDto(x.Key.ToString(), x.Count)).ToList()));
            }
            var scope = await access.EmployeesAsync(TimePermissions.AttendanceRead, cancellationToken);
            if (Wider(scope))
            {
                var todayRows = await db.Attendances.AsNoTracking().Where(a => a.WorkDate == today && (scope == null || scope.Contains(a.EmployeeId)))
                    .GroupBy(a => a.Status).Select(g => new { g.Key, Count = g.Count() }).ToListAsync(cancellationToken);
                var present = todayRows.Where(x => x.Key is AttendanceStatus.Present or AttendanceStatus.Late_Or_Early).Sum(x => x.Count);
                widgets.Add(new("TIME.Today_Attendance", "Workforce", present, DashboardSeverity.Info, $"/time/attendance?From={today:yyyy-MM-dd}&To={today:yyyy-MM-dd}", todayRows.Sum(x => x.Count),
                    todayRows.OrderBy(x => x.Key).Select(x => new DashboardPointDto(x.Key.ToString(), x.Count)).ToList()));
            }
        }

        if (await permissions.HasPermissionAsync(TimePermissions.LeaveRead, cancellationToken))
        {
            var scope = await access.EmployeesAsync(TimePermissions.LeaveRead, cancellationToken);
            if (Wider(scope))
            {
                var start = EmsTime.StartOfLocalDayUtc(today);
                var end = EmsTime.StartOfLocalDayUtc(today.AddDays(1));
                var onLeave = await db.LeaveRequests.AsNoTracking()
                    .Where(l => l.Status == LeaveRequestStatus.Approved && l.StartAt < end && l.EndAt > start && (scope == null || scope.Contains(l.EmployeeId)))
                    .Select(l => l.EmployeeId).Distinct().CountAsync(cancellationToken);
                widgets.Add(new("TIME.Leave_Today", "Workforce", onLeave, DashboardSeverity.Info, $"/time/leaves?On_Date={today:yyyy-MM-dd}"));
            }
        }

        if (await permissions.HasPermissionAsync(TimePermissions.SwapCreate, cancellationToken) && me is { } counterpart)
        {
            var toAnswer = await db.ShiftSwapRequests.AsNoTracking()
                .CountAsync(s => s.Status == ShiftSwapRequestStatus.Pending_Counterpart && s.CounterpartEmployeeId == counterpart, cancellationToken);
            widgets.Add(new("TIME.My_Swaps_To_Answer", "Me", toAnswer, DashboardSeverity.When(toAnswer), "/time/swaps"));
        }

        if (await permissions.HasPermissionAsync(TimePermissions.RosterRead, cancellationToken))
        {
            var departments = await rosters.DepartmentsAsync(TimePermissions.RosterRead, cancellationToken);
            var inScope = db.Rosters.AsNoTracking().Where(r => departments == null || departments.Contains(r.DepartmentId));
            // Thiếu định biên 7 ngày tới: dùng đúng phép tính của màn hình bảng phân ca (GetRosterQuery) cho các bảng đang hiệu lực.
            var current = await inScope.Where(r => r.StartDate <= week && r.EndDate >= today
                                                   && (r.Status == RosterStatus.Draft || r.Status == RosterStatus.Pending_Approval || r.Status == RosterStatus.Published))
                .Select(r => r.Id).ToListAsync(cancellationToken);
            var shortSlots = 0;
            foreach (var id in current)
            {
                var view = await sender.Send(new GetRosterQuery(id), cancellationToken);
                if (view.IsSuccess) shortSlots += view.Value.Shortages.Count(s => s.Date >= today && s.Date <= week && s.Assigned < s.Required);
            }
            widgets.Add(new("TIME.Understaffed_Week", "Workforce", shortSlots, DashboardSeverity.When(shortSlots, DashboardSeverity.Danger), "/time/rosters"));

            var nextStart = monthStart.AddMonths(1);
            var nextEnd = nextStart.AddMonths(1).AddDays(-1);
            var next = await inScope.Where(r => r.StartDate <= nextEnd && r.EndDate >= nextStart && r.Status != RosterStatus.Cancelled && r.Status != RosterStatus.Superseded)
                .GroupBy(r => r.Status).Select(g => new { g.Key, Count = g.Count() }).ToListAsync(cancellationToken);
            var published = next.Where(x => x.Key == RosterStatus.Published).Sum(x => x.Count);
            widgets.Add(new("TIME.Rosters_Next_Month", "Workforce", published, DashboardSeverity.Info, "/time/rosters", next.Sum(x => x.Count),
                next.OrderBy(x => x.Key).Select(x => new DashboardPointDto(x.Key.ToString(), x.Count)).ToList()));
        }

        if (await permissions.HasPermissionAsync(TimePermissions.SwapRead, cancellationToken))
        {
            var swaps = await sender.Send(new ListSwapsQuery(ShiftSwapRequestStatus.Pending_Approval), cancellationToken);
            if (swaps.IsSuccess)
                widgets.Add(new("TIME.Swaps_Pending_Approval", "Workforce", swaps.Value.Count, DashboardSeverity.When(swaps.Value.Count, DashboardSeverity.Info), "/time/swaps"));
        }

        if (await permissions.HasPermissionAsync(TimePermissions.TimeClockRead, cancellationToken))
        {
            var now = clock.GetUtcNow();
            var devices = await db.TimeClockDevices.AsNoTracking().Where(d => d.Status == TimeClockDeviceStatus.Active).ToListAsync(cancellationToken);
            var offline = devices.Count(d => !TimeClockStatus.IsOnline(d, now, options.Value.TimeClock));
            widgets.Add(new("TIME.Clocks_Offline", "System", offline, DashboardSeverity.When(offline, DashboardSeverity.Danger), "/time/clocks", devices.Count));
        }

        // App di động (KT-05): lượt chấm điện thoại ngoài vùng/vị trí giả chờ duyệt trong phạm vi.
        if (await permissions.HasPermissionAsync(TimePermissions.MobilePunchReview, cancellationToken))
        {
            var scope = await access.EmployeesAsync(TimePermissions.MobilePunchReview, cancellationToken);
            var pending = await db.MobilePunches.AsNoTracking()
                .CountAsync(p => p.Status == MobilePunchStatus.Pending_Review && (scope == null || scope.Contains(p.EmployeeId)) && p.EmployeeId != me, cancellationToken);
            widgets.Add(new("TIME.Mobile_Punches_Pending", "Workforce", pending, DashboardSeverity.When(pending), "/time/mobile-punches"));
        }

        if (await permissions.HasPermissionAsync(TimePermissions.PeriodRead, cancellationToken))
        {
            var open = await db.AttendancePeriods.AsNoTracking().CountAsync(p => p.Status == AttendancePeriodStatus.Open, cancellationToken);
            widgets.Add(new("TIME.Periods_Open", "Payroll", open, DashboardSeverity.Info, "/time/periods"));
        }
        return widgets;
    }
}
