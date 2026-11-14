using Ems.BuildingBlocks.Application.Persistence;
using Ems.BuildingBlocks.Application.Security;
using Ems.Modules.HumanResource.Contracts;
using Ems.Modules.Security.Contracts;
using Ems.Modules.TimeAttendance.Domain;
using Ems.SharedKernel.Time;
using Microsoft.EntityFrameworkCore;

namespace Ems.Modules.TimeAttendance.Application;

public interface ITimeDbContext : IUnitOfWork
{
    DbSet<WorkShift> WorkShifts { get; }
    DbSet<ShiftAssignment> ShiftAssignments { get; }
    DbSet<AttendanceRaw> AttendanceRaws { get; }
    DbSet<Attendance> Attendances { get; }
    DbSet<AttendanceAdjustment> AttendanceAdjustments { get; }
    DbSet<LeaveRequest> LeaveRequests { get; }
    DbSet<AttendancePeriod> AttendancePeriods { get; }
    DbSet<TimeClockDevice> TimeClockDevices { get; }
    DbSet<TimeClockBatch> TimeClockBatches { get; }
    DbSet<TimeClockEnrollment> TimeClockEnrollments { get; }
    DbSet<WorkShiftSetting> WorkShiftSettings { get; }
    DbSet<RotationPattern> RotationPatterns { get; }
    DbSet<StaffingRequirement> StaffingRequirements { get; }
    DbSet<Roster> Rosters { get; }
    DbSet<RosterEntry> RosterEntries { get; }
    DbSet<ShiftSwapRequest> ShiftSwapRequests { get; }
}

/// <summary>
/// Mã quyền TIME. Ma trận sổ 06: EMP "Xem; gửi yêu cầu khi phù hợp" (bản thân), MAN "Xem; tạo đề nghị" (đơn vị), HR "Xem tạo sửa trình",
/// APP duyệt theo quy trình, LEAD báo cáo, AUD chỉ xem, ADMIN/PAY/FIN không (PAY nhận công đã khóa qua IAttendanceModuleApi).
/// Mở khóa kỳ là quyền riêng (FR-TIME-007).
/// </summary>
public static class TimePermissions
{
    public const string WorkShiftRead = "TIME.WorkShift.Read";
    public const string WorkShiftManage = "TIME.WorkShift.Manage";
    public const string ShiftAssignmentRead = "TIME.ShiftAssignment.Read";
    public const string ShiftAssignmentManage = "TIME.ShiftAssignment.Manage";
    public const string RawRead = "TIME.AttendanceRaw.Read";

    /// <summary>API-TIME-09 nhận lô lượt chấm công (máy, tệp, ứng dụng).</summary>
    public const string RawImport = "TIME.AttendanceRaw.Import";

    public const string AttendanceRead = "TIME.Attendance.Read";

    /// <summary>API-TIME-02 công nhập tay (vd công tác, không có máy).</summary>
    public const string AttendanceCreate = "TIME.Attendance.Create";

    public const string AttendanceUpdate = "TIME.Attendance.Update";
    public const string AttendanceSubmit = "TIME.Attendance.Submit";
    public const string AttendanceReport = "TIME.Attendance.Report";

    /// <summary>FR-TIME-006 giải trình – nhân viên (bản thân) hoặc quản lý tạo đề nghị.</summary>
    public const string AdjustmentCreate = "TIME.AttendanceAdjustment.Create";

    public const string AdjustmentSubmit = "TIME.AttendanceAdjustment.Submit";
    public const string PeriodRead = "TIME.AttendancePeriod.Read";

    /// <summary>Tạo kỳ, tính công (CL03 Attendance_Recalculate).</summary>
    public const string PeriodManage = "TIME.AttendancePeriod.Manage";

    /// <summary>API-TIME-07 khóa kỳ.</summary>
    public const string PeriodClose = "TIME.AttendancePeriod.Close";

    /// <summary>FR-TIME-007 mở khóa có quyền (tạo phiên bản mới).</summary>
    public const string PeriodUnlock = "TIME.AttendancePeriod.Unlock";

    public const string LeaveRead = "TIME.LeaveRequest.Read";
    public const string LeaveCreate = "TIME.LeaveRequest.Create";
    public const string LeaveSubmit = "TIME.LeaveRequest.Submit";
    public const string LeaveCancel = "TIME.LeaveRequest.Cancel";

    /// <summary>Máy chấm công LAN (chốt 2026-11-14): xem danh mục máy, nhật ký đồng bộ, mã chấm công.</summary>
    public const string TimeClockRead = "TIME.TimeClock.Read";

    /// <summary>Đăng ký/ngừng máy, gán mã chấm công, xử lý lại lô lỗi.</summary>
    public const string TimeClockManage = "TIME.TimeClock.Manage";

    /// <summary>Phân ca bệnh viện (chốt 2026-11-14): xem bảng phân ca, định biên, mẫu xoay ca – phạm vi theo khoa.</summary>
    public const string RosterRead = "TIME.Roster.Read";

    /// <summary>Lập/sửa bảng nháp, xếp tự động, trải mẫu, khai báo định biên, mẫu xoay ca, thuộc tính ca.</summary>
    public const string RosterManage = "TIME.Roster.Manage";

    /// <summary>Trình bảng phân ca qua SYS.</summary>
    public const string RosterSubmit = "TIME.Roster.Submit";

