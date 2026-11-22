using Ems.BuildingBlocks.Application;
using Ems.BuildingBlocks.Application.Exports;
using Ems.BuildingBlocks.Application.Imports;
using Ems.BuildingBlocks.Application.Security;
using Ems.BuildingBlocks.Application.Workflow;
using Ems.Modules.TimeAttendance.Application.Attendances;
using Ems.Modules.TimeAttendance.Application.Leaves;
using Ems.Modules.TimeAttendance.Application.Shifts;
using Ems.Modules.TimeAttendance.Contracts;
using Ems.Modules.TimeAttendance.Domain;
using Ems.SharedKernel.Results;
using Ems.SharedKernel.Time;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Ems.Modules.TimeAttendance.Application;

/// <summary>FR-TIME-008: PAY nhận phiên bản kỳ công đang khóa (mã + số phiên bản để chống nạp trùng).</summary>
internal sealed class AttendanceModuleApi(ITimeDbContext db) : IAttendanceModuleApi
{
    public Task<AttendancePeriodInfo?> GetPeriodAsync(Guid periodId, CancellationToken cancellationToken = default) =>
        db.AttendancePeriods.AsNoTracking().Where(p => p.Id == periodId)
            .Select(p => new AttendancePeriodInfo(p.Id, p.Code, p.VersionNumber, p.StartDate, p.EndDate, p.Status.ToString()))
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<LockedAttendancePeriod?> GetLockedPeriodAsync(string periodCode, CancellationToken cancellationToken = default)
    {
        var code = periodCode.Trim();
        var period = await db.AttendancePeriods.AsNoTracking().FirstOrDefaultAsync(p => p.Code == code && p.Status == AttendancePeriodStatus.Locked,
            cancellationToken);
        if (period is null) return null;
        var rows = await db.Attendances.AsNoTracking().Where(a => a.PeriodId == period.Id).OrderBy(a => a.EmployeeId).ThenBy(a => a.WorkDate)
            .ToListAsync(cancellationToken);
        var (from, to) = (EmsTime.StartOfLocalDayUtc(period.StartDate.AddDays(-1)), EmsTime.StartOfLocalDayUtc(period.EndDate.AddDays(2)));
        var leaves = await db.LeaveRequests.AsNoTracking()
            .Where(l => (l.Status == LeaveRequestStatus.Approved || l.Status == LeaveRequestStatus.Cancelled) && l.StartAt < to && l.EndAt > from)
            .ToListAsync(cancellationToken);

        // Ngày Leave: loại của đơn giao với ngày công (giờ Việt Nam). Ưu tiên đơn đã duyệt; đơn bị hủy sau khi khóa kỳ vẫn cho biết loại nghỉ của dòng
        // công đã khóa (dòng giữ nguyên tới khi mở khóa kỳ).
        string? LeaveType(Attendance a) => a.Status != AttendanceStatus.Leave ? null
            : leaves.OrderBy(l => l.Status == LeaveRequestStatus.Approved ? 0 : 1).FirstOrDefault(l => l.EmployeeId == a.EmployeeId && l.StartAt < EmsTime.StartOfLocalDayUtc(a.WorkDate.AddDays(1))
                                         && l.EndAt > EmsTime.StartOfLocalDayUtc(a.WorkDate))?.Type;

        return new LockedAttendancePeriod(period.Id, period.Code, period.VersionNumber, period.StartDate, period.EndDate,
            rows.Select(a => new LockedAttendanceRow(a.EmployeeId, a.WorkDate, a.Status.ToString(), a.WorkedMinutes, a.ApprovedOvertimeMinutes,
                a.RuleVersion, LeaveType(a))).ToList());
    }
}

/// <summary>FR-SYS-006/FR-TIME-008 xuất công theo quyền: cùng phạm vi API-TIME-01; lọc theo kỳ (bắt buộc), nhân viên, trạng thái.</summary>
internal sealed class AttendanceExportHandler(ITimeDbContext db, TimeAccess access) : IExportHandler
{
    public string ExportType => nameof(Attendance);

    public string RequiredPermission => TimePermissions.AttendanceRead;

    public IReadOnlyList<string> Filters { get; } = ["Attendance_Period_ID", "Employee_ID", "Status"];

