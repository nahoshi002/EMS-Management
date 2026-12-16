using Ems.BuildingBlocks.Application.Paging;
using System.Globalization;
using Ems.BuildingBlocks.Application;
using Ems.BuildingBlocks.Application.Exports;
using Ems.BuildingBlocks.Application.Imports;
using Ems.BuildingBlocks.Application.Security;
using Ems.BuildingBlocks.Application.Workflow;
using Ems.Modules.TimeAttendance.Application.Attendances;
using Ems.Modules.TimeAttendance.Application.Leaves;
using Ems.Modules.TimeAttendance.Application.MobilePunches;
using Ems.Modules.TimeAttendance.Application.Rosters;
using Ems.Modules.TimeAttendance.Application.Shifts;
using Ems.Modules.TimeAttendance.Application.TimeClocks;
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

    public async Task<IReadOnlyList<Guid>> GetPeriodVersionIdsAsync(string periodCode, CancellationToken cancellationToken = default)
    {
        var code = periodCode.Trim();
        return await db.AttendancePeriods.AsNoTracking().Where(p => p.Code == code).Select(p => p.Id).ToListAsync(cancellationToken);
    }

    public async Task<LockedAttendancePeriod?> GetLockedPeriodAsync(string periodCode, CancellationToken cancellationToken = default)
    {
        var code = periodCode.Trim();
        var period = await db.AttendancePeriods.AsNoTracking().FirstOrDefaultAsync(p => p.Code == code && p.Status == AttendancePeriodStatus.Locked,
            cancellationToken);
        if (period is null) return null;
        var rows = await db.Attendances.AsNoTracking().Where(a => a.PeriodId == period.Id).OrderBy(a => a.EmployeeId).ThenBy(a => a.WorkDate)
            .ToListAsync(cancellationToken);
        var overtimeOnly = (await (from x in db.AttendanceExtraShifts.AsNoTracking()
                                   join a in db.Attendances.AsNoTracking() on x.AttendanceId equals a.Id
                                   where a.PeriodId == period.Id && x.OvertimeOnly
                                   select x.AttendanceId).ToListAsync(cancellationToken)).ToHashSet();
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
            // Ngày chỉ có ca làm thêm (chốt 2026-12-11): trạng thái "Overtime_Only" – lương trả giờ làm thêm, không tính là ngày công hưởng lương.
            rows.Select(a => new LockedAttendanceRow(a.EmployeeId, a.WorkDate,
                overtimeOnly.Contains(a.Id) && !a.IsManual ? LockedAttendanceRow.OvertimeOnlyStatus : a.Status.ToString(), a.WorkedMinutes,
                a.ApprovedOvertimeMinutes, a.RuleVersion, LeaveType(a))).ToList());
    }
}

/// <summary>FR-SYS-006/FR-TIME-008 xuất công theo quyền: cùng phạm vi API-TIME-01; lọc theo kỳ (bắt buộc), nhân viên, trạng thái.</summary>
internal sealed class AttendanceExportHandler(ITimeDbContext db, TimeAccess access) : IExportHandler
{
    public string ExportType => nameof(Attendance);

    public string RequiredPermission => TimePermissions.AttendanceRead;

    public bool SupportsColumnFilters => true;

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
        var columns = db.Attendances.AsNoTracking().ApplyFilters(filters.Columns, Attendances.AttendanceHandlers.Sort);
        if (columns.IsFailure) return columns.Error;
        var rows = await (from a in columns.Value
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
        services.AddScoped<MobilePunches.FacePunchConfig>(); // chấm công khuôn mặt (2026-12-06): đọc cấu hình mỗi lần dùng
        services.AddScoped<AttendanceEngine>();
        services.AddScoped<Shifts.ShiftPlanner>();
        services.AddScoped<Shifts.WorkScheduleGenerator>();
        services.AddScoped<LeavePolicy>();
        services.AddScoped<Ems.Modules.Platform.Contracts.IApproverAbsenceProvider, LeaveAbsenceProvider>();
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
        AddExports(services);
        return services;
    }

