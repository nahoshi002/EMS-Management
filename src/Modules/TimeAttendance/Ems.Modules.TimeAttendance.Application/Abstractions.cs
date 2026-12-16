using Ems.BuildingBlocks.Application.Persistence;
using Ems.BuildingBlocks.Application.Security;
using Ems.Modules.HumanResource.Contracts;
using Ems.Modules.Security.Contracts;
using Ems.Modules.TimeAttendance.Domain;
using Ems.SharedKernel.Results;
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
    DbSet<AttendanceGeofence> AttendanceGeofences { get; }
    DbSet<MobilePunch> MobilePunches { get; }
    DbSet<EmployeeFaceProfile> EmployeeFaceProfiles { get; }
    DbSet<BiometricConsent> BiometricConsents { get; }
    DbSet<FaceChallenge> FaceChallenges { get; }
    DbSet<MobilePunchFace> MobilePunchFaces { get; }
    DbSet<WorkSchedule> WorkSchedules { get; }
    DbSet<AttendanceExtraShift> AttendanceExtraShifts { get; }
}

/// <summary>
/// Mã quyền TIME. Ma trận sổ 06: EMP "Xem; gửi yêu cầu khi phù hợp" (bản thân), MAN "Xem; tạo đề nghị" (đơn vị), HR "Xem tạo sửa trình",
/// APP duyệt theo quy trình, LEAD báo cáo, AUD chỉ xem, ADMIN/PAY/FIN không (PAY nhận công đã khóa qua IAttendanceModuleApi).
/// Mở khóa kỳ là quyền riêng (FR-TIME-007).
/// </summary>
public static class TimePermissions
{
    [PermissionInfo("Xem danh mục ca làm việc", "Xem danh sách ca làm việc (giờ vào/ra, nghỉ giữa ca).")]
    public const string WorkShiftRead = "TIME.WorkShift.Read";
    [PermissionInfo("Quản lý ca làm việc", "Tạo và sửa ca làm việc.")]
    public const string WorkShiftManage = "TIME.WorkShift.Manage";
    [PermissionInfo("Xem lịch phân ca", "Xem ca đã phân cho nhân viên trong phạm vi.")]
    public const string ShiftAssignmentRead = "TIME.ShiftAssignment.Read";
    [PermissionInfo("Phân ca trực tiếp", "Phân ca và hủy ca của nhân viên (ngoài bảng phân ca tháng).")]
    public const string ShiftAssignmentManage = "TIME.ShiftAssignment.Manage";
    [PermissionInfo("Xem dữ liệu chấm công gốc", "Xem các lượt chấm công gốc từ máy chấm công/tệp nhập.")]
    public const string RawRead = "TIME.AttendanceRaw.Read";

    /// <summary>API-TIME-09 nhận lô lượt chấm công (máy, tệp, ứng dụng).</summary>
    [PermissionInfo("Nhập dữ liệu chấm công", "Nhập tệp lượt chấm công gốc.")]
    public const string RawImport = "TIME.AttendanceRaw.Import";

    [PermissionInfo("Xem bảng công", "Xem bảng công ngày của nhân viên trong phạm vi.")]
    public const string AttendanceRead = "TIME.Attendance.Read";

    /// <summary>API-TIME-02 công nhập tay (vd công tác, không có máy).</summary>
    [PermissionInfo("Ghi công thủ công", "Ghi công cho ngày không có dữ liệu máy chấm công.")]
    public const string AttendanceCreate = "TIME.Attendance.Create";

    [PermissionInfo("Sửa công thủ công", "Sửa bản ghi công thủ công còn nháp.")]
    public const string AttendanceUpdate = "TIME.Attendance.Update";
    [PermissionInfo("Trình duyệt công thủ công", "Trình bản ghi công thủ công vào quy trình duyệt.")]
    public const string AttendanceSubmit = "TIME.Attendance.Submit";
    [PermissionInfo("Xem báo cáo chấm công", "Báo cáo công theo kỳ (đi muộn, về sớm, vắng, nghỉ) trong phạm vi; xuất tệp.")]
    public const string AttendanceReport = "TIME.Attendance.Report";

    /// <summary>FR-TIME-006 giải trình – nhân viên (bản thân) hoặc quản lý tạo đề nghị.</summary>
    [PermissionInfo("Đề nghị điều chỉnh công", "Lập đề nghị điều chỉnh bản ghi công.")]
    public const string AdjustmentCreate = "TIME.AttendanceAdjustment.Create";

    [PermissionInfo("Trình điều chỉnh công", "Trình đề nghị điều chỉnh công vào quy trình duyệt.")]
    public const string AdjustmentSubmit = "TIME.AttendanceAdjustment.Submit";
    [PermissionInfo("Xem kỳ công", "Xem danh sách kỳ công và trạng thái.")]
    public const string PeriodRead = "TIME.AttendancePeriod.Read";