    public async Task<Result<ExportTable>> ExportAsync(ExportFilters filters, int maxRows, CancellationToken cancellationToken = default)
    {
        var period = filters.Guid("Attendance_Period_ID");
        var employee = filters.Guid("Employee_ID");
        var status = filters.Enum<AttendanceStatus>("Status");
        if (period.IsFailure) return period.Error;
        if (employee.IsFailure) return employee.Error;
        if (status.IsFailure) return status.Error;
        if (period.Value is null)
            return Error.Validation("EXPORT_FILTER_INVALID", "Cần tham số Attendance_Period_ID.",
                new Dictionary<string, string[]> { ["Attendance_Period_ID"] = ["Bắt buộc."] });

        var allowed = await access.EmployeesAsync(TimePermissions.AttendanceRead, cancellationToken);
        var rows = await (from a in db.Attendances.AsNoTracking()
                          join p in db.AttendancePeriods.AsNoTracking() on a.PeriodId equals p.Id
                          where a.PeriodId == period.Value && (allowed == null || allowed.Contains(a.EmployeeId))
                                && (employee.Value == null || a.EmployeeId == employee.Value) && (status.Value == null || a.Status == status.Value)
                          orderby a.EmployeeId, a.WorkDate
                          select new { p.Code, p.VersionNumber, a.EmployeeId, a.WorkDate, a.WorkedMinutes, a.ApprovedOvertimeMinutes, a.RuleVersion, a.Status })
            .Take(maxRows + 1).ToListAsync(cancellationToken);
        return new ExportTable(
            ["Attendance_Period_Code", "Attendance_Period_Version_Number", "Employee_ID", "Attendance_Work_Date", "Attendance_Worked_Minutes",
                "Attendance_Approved_Overtime_Minutes", "Attendance_Rule_Version", "Attendance_Status"],
            rows.Select(r => (IReadOnlyList<string?>)
            [
                r.Code, r.VersionNumber.ToString(), r.EmployeeId.ToString(), ExportFilters.Format(r.WorkDate), r.WorkedMinutes.ToString(),
                r.ApprovedOvertimeMinutes.ToString(), r.RuleVersion, r.Status.ToString(),
            ]).ToList());
    }
}

/// <summary>Hồ sơ TIME làm nguồn liên kết đa loại (SYS Workflow_Instance): xem được khi nhân viên của hồ sơ trong phạm vi quyền đọc tương ứng.</summary>
internal sealed class TimeResourceAccess(string type, string permission, Func<ITimeDbContext, Guid, Task<Guid?>> employeeOf, ITimeDbContext db,
    IPermissionService permissions, TimeAccess access) : IResourceAccessProvider
{
    public string ResourceType => type;

    public async Task<bool> ExistsAsync(Guid resourceId, CancellationToken cancellationToken = default) => await employeeOf(db, resourceId) is not null;

    public async Task<bool> CanReadAsync(Guid resourceId, CancellationToken cancellationToken = default) =>
        await permissions.HasPermissionAsync(permission, cancellationToken)
        && await employeeOf(db, resourceId) is { } employee
        && await access.CanAccessAsync(permission, employee, cancellationToken);
}