    /// <summary>
    /// Xuất danh sách xlsx (quyết định 2026-11-23): gọi lại chính truy vấn danh sách (cùng quyền, phạm vi, bộ lọc như màn hình). Tên bộ lọc = tham số API danh sách.
    /// Bảng công (Attendance) dùng bộ xuất riêng <see cref="AttendanceExportHandler"/>.
    /// </summary>
    private static void AddExports(IServiceCollection services)
    {
        // Tên ca cho cột tham chiếu Work_Shift của mọi tệp xuất: "Mã – Tên".
        services.AddExportNameLookup<ITimeDbContext>(RefKinds.WorkShift, async (db, ids, ct) =>
            await db.WorkShifts.AsNoTracking().Where(s => ids.Contains(s.Id))
                .ToDictionaryAsync(s => s.Id, s => $"{s.Code} – {s.Name}", ct));

        services.AddListExport<WorkShiftDto>("Work_Shift", TimePermissions.WorkShiftRead, ["Search"],
            (f, page) => ListExports.Paged(new ListWorkShiftsQuery(page, f.Text("Search"))),
            ListExports.Col<WorkShiftDto>("Mã", r => r.Code),
            ListExports.Col<WorkShiftDto>("Tên", r => r.Name),
            ListExports.Col<WorkShiftDto>("Giờ vào", r => r.StartTime.ToString("HH:mm", CultureInfo.InvariantCulture)),
            ListExports.Col<WorkShiftDto>("Giờ ra", r => r.EndTime.ToString("HH:mm", CultureInfo.InvariantCulture)),
            ListExports.Col<WorkShiftDto>("Qua đêm", r => r.CrossesMidnight),
            ListExports.Col<WorkShiftDto>("Nghỉ giữa ca (phút)", r => r.BreakMinutes, CellKind.Number));

        services.AddArrayExport<ShiftAssignmentDto>("Shift_Assignment", TimePermissions.ShiftAssignmentRead, ["Employee_ID", "From", "To"],
            f =>
            {
                var employee = f.Guid("Employee_ID");
                if (employee.IsFailure) return employee.Error;
                var from = Required(f.Date("From"), "From");
                if (from.IsFailure) return from.Error;
                var to = Required(f.Date("To"), "To");
                if (to.IsFailure) return to.Error;
                return ListExports.Array(new ListShiftAssignmentsQuery(employee.Value, from.Value, to.Value));
            },
            ListExports.Col<ShiftAssignmentDto>("Ngày công", r => r.WorkDate, CellKind.Date),
            ListExports.Ref<ShiftAssignmentDto>("Nhân viên", r => r.EmployeeId, RefKinds.Employee),
            ListExports.Ref<ShiftAssignmentDto>("Ca", r => r.WorkShiftId, RefKinds.WorkShift),
            ListExports.Col<ShiftAssignmentDto>("Trạng thái", r => StatusLabels.Of(r.Status)));

        services.AddArrayExport<AttendancePeriodDto>("Attendance_Period", TimePermissions.PeriodRead, ["Code"],
            f => ListExports.Array(new ListAttendancePeriodsQuery(f.Text("Code"))),
            ListExports.Col<AttendancePeriodDto>("Mã", r => r.Code),
            ListExports.Col<AttendancePeriodDto>("Phiên bản", r => r.VersionNumber, CellKind.Number),
            ListExports.Col<AttendancePeriodDto>("Từ ngày", r => r.StartDate, CellKind.Date),
            ListExports.Col<AttendancePeriodDto>("Đến ngày", r => r.EndDate, CellKind.Date),
            ListExports.Col<AttendancePeriodDto>("Trạng thái", r => StatusLabels.Of(r.Status)));

        services.AddArrayExport<AttendanceRawDto>("Attendance_Raw", TimePermissions.RawRead, ["Employee_ID", "From", "To"],
            f =>
            {
                var employee = Required(f.Guid("Employee_ID"), "Employee_ID");
                if (employee.IsFailure) return employee.Error;
                var from = Required(Offset(f, "From"), "From");
                if (from.IsFailure) return from.Error;
                var to = Required(Offset(f, "To"), "To");
                if (to.IsFailure) return to.Error;
                return ListExports.Array(new ListAttendanceRawQuery(employee.Value, from.Value, to.Value));
            },
            ListExports.Col<AttendanceRawDto>("Thời điểm", r => r.OccurredAt, CellKind.DateTime),
            ListExports.Col<AttendanceRawDto>("Nguồn", r => r.Source),
            ListExports.Col<AttendanceRawDto>("ID sự kiện", r => r.SourceEventId),
            ListExports.Col<AttendanceRawDto>("Tạo lúc", r => r.CreatedAt, CellKind.DateTime));

        services.AddListExport<LeaveRequestListItemDto>("Leave_Request", TimePermissions.LeaveRead,
            ["Search", "Employee_ID", "Status", "Pending_Approval", "On_Date"],
            (f, page) =>
            {
                var employee = f.Guid("Employee_ID");
                if (employee.IsFailure) return employee.Error;
                var status = f.Enum<LeaveRequestStatus>("Status");
                if (status.IsFailure) return status.Error;
                var pending = Bool(f, "Pending_Approval");
                if (pending.IsFailure) return pending.Error;
                var onDate = f.Date("On_Date");
                if (onDate.IsFailure) return onDate.Error;
                return ListExports.Paged(new ListLeaveRequestsQuery(page, employee.Value, status.Value, pending.Value, f.Text("Search"), onDate.Value));
            },
            ListExports.Ref<LeaveRequestListItemDto>("Nhân viên", r => r.EmployeeId, RefKinds.Employee),
            ListExports.Col<LeaveRequestListItemDto>("Loại nghỉ", r => LeaveTypeNames.Of(r.Type)),
            ListExports.Col<LeaveRequestListItemDto>("Bắt đầu", r => r.StartAt, CellKind.DateTime),
            ListExports.Col<LeaveRequestListItemDto>("Kết thúc", r => r.EndAt, CellKind.DateTime),
            ListExports.Col<LeaveRequestListItemDto>("Lý do", r => r.Reason),
            ListExports.Col<LeaveRequestListItemDto>("Trạng thái", r =>
                StatusLabels.Of(r.PendingApproval && r.Status == "Draft" ? "Pending_Approval" : r.Status)
                + (r.PendingCancellation ? $" · {StatusLabels.Of("Pending_Cancellation")}" : "")));

        services.AddArrayExport<TimeClockDeviceViewDto>("Time_Clock_Device", TimePermissions.TimeClockRead, [],
            _ => ListExports.Array(new ListTimeClockDevicesQuery()),
            ListExports.Col<TimeClockDeviceViewDto>("Số serial (SN)", r => r.Device.SerialNumber),
            ListExports.Col<TimeClockDeviceViewDto>("Tên / vị trí đặt", r => r.Device.Name),
            ListExports.Col<TimeClockDeviceViewDto>("Cách kết nối", r => r.Device.ConnectionMode switch
            {
                "Pull" => $"EMS kết nối qua IP ({r.Device.NetworkAddress}:{r.Device.Port ?? 4370})",
                "Push" => "Máy tự đẩy (ADMS)",
                var m => m,
            }),
            ListExports.Col<TimeClockDeviceViewDto>("Kết nối", r => r.Device.Status != "Active" ? "Ngừng nhận" : r.Online ? "Đang kết nối" : "Mất kết nối"),
            ListExports.Col<TimeClockDeviceViewDto>("Liên lạc gần nhất", r => r.Device.LastSeenAt, CellKind.DateTime),
            ListExports.Col<TimeClockDeviceViewDto>("Tải lượt gần nhất", r => r.Device.ConnectionMode == "Pull" ? r.Device.LastSyncAt : null, CellKind.DateTime),
            ListExports.Col<TimeClockDeviceViewDto>("Lô dữ liệu gần nhất", r => r.LastBatchAt, CellKind.DateTime),
            ListExports.Col<TimeClockDeviceViewDto>("Lô có lỗi", r => r.ErrorBatches, CellKind.Number));

        services.AddArrayExport<TimeClockEnrollmentViewDto>("Time_Clock_Enrollment", TimePermissions.TimeClockRead, ["Employee_ID"],
            f =>
            {
                var employee = f.Guid("Employee_ID");
                if (employee.IsFailure) return employee.Error;
                return ListExports.Array(new ListTimeClockEnrollmentsQuery(employee.Value));
            },
            ListExports.Col<TimeClockEnrollmentViewDto>("Mã chấm công (PIN)", r => r.Enrollment.PIN),
            ListExports.Col<TimeClockEnrollmentViewDto>("Nhân viên", r => $"{r.EmployeeCode} – {r.EmployeeName}"),
            ListExports.Col<TimeClockEnrollmentViewDto>("Trạng thái", r => r.Enrollment.Status switch
            {
                "Active" => "Đang dùng",
                "Revoked" => "Đã thu hồi",
                var s => s,
            }));

        services.AddArrayExport<AttendanceGeofenceDto>("Attendance_Geofence", TimePermissions.GeofenceRead, ["Include_Inactive"],
            f =>
            {
                var inactive = Bool(f, "Include_Inactive");
                if (inactive.IsFailure) return inactive.Error;
                return ListExports.Array(new ListGeofencesQuery(inactive.Value == true));
            },
            ListExports.Col<AttendanceGeofenceDto>("Mã vùng", r => r.Code),
            ListExports.Col<AttendanceGeofenceDto>("Tên vùng", r => r.Name),
            ListExports.Col<AttendanceGeofenceDto>("Vĩ độ", r => r.Latitude, CellKind.Number),
            ListExports.Col<AttendanceGeofenceDto>("Kinh độ", r => r.Longitude, CellKind.Number),
            ListExports.Col<AttendanceGeofenceDto>("Bán kính (m)", r => r.RadiusMeters, CellKind.Number),
            ListExports.Col<AttendanceGeofenceDto>("Trạng thái", r => r.Status switch
            {
                "Active" => "Đang dùng",
                "Inactive" => "Đã ngừng",
                var s => s,
            }));

        services.AddArrayExport<MobilePunchViewDto>("Mobile_Punch", TimePermissions.MobilePunchReview, ["Pending_Only", "From", "To", "Employee_ID"],
            f =>
            {
                var pending = Bool(f, "Pending_Only");
                if (pending.IsFailure) return pending.Error;
                var from = f.Date("From");
                if (from.IsFailure) return from.Error;
                var to = f.Date("To");
                if (to.IsFailure) return to.Error;
                var employee = f.Guid("Employee_ID");
                if (employee.IsFailure) return employee.Error;
                return ListExports.Array(new ListMobilePunchesQuery(pending.Value == true, from.Value, to.Value, employee.Value));
            },
            ListExports.Col<MobilePunchViewDto>("Thời điểm", r => r.Punch.OccurredAt, CellKind.DateTime),
            ListExports.Col<MobilePunchViewDto>("Nhân viên", r => $"{r.EmployeeCode} – {r.EmployeeName}"),
            ListExports.Col<MobilePunchViewDto>("Vùng gần nhất", r => r.GeofenceName),
            ListExports.Col<MobilePunchViewDto>("Khoảng cách (m)", r => r.Punch.DistanceMeters, CellKind.Number),
            ListExports.Col<MobilePunchViewDto>("Độ chính xác GPS (m)", r => r.Punch.AccuracyMeters, CellKind.Number),
            ListExports.Col<MobilePunchViewDto>("Lý do cần duyệt", r => r.Punch.ReviewReason switch
            {
                "Outside_Zone" => "Ngoài vùng",
                "Mocked_Location" => "Vị trí giả lập",
                "No_Location" => "Không có vị trí",
                "No_Zone" => "Chưa khai báo vùng",
                var s => s,
            }),
            ListExports.Col<MobilePunchViewDto>("Trạng thái", r => r.Punch.Status switch
            {
                "Accepted" => "Đã nhận",
                "Pending_Review" => "Chờ duyệt",
                "Rejected" => "Đã loại",
                var s => s,
            }),
            ListExports.Col<MobilePunchViewDto>("Điện thoại", r => r.Punch.DeviceInfo),
            ListExports.Col<MobilePunchViewDto>("Người duyệt / ghi chú", r => r.Punch.ReviewNote));

        services.AddArrayExport<RosterDto>("Roster", TimePermissions.RosterRead, ["Department_ID", "From", "To"],
            f =>
            {
                var department = f.Guid("Department_ID");
                if (department.IsFailure) return department.Error;
                var from = f.Date("From");
                if (from.IsFailure) return from.Error;
                var to = f.Date("To");
                if (to.IsFailure) return to.Error;
                return ListExports.Array(new ListRostersQuery(department.Value, from.Value, to.Value));
            },
            ListExports.Ref<RosterDto>("Khoa / phòng", r => r.DepartmentId, RefKinds.Department),
            ListExports.Col<RosterDto>("Từ ngày", r => r.StartDate, CellKind.Date),
            ListExports.Col<RosterDto>("Đến ngày", r => r.EndDate, CellKind.Date),
            ListExports.Col<RosterDto>("Phiên bản", r => r.VersionNumber, CellKind.Number),
            ListExports.Col<RosterDto>("Trạng thái", r => StatusLabels.Of(r.Status)),
            ListExports.Col<RosterDto>("Ghi chú", r => r.Note));

        services.AddArrayExport<ShiftSwapViewDto>("Shift_Swap_Request", TimePermissions.SwapRead, ["Status"],
            f =>
            {
                var status = f.Enum<ShiftSwapRequestStatus>("Status");
                if (status.IsFailure) return status.Error;
                return ListExports.Array(new ListSwapsQuery(status.Value));
            },
            ListExports.Col<ShiftSwapViewDto>("Hình thức", r => r.Request.Type switch
            {
                "Swap" => "Đổi ca",
                "Cover" => "Nhờ làm thay",
                var s => s,
            }),
            ListExports.Col<ShiftSwapViewDto>("Người đề nghị", r => $"{r.RequesterName} ({SwapShift(r.RequesterShift)})"),
            ListExports.Col<ShiftSwapViewDto>("Đồng nghiệp", r => r.CounterpartShift is null ? r.CounterpartName : $"{r.CounterpartName} ({SwapShift(r.CounterpartShift)})"),
            ListExports.Col<ShiftSwapViewDto>("Lý do", r => r.Request.Reason),
            ListExports.Col<ShiftSwapViewDto>("Trạng thái", r => StatusLabels.Of(r.Request.Status)));
    }