    /// <summary>Nhân viên đề nghị/trả lời đổi ca, nhờ làm thay (ca của chính mình).</summary>
    public const string SwapCreate = "TIME.ShiftSwap.Create";

    /// <summary>Xem đề nghị đổi ca trong phạm vi khoa (quản lý).</summary>
    public const string SwapRead = "TIME.ShiftSwap.Read";
}

internal sealed class TimePermissionProvider : IPermissionDefinitionProvider
{
    public IEnumerable<PermissionDefinition> GetDefinitions() =>
        typeof(TimePermissions).GetFields().Select(f => PermissionDefinition.FromCode((string)f.GetValue(null)!));
}

/// <summary>
/// D10 (chốt 2026-11-11): quy tắc tính công có phiên bản và loại nghỉ có định mức năm, mục cấu hình "Attendance". Giá trị mặc định là giả định
/// (TIME-1: ghép lượt 4 giờ trước/sau ca, ân hạn muộn/sớm 5 phút; Annual 12 ngày/năm; Sick, Unpaid không trừ quỹ) – chỉnh khi quy chế được duyệt.
/// Đổi tham số phải thêm phiên bản mới (Version khác) để công đã tính giữ nguyên kết quả (FR-TIME-003).
/// </summary>
public sealed class TimeOptions
{
    public const string SectionName = "Attendance";

    /// <summary>Không gán sẵn vì binder cấu hình nối thêm vào danh sách có sẵn.</summary>
    public List<RuleSetOptions> RuleSets { get; set; } = [];

    public List<LeaveTypeOptions> LeaveTypes { get; set; } = [];

    /// <summary>Máy chấm công LAN (chốt 2026-11-14).</summary>
    public TimeClocks.TimeClockOptions TimeClock { get; set; } = new();

    /// <summary>Phân ca bệnh viện (chốt 2026-11-14).</summary>
    public Rosters.RosterOptions Rostering { get; set; } = new();

    public IReadOnlyList<AttendanceRuleSet> EffectiveRuleSets => RuleSets.Count > 0
        ? RuleSets.Select(r => new AttendanceRuleSet(r.Version, r.EffectiveFrom, r.MatchBeforeMinutes, r.MatchAfterMinutes, r.LateGraceMinutes,
            r.EarlyGraceMinutes)).ToList()
        : [new AttendanceRuleSet("TIME-1", new DateOnly(2000, 1, 1), 240, 240, 5, 5)];

    public IReadOnlyList<LeaveTypeOptions> EffectiveLeaveTypes => LeaveTypes.Count > 0
        ? LeaveTypes
        : [new() { Code = "Annual", AnnualDays = 12 }, new() { Code = "Sick" }, new() { Code = "Unpaid" }];
}

public sealed class RuleSetOptions
{
    public string Version { get; set; } = string.Empty;
    public DateOnly EffectiveFrom { get; set; }
    public int MatchBeforeMinutes { get; set; } = 240;
    public int MatchAfterMinutes { get; set; } = 240;
    public int LateGraceMinutes { get; set; } = 5;
    public int EarlyGraceMinutes { get; set; } = 5;
}

/// <summary><see cref="AnnualDays"/> null = loại nghỉ không trừ quỹ.</summary>
public sealed class LeaveTypeOptions
{
    public string Code { get; set; } = string.Empty;
    public decimal? AnnualDays { get; set; }
}

/// <summary>
/// Phạm vi dữ liệu công theo nhân viên (FR-IAM-004, ma trận sổ 06): Company – mọi người; Department – nhân viên có phân công chính hôm nay tại
/// đơn vị (chưa gồm đơn vị con); Self – nhân viên gắn với tài khoản; Assigned_Record – Employee_ID được giao. Null = không giới hạn.
/// </summary>
internal sealed class TimeAccess(IPermissionService permissions, ICurrentUser currentUser, ISecurityModuleApi security,
    IHumanResourceModuleApi humanResource, TimeProvider clock)
{
    public async Task<IReadOnlyCollection<Guid>?> EmployeesAsync(string permissionCode, CancellationToken cancellationToken)
    {
        var scopes = await permissions.GetScopesAsync(permissionCode, cancellationToken);
        if (scopes.Any(s => s.ScopeType == ScopeTypes.Company)) return null;

        var ids = scopes.Where(s => s.ScopeType == ScopeTypes.AssignedRecord && s.ScopeId is not null).Select(s => s.ScopeId!.Value).ToHashSet();
        if (scopes.Any(s => s.ScopeType == ScopeTypes.Self) && await security.GetLinkedEmployeeIdAsync(currentUser.UserId, cancellationToken) is { } self)
            ids.Add(self);
        foreach (var department in scopes.Where(s => s.ScopeType == ScopeTypes.Department && s.ScopeId is not null).Select(s => s.ScopeId!.Value).Distinct())
            ids.UnionWith(await humanResource.GetPrimaryEmployeeIdsAsync(department, clock.GetLocalToday(), cancellationToken));
        return ids;
    }

    public async Task<bool> CanAccessAsync(string permissionCode, Guid employeeId, CancellationToken cancellationToken) =>
        await EmployeesAsync(permissionCode, cancellationToken) is not { } ids || ids.Contains(employeeId);
}