    /// <summary>Tạo kỳ, tính công (CL03 Attendance_Recalculate).</summary>
    [PermissionInfo("Quản lý kỳ công", "Tạo kỳ công và tính công cho kỳ.")]
    public const string PeriodManage = "TIME.AttendancePeriod.Manage";

    /// <summary>API-TIME-07 khóa kỳ.</summary>
    /// <remarks>Rà soát B1 (2026-12-12): kỳ công gồm công của toàn công ty – chỉ phạm vi toàn công ty.</remarks>
    [PermissionInfo("Chốt kỳ công", "Khóa kỳ công để chuyển tính lương.", CompanyWideOnly = true)]
    public const string PeriodClose = "TIME.AttendancePeriod.Close";

    /// <summary>FR-TIME-007 mở khóa có quyền (tạo phiên bản mới). Rà soát B1: chỉ phạm vi toàn công ty.</summary>
    [PermissionInfo("Mở khóa kỳ công", "Mở lại kỳ công đã khóa (có lý do).", Sensitive = true, CompanyWideOnly = true)]
    public const string PeriodUnlock = "TIME.AttendancePeriod.Unlock";

    [PermissionInfo("Xem đơn nghỉ phép", "Xem đơn nghỉ và số ngày phép trong phạm vi.")]
    public const string LeaveRead = "TIME.LeaveRequest.Read";
    [PermissionInfo("Lập đơn nghỉ phép", "Tạo và sửa đơn nghỉ phép nháp.")]
    public const string LeaveCreate = "TIME.LeaveRequest.Create";
    [PermissionInfo("Trình đơn nghỉ phép", "Trình đơn nghỉ phép vào quy trình duyệt.")]
    public const string LeaveSubmit = "TIME.LeaveRequest.Submit";
    [PermissionInfo("Hủy đơn nghỉ phép", "Hủy đơn nghỉ phép.")]
    public const string LeaveCancel = "TIME.LeaveRequest.Cancel";

    /// <summary>Máy chấm công LAN (chốt 2026-11-14): xem danh mục máy, nhật ký đồng bộ, mã chấm công.</summary>
    [PermissionInfo("Xem máy chấm công", "Xem máy chấm công, nhật ký đồng bộ và mã chấm công của nhân viên.")]
    public const string TimeClockRead = "TIME.TimeClock.Read";

    /// <summary>Đăng ký/ngừng máy, gán mã chấm công, xử lý lại lô lỗi.</summary>
    [PermissionInfo("Quản lý máy chấm công", "Đăng ký/ngừng máy, gán hoặc thu hồi mã chấm công, xử lý lại lô dữ liệu lỗi.")]
    public const string TimeClockManage = "TIME.TimeClock.Manage";

    /// <summary>Phân ca bệnh viện (chốt 2026-11-14): xem bảng phân ca, định biên, mẫu xoay ca – phạm vi theo khoa.</summary>
    [PermissionInfo("Xem bảng phân ca", "Xem bảng phân ca tháng, mẫu xoay ca, cài đặt ca và định biên trong phạm vi đơn vị.")]
    public const string RosterRead = "TIME.Roster.Read";

    /// <summary>Lập/sửa bảng nháp, xếp tự động, trải mẫu, khai báo định biên, mẫu xoay ca, thuộc tính ca.</summary>
    [PermissionInfo("Lập bảng phân ca", "Lập/sửa bảng phân ca, xếp tự động, trải mẫu xoay ca, khai báo định biên và cài đặt ca.")]
    public const string RosterManage = "TIME.Roster.Manage";

    /// <summary>Trình bảng phân ca qua SYS.</summary>
    [PermissionInfo("Trình duyệt bảng phân ca", "Trình bảng phân ca vào quy trình duyệt để công bố.")]
    public const string RosterSubmit = "TIME.Roster.Submit";

    /// <summary>Nhân viên đề nghị/trả lời đổi ca, nhờ làm thay (ca của chính mình).</summary>
    [PermissionInfo("Đổi ca / nhờ làm thay", "Gửi, trả lời và hủy yêu cầu đổi ca hoặc nhờ đồng nghiệp làm thay.")]
    public const string SwapCreate = "TIME.ShiftSwap.Create";

    /// <summary>Xem đề nghị đổi ca trong phạm vi khoa (quản lý).</summary>
    [PermissionInfo("Xem yêu cầu đổi ca", "Xem yêu cầu đổi ca của nhân viên trong phạm vi đơn vị.")]
    public const string SwapRead = "TIME.ShiftSwap.Read";