    private static string SwapShift(SwapShiftInfoDto? x) =>
        x is null ? "" : $"{x.WorkDate.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)} · {x.ShiftCode}";

    private static Result<T> Required<T>(Result<T?> value, string name) where T : struct =>
        value.IsFailure ? value.Error
        : value.Value is { } v ? Result.Success(v)
        : Error.Validation("EXPORT_FILTER_INVALID", Texts.F("Cần tham số {0}.", name), new Dictionary<string, string[]> { [name] = ["Bắt buộc."] });

    private static Result<bool?> Bool(ExportFilters f, string name) =>
        f.Text(name) is not { } s ? Result.Success<bool?>(null)
        : bool.TryParse(s, out var b) ? Result.Success<bool?>(b)
        : Error.Validation("EXPORT_FILTER_INVALID", Texts.F("Tham số {0} phải là true hoặc false.", name), new Dictionary<string, string[]> { [name] = ["true/false."] });

    private static Result<DateTimeOffset?> Offset(ExportFilters f, string name) =>
        f.Text(name) is not { } s ? Result.Success<DateTimeOffset?>(null)
        : DateTimeOffset.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? Result.Success<DateTimeOffset?>(d)
        : Error.Validation("EXPORT_FILTER_INVALID", Texts.F("Tham số {0} phải là thời điểm ISO 8601.", name), new Dictionary<string, string[]> { [name] = ["ISO 8601."] });

    private static void AddAccess(IServiceCollection services, string type, string permission, Func<ITimeDbContext, Guid, Task<Guid?>> employeeOf) =>
        services.AddScoped<IResourceAccessProvider>(sp => new TimeResourceAccess(type, permission, employeeOf, sp.GetRequiredService<ITimeDbContext>(),
            sp.GetRequiredService<IPermissionService>(), sp.GetRequiredService<TimeAccess>()));
}