public static class DependencyInjection
{
    public static IServiceCollection AddTimeAttendanceApplication(this IServiceCollection services)
    {
        services.AddScoped<Ems.BuildingBlocks.Application.Dashboard.IDashboardContributor, TimeDashboard>();
        services.AddModuleApplication(typeof(DependencyInjection).Assembly);
        services.AddScoped<TimeAccess>();
        services.AddScoped<AttendanceEngine>();
        services.AddScoped<LeavePolicy>();
        services.AddScoped<RawIngestion>();
        services.AddScoped<TimeClocks.TimeClockReceiver>();
        services.AddScoped<TimeClocks.TimeClockPuller>();
        services.AddScoped<Rosters.RosterSupport>();
        services.AddScoped<Rosters.SwapPlanner>();
        services.AddScoped<Rosters.RosterWorkflow>();
        services.AddScoped<IWorkflowResourceProvider>(sp => sp.GetRequiredService<Rosters.RosterWorkflow>());
        services.AddScoped<IWorkflowOutcomeHandler>(sp => sp.GetRequiredService<Rosters.RosterWorkflow>());
        services.AddScoped<Rosters.SwapWorkflow>();
        services.AddScoped<IWorkflowResourceProvider>(sp => sp.GetRequiredService<Rosters.SwapWorkflow>());
        services.AddScoped<IWorkflowOutcomeHandler>(sp => sp.GetRequiredService<Rosters.SwapWorkflow>());
        services.AddScoped<IResourceAccessProvider, Rosters.RosterResourceAccess>();
        services.AddScoped<IResourceAccessProvider, Rosters.SwapResourceAccess>();
        services.AddScoped<TimeClocks.TimeClockMonitor>();
        services.AddScoped<IResourceAccessProvider, TimeClocks.TimeClockResourceAccess>();
        services.AddOptions<TimeOptions>();
        services.AddScoped<IAttendanceModuleApi, AttendanceModuleApi>();
        services.AddScoped<IImportHandler, AttendanceRawImportHandler>();
        services.AddScoped<IExportHandler, AttendanceExportHandler>();

        // Hồ sơ nguồn SYS Workflow: công nhập tay (API-TIME-05), giải trình (FR-TIME-006), đơn nghỉ và hủy đơn đã duyệt (FR-TIME-004).
        services.AddScoped<ManualAttendanceWorkflow>();
        services.AddScoped<AdjustmentWorkflow>();
        services.AddScoped<LeaveWorkflow>();
        services.AddScoped<LeaveCancellationWorkflow>();
        services.AddScoped<IWorkflowResourceProvider>(sp => sp.GetRequiredService<ManualAttendanceWorkflow>());
        services.AddScoped<IWorkflowOutcomeHandler>(sp => sp.GetRequiredService<ManualAttendanceWorkflow>());
        services.AddScoped<IWorkflowResourceProvider>(sp => sp.GetRequiredService<AdjustmentWorkflow>());
        services.AddScoped<IWorkflowOutcomeHandler>(sp => sp.GetRequiredService<AdjustmentWorkflow>());
        services.AddScoped<IWorkflowResourceProvider>(sp => sp.GetRequiredService<LeaveWorkflow>());
        services.AddScoped<IWorkflowOutcomeHandler>(sp => sp.GetRequiredService<LeaveWorkflow>());
        services.AddScoped<IWorkflowResourceProvider>(sp => sp.GetRequiredService<LeaveCancellationWorkflow>());
        services.AddScoped<IWorkflowOutcomeHandler>(sp => sp.GetRequiredService<LeaveCancellationWorkflow>());

        AddAccess(services, ManualAttendanceWorkflow.Type, TimePermissions.AttendanceRead,
            (db, id) => db.Attendances.Where(a => a.Id == id).Select(a => (Guid?)a.EmployeeId).FirstOrDefaultAsync());
        AddAccess(services, AdjustmentWorkflow.Type, TimePermissions.AttendanceRead,
            (db, id) => (from j in db.AttendanceAdjustments join a in db.Attendances on j.AttendanceId equals a.Id where j.Id == id
                         select (Guid?)a.EmployeeId).FirstOrDefaultAsync());
        AddAccess(services, LeaveWorkflow.Type, TimePermissions.LeaveRead,
            (db, id) => db.LeaveRequests.Where(l => l.Id == id).Select(l => (Guid?)l.EmployeeId).FirstOrDefaultAsync());
        AddAccess(services, LeaveCancellationWorkflow.Type, TimePermissions.LeaveRead,
            (db, id) => db.LeaveRequests.Where(l => l.Id == id).Select(l => (Guid?)l.EmployeeId).FirstOrDefaultAsync());
        return services;
    }

    private static void AddAccess(IServiceCollection services, string type, string permission, Func<ITimeDbContext, Guid, Task<Guid?>> employeeOf) =>
        services.AddScoped<IResourceAccessProvider>(sp => new TimeResourceAccess(type, permission, employeeOf, sp.GetRequiredService<ITimeDbContext>(),
            sp.GetRequiredService<IPermissionService>(), sp.GetRequiredService<TimeAccess>()));
}