    /// <summary>App di động (KT-05, chốt 2026-11-14): danh mục vùng chấm công GPS.</summary>
    [PermissionInfo("Xem vùng chấm công", "Xem các vùng chấm công bằng điện thoại (toạ độ, bán kính).")]
    public const string GeofenceRead = "TIME.Geofence.Read";

    [PermissionInfo("Quản lý vùng chấm công", "Tạo, sửa, ngừng vùng chấm công bằng điện thoại.")]
    public const string GeofenceManage = "TIME.Geofence.Manage";

    /// <summary>Nhân viên tự chấm công trên app (chính mình).</summary>
    [PermissionInfo("Chấm công trên điện thoại", "Tự chấm công vào/ra bằng app di động có định vị GPS và xem lượt chấm của mình.")]
    public const string MobilePunchUse = "TIME.MobilePunch.Use";

    /// <summary>Quản lý xem lượt chấm điện thoại và duyệt lượt ngoài vùng/vị trí giả – phạm vi theo đơn vị.</summary>
    [PermissionInfo("Duyệt chấm công điện thoại", "Xem lượt chấm công bằng điện thoại của nhân viên trong phạm vi; chấp nhận hoặc loại lượt ngoài vùng hay vị trí giả.")]
    public const string MobilePunchReview = "TIME.MobilePunch.Review";

    /// <summary>Chấm công khuôn mặt (2026-12-06): duyệt, từ chối, thu hồi mẫu khuôn mặt nhân viên tự đăng ký; xem ảnh mẫu (có nhật ký).</summary>
    [PermissionInfo("Quản lý mẫu khuôn mặt", "Duyệt, từ chối, thu hồi mẫu khuôn mặt chấm công của nhân viên trong phạm vi; xem ảnh mẫu (mỗi lần xem ghi nhật ký).", Sensitive = true)]
    public const string FaceManage = "TIME.Face.Manage";

    /// <summary>Xem ảnh chụp của lượt chấm chờ duyệt do không khớp mặt (2026-12-06: chỉ người duyệt, mỗi lần xem ghi nhật ký).</summary>
    [PermissionInfo("Xem ảnh chấm công khuôn mặt", "Xem ảnh chụp lúc chấm của lượt chờ duyệt do không khớp mặt, chưa đăng ký hoặc không qua thử thách; mỗi lần xem ghi nhật ký.", Sensitive = true)]
    public const string FaceViewSelfie = "TIME.Face.ViewSelfie";
}

internal sealed class TimePermissionProvider() : ConstantsPermissionProvider(typeof(TimePermissions));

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

    /// <summary>Ca sát nhau (chốt 2026-12-11): ca sau bắt đầu không quá số phút này sau khi ca trước kết thúc → lượt ở ranh giới dùng chung.</summary>
    public int AdjacentShiftGapMinutes { get; set; } = 30;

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
    private readonly Dictionary<string, IReadOnlyCollection<Guid>?> _employees = new(StringComparer.Ordinal);

    /// <summary>Nhân viên trong phạm vi quyền (null = toàn công ty); nhớ theo mã quyền trong một request.</summary>
    public async Task<IReadOnlyCollection<Guid>?> EmployeesAsync(string permissionCode, CancellationToken cancellationToken)
    {
        if (_employees.TryGetValue(permissionCode, out var cached)) return cached;
        return _employees[permissionCode] = await ResolveEmployeesAsync(permissionCode, cancellationToken);
    }

    private async Task<IReadOnlyCollection<Guid>?> ResolveEmployeesAsync(string permissionCode, CancellationToken cancellationToken)
    {
        var scopes = await permissions.GetScopesAsync(permissionCode, cancellationToken);
        if (scopes.HasCompany()) return null;

        var ids = scopes.AssignedIds().ToHashSet();
        if (scopes.HasSelf() && await security.GetLinkedEmployeeIdAsync(currentUser.UserId, cancellationToken) is { } self)
            ids.Add(self);
        var departments = scopes.DepartmentIds().Distinct().ToList();
        if (departments.Count > 0) ids.UnionWith(await humanResource.GetPrimaryEmployeeIdsAsync(departments, clock.GetLocalToday(), cancellationToken));
        return ids;
    }

    public async Task<bool> CanAccessAsync(string permissionCode, Guid employeeId, CancellationToken cancellationToken) =>
        await EmployeesAsync(permissionCode, cancellationToken) is not { } ids || ids.Contains(employeeId);

    /// <summary>Rà soát B1: khóa/mở khóa kỳ công tác động công của mọi người – cần quyền phạm vi toàn công ty (người chỉ có phạm vi khoa → 403).</summary>
    public async Task<Result> RequireCompanyWideAsync(string permissionCode, CancellationToken cancellationToken) =>
        (await permissions.GetScopesAsync(permissionCode, cancellationToken)).HasCompany() ? Result.Success() : TimeErrors.CompanyScopeRequired;
}
