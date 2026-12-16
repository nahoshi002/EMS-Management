using Ems.SharedKernel.Contracts;

namespace Ems.Modules.TimeAttendance.Contracts;

/// <summary>
/// Cổng công khai của TIME cho PAY (FR-TIME-008, SQ03 "Đọc công … có phiên bản"): chỉ cung cấp kỳ công đã khóa, kèm mã và số phiên bản
/// để bên nhận chống nạp trùng; kỳ mở khóa sau đó có phiên bản mới.
/// </summary>
public interface IAttendanceModuleApi
{
    /// <summary>Phiên bản đã khóa mới nhất của kỳ <paramref name="periodCode"/>; null nếu kỳ chưa khóa.</summary>
    Task<LockedAttendancePeriod?> GetLockedPeriodAsync(string periodCode, CancellationToken cancellationToken = default);

    /// <summary>Thông tin một phiên bản kỳ công (mã, số phiên bản, khoảng ngày, trạng thái); null nếu không có.</summary>
    Task<AttendancePeriodInfo?> GetPeriodAsync(Guid periodId, CancellationToken cancellationToken = default);

    /// <summary>Mã mọi phiên bản của kỳ công <paramref name="periodCode"/> (rà soát A3: một kỳ công chỉ gắn một bảng lương chưa hủy).</summary>
    Task<IReadOnlyList<Guid>> GetPeriodVersionIdsAsync(string periodCode, CancellationToken cancellationToken = default);
}

/// <summary>
/// Chốt C6 (2026-12-12): phân hệ dùng công đã khóa (PAY) được hỏi trước khi mở khóa kỳ công – vd bảng lương đã duyệt thì chặn. TIME không phụ thuộc
/// phân hệ dùng công: phân hệ đó đăng ký bộ kiểm này (DI). Trả lỗi = chặn mở khóa.
/// </summary>
public interface IAttendancePeriodUnlockCheck
{
    /// <param name="periodVersionIds">Mọi phiên bản cùng mã của kỳ công sắp mở khóa.</param>
    Task<Ems.SharedKernel.Results.Result> CanUnlockAsync(IReadOnlyCollection<Guid> periodVersionIds, CancellationToken cancellationToken = default);
}

/// <summary>Chốt C6: ngày công thiếu lượt (Incomplete) chưa được giải trình lúc khóa kỳ – chỉ cảnh báo, không chặn khóa.</summary>
public sealed record IncompleteDayWarningDto(Guid AttendanceId, Guid EmployeeId, string? EmployeeCode, string? EmployeeName, DateOnly WorkDate);

/// <summary>Kết quả khóa kỳ công = các trường của AttendancePeriodDto + danh sách cảnh báo ngày thiếu lượt (C6).</summary>
public sealed record AttendancePeriodLockDto(Guid Id, string Code, DateOnly StartDate, DateOnly EndDate, int VersionNumber, string Status,
    DateTimeOffset CreatedAt, DateTimeOffset? UpdatedAt, string RowVersion, IReadOnlyList<IncompleteDayWarningDto> IncompleteDays) : IVersionedDto
{
    public static AttendancePeriodLockDto From(AttendancePeriodDto d, IReadOnlyList<IncompleteDayWarningDto> incompleteDays) =>
        new(d.Id, d.Code, d.StartDate, d.EndDate, d.VersionNumber, d.Status, d.CreatedAt, d.UpdatedAt, d.RowVersion, incompleteDays);
}

public sealed record AttendancePeriodInfo(Guid Id, string Code, int VersionNumber, DateOnly StartDate, DateOnly EndDate, string Status);

/// <param name="LeaveType">Loại nghỉ của đơn đã duyệt phủ ngày công khi <paramref name="Status"/> = Leave (PAY phân biệt nghỉ hưởng lương/không lương).</param>
public sealed record LockedAttendanceRow(Guid EmployeeId, DateOnly WorkDate, string Status, int WorkedMinutes, int ApprovedOvertimeMinutes, string RuleVersion,
    string? LeaveType = null)
{
    /// <summary>Ngày chỉ có ca làm thêm (chốt 2026-12-11): không là ngày công hưởng lương, giờ làm thêm vẫn trả.</summary>
    public const string OvertimeOnlyStatus = "Overtime_Only";
}

public sealed record LockedAttendancePeriod(Guid PeriodId, string Code, int VersionNumber, DateOnly StartDate, DateOnly EndDate,
    IReadOnlyList<LockedAttendanceRow> Rows);

/// <summary>Chi tiết công ngày: phút muộn/sớm, giờ ngoài ca, lượt đã ghép – tính lại từ dữ liệu gốc theo phiên bản quy tắc đã ghi.</summary>
/// <param name="PendingApproval">Công nhập tay đang chờ xác nhận (quy trình SYS chưa kết thúc; trạng thái vẫn Nháp).</param>
/// <param name="PendingAdjustmentIds">Giải trình đang chờ duyệt (trạng thái vẫn Nháp).</param>
public sealed record AttendanceDetailDto(AttendanceDto Attendance, int LateMinutes, int EarlyMinutes, int OutsideShiftMinutes,
    IReadOnlyList<DateTimeOffset> Punches, IReadOnlyList<AttendanceAdjustmentDto> Adjustments, bool PendingApproval = false,
    IReadOnlyList<Guid>? PendingAdjustmentIds = null) : Ems.SharedKernel.Contracts.IVersionedDto
{
    /// <summary>Nguồn số liệu: <c>Calculated</c> (tính từ lượt chấm) / <c>Manual</c> (nhập tay) / <c>Adjusted</c> (tính từ lượt chấm + giải trình đã duyệt).</summary>
    public string Origin { get; init; } = AttendanceOrigin.Calculated;

    /// <summary>Ca của ngày công (công tính từ lượt chấm): tên ca, giờ vào–ra theo ca và khoảng nhận lượt [đầu ca − trước, cuối ca + sau).</summary>
    public AttendanceShiftInfoDto? Shift { get; init; }

    /// <summary>Mọi lượt gốc trong khoảng nhận lượt của ca, kèm nguồn và có được tính hay không (lượt ghép vào ca khác thì không tính).</summary>
    public IReadOnlyList<AttendancePunchDto> PunchDetails { get; init; } = [];

    /// <summary>Lượt chấm trên app trong khoảng nhận lượt nhưng CHƯA thành lượt gốc (chờ duyệt / bị từ chối) – chưa được tính.</summary>
    public IReadOnlyList<AttendanceUncountedPunchDto> UncountedMobilePunches { get; init; } = [];

    /// <summary>Ca làm thêm/trực cùng ngày (chốt 2026-12-11) – mỗi ca với kết quả riêng; ca chính là <see cref="Shift"/>.</summary>
    public IReadOnlyList<AttendanceDayShiftDto> ExtraShifts { get; init; } = [];

    /// <summary>Loại ca chính: Work / Duty / Overtime (Overtime = ngày chỉ có ca làm thêm).</summary>
    public string? ShiftKind { get; init; }

    public int DutyCount { get; init; }

    public int DutyMinutes { get; init; }

    public string RowVersion => Attendance.RowVersion;
}

/// <summary>
/// Dòng danh sách đơn nghỉ = các trường của LeaveRequestDto + tình trạng duyệt. Đơn giữ trạng thái Nháp trong lúc duyệt (sổ 06) nên
/// <see cref="PendingApproval"/> cho biết đang chờ duyệt; <see cref="PendingCancellation"/> = đơn đã duyệt đang chờ duyệt hủy (FR-TIME-004).
/// </summary>
public sealed record LeaveRequestListItemDto(Guid Id, Guid EmployeeId, string Type, DateTimeOffset StartAt, DateTimeOffset EndAt, string? Reason,
    string Status, DateTimeOffset CreatedAt, DateTimeOffset? UpdatedAt, string RowVersion, bool PendingApproval, bool PendingCancellation) : IVersionedDto
{
    public static LeaveRequestListItemDto From(LeaveRequestDto d, bool pendingApproval, bool pendingCancellation) =>
        new(d.Id, d.EmployeeId, d.Type, d.StartAt, d.EndAt, d.Reason, d.Status, d.CreatedAt, d.UpdatedAt, d.RowVersion, pendingApproval, pendingCancellation);
}

/// <summary>Nguồn số liệu của công ngày (chỉ để hiển thị).</summary>
public static class AttendanceOrigin
{
    public const string Calculated = "Calculated";
    public const string Manual = "Manual";
    public const string Adjusted = "Adjusted";
}

/// <summary>Loại nguồn lượt chấm: máy chấm công (nguồn <c>ZK:&lt;số serial&gt;</c>), app (<c>Mobile</c>), nhập tệp / tích hợp (mọi nguồn khác).</summary>
public static class PunchSourceKind
{
    public const string TimeClock = "Time_Clock";
    public const string Mobile = "Mobile";
    public const string Import = "Import";

    public const string TimeClockPrefix = "ZK:";

    public static string Of(string source) =>
        source.StartsWith(TimeClockPrefix, StringComparison.Ordinal) ? TimeClock : source == Mobile ? Mobile : Import;
}

/// <summary>Một ca bổ sung của ngày công (chốt 2026-12-11). <paramref name="Kind"/>: Duty / Overtime / Work.</summary>
public sealed record AttendanceDayShiftDto(string Kind, string Code, string Name, DateTimeOffset Start, DateTimeOffset End, string Status,
    int WorkedMinutes, DateTimeOffset? ClockIn, DateTimeOffset? ClockOut);

public sealed record AttendanceShiftInfoDto(string Code, string Name, DateTimeOffset Start, DateTimeOffset End, int BreakMinutes,
    DateTimeOffset AcceptFrom, DateTimeOffset AcceptTo);

/// <param name="Kind">Xem <see cref="PunchSourceKind"/>.</param>
/// <param name="SourceName">Tên máy chấm công (nếu tìm được theo số serial).</param>
/// <param name="Counted">Lượt được ghép vào ca này để tính công.</param>
/// <summary>Bảng công dạng lưới (2026-12-11, chỉ hiển thị): mỗi dòng một nhân viên, mỗi ô một ngày công của kỳ.</summary>
/// <remarks>Theo khoảng ngày (2026-12-11): PeriodId/PeriodCode rỗng; ngày chưa thuộc kỳ đã tính là tạm tính (<see cref="AttendanceListItemDto.Provisional"/>).</remarks>
public sealed record AttendanceGridDto(Guid? PeriodId, string? PeriodCode, DateOnly StartDate, DateOnly EndDate, IReadOnlyList<AttendanceGridRowDto> Rows,
    int PageNumber, int PageSize, int TotalCount);

/// <summary>Cộng dòng: tổng giờ công, làm thêm đã duyệt, số ngày đủ công / muộn-sớm / thiếu lượt / vắng / nghỉ phép.</summary>
public sealed record AttendanceGridRowDto(Guid EmployeeId, string EmployeeCode, string EmployeeName, IReadOnlyList<AttendanceListItemDto> Days,
    int WorkedMinutes, int OvertimeMinutes, IReadOnlyDictionary<string, int> StatusCounts)
{
    /// <summary>Tổng giờ trực (phút) và số buổi trực trong khoảng (chốt 2026-12-11).</summary>
    public int DutyMinutes { get; init; }

    public int DutyCount { get; init; }
}

/// <summary>Một mốc vào/ra trên bảng công: thời điểm + loại nguồn.</summary>
public sealed record AttendanceClockDto(DateTimeOffset At, string Kind);

public sealed record AttendancePunchDto(DateTimeOffset OccurredAt, string Kind, string Source, string? SourceName, bool Counted);

/// <param name="Status">Pending_Review / Rejected.</param>
public sealed record AttendanceUncountedPunchDto(Guid Id, DateTimeOffset OccurredAt, string Status, string? ReviewReason);

/// <summary>Dòng danh sách công ngày = các trường của AttendanceDto + <see cref="PendingApproval"/> (công nhập tay đang chờ xác nhận).</summary>
public sealed record AttendanceListItemDto(Guid Id, Guid EmployeeId, Guid? ShiftAssignmentId, Guid PeriodId, DateOnly WorkDate, int WorkedMinutes,
    int ApprovedOvertimeMinutes, string RuleVersion, string Status, DateTimeOffset CreatedAt, DateTimeOffset? UpdatedAt, string RowVersion,
    bool PendingApproval) : IVersionedDto
{
    /// <summary>Xem <see cref="AttendanceOrigin"/>.</summary>
    public string Origin { get; init; } = AttendanceOrigin.Calculated;

    /// <summary>Ca của ngày công (mã ca); trống với công nhập tay.</summary>
    public string? ShiftCode { get; init; }

    /// <summary>Lượt dùng làm giờ vào / giờ ra (lượt được tính sớm nhất / muộn nhất – FR-TIME-003) và loại nguồn (<see cref="PunchSourceKind"/>).</summary>
    public AttendanceClockDto? ClockIn { get; init; }

    public AttendanceClockDto? ClockOut { get; init; }

    public int LateMinutes { get; init; }

    public int EarlyMinutes { get; init; }

    /// <summary>
    /// Tạm tính (2026-12-11): ngày có phân ca nhưng chưa thuộc kỳ công đã tính – tính tại chỗ bằng cùng bộ tính để xem, không lưu, không vào lương;
    /// Id/PeriodId rỗng.
    /// </summary>
    public bool Provisional { get; init; }

    /// <summary>Ca bổ sung (chốt 2026-12-11): mã các ca làm thêm/trực cùng ngày, số buổi và giờ trực (phút), ngày chỉ có ca làm thêm.</summary>
    public string? ExtraShiftCodes { get; init; }

    public int DutyCount { get; init; }

    public int DutyMinutes { get; init; }

    public bool OvertimeOnly { get; init; }

    public static AttendanceListItemDto From(AttendanceDto d, bool pendingApproval) =>
        new(d.Id, d.EmployeeId, d.ShiftAssignmentId, d.PeriodId, d.WorkDate, d.WorkedMinutes, d.ApprovedOvertimeMinutes, d.RuleVersion, d.Status,
            d.CreatedAt, d.UpdatedAt, d.RowVersion, pendingApproval);
}

/// <summary>Kết quả nhận lô lượt chấm công (API-TIME-09): mới, trùng (bỏ qua), xung đột và lỗi theo dòng.</summary>
public sealed record RawImportResultDto(int Created, int Duplicates, IReadOnlyList<RawImportIssueDto> Conflicts, IReadOnlyList<RawImportIssueDto> Errors);

public sealed record RawImportIssueDto(int Index, string? SourceEventId, string Message);

/// <summary>Kết quả tính công kỳ: số ngày tạo mới, tính lại, giữ nguyên (công nhập tay).</summary>
public sealed record CalculationResultDto(Guid PeriodId, int Created, int Recalculated, int Skipped);

/// <summary>Quỹ phép trong năm (FR-TIME-004): định mức cấu hình, đã dùng (đơn đã duyệt), đang chờ (đơn nháp), còn lại.</summary>
public sealed record LeaveBalanceDto(Guid EmployeeId, int Year, string Type, decimal Entitlement, decimal Used, decimal Pending, decimal Remaining);

/// <summary>API-TIME-06: tổng hợp theo nhân viên trong một phiên bản kỳ công.</summary>
public sealed record AttendanceReportRowDto(Guid EmployeeId, string? EmployeeCode, string? EmployeeName, int Days, int Present, int LateOrEarly,
    int Incomplete, int Absent, int Leave, int WorkedMinutes, int ApprovedOvertimeMinutes, int LateMinutes, int EarlyMinutes, int OutsideShiftMinutes);

public sealed record AttendanceReportDto(Guid PeriodId, string Code, int VersionNumber, string Status, DateOnly StartDate, DateOnly EndDate,
    IReadOnlyList<AttendanceReportRowDto> Employees);

// ---- Thân yêu cầu HTTP ----

public sealed record SaveWorkShiftRequest(string Code, string Name, TimeOnly StartTime, TimeOnly EndTime, bool CrossesMidnight, int BreakMinutes);

/// <summary>Phân ca cho nhiều nhân viên trong khoảng ngày [FromDate, ToDate] (bao gồm cả hai đầu).</summary>
public sealed record AssignShiftsRequest(IReadOnlyList<Guid> EmployeeIds, Guid WorkShiftId, DateOnly FromDate, DateOnly ToDate);

public sealed record RawPunchRequest(string EmployeeCode, string SourceEventId, DateTimeOffset OccurredAt, string? PayloadHash);

public sealed record ImportRawRequest(string Source, IReadOnlyList<RawPunchRequest> Events);

public sealed record CreateAttendancePeriodRequest(string Code, DateOnly StartDate, DateOnly EndDate);

public sealed record CalculateRequest(Guid? EmployeeId);

public sealed record ReasonRequest(string Reason);

public sealed record CreateManualAttendanceRequest(Guid EmployeeId, DateOnly WorkDate, int WorkedMinutes);

public sealed record UpdateManualAttendanceRequest(int WorkedMinutes);

/// <summary><paramref name="Status"/>: Present, Late_Or_Early, Incomplete, Absent, Leave (null = không đổi).</summary>
public sealed record CreateAdjustmentRequest(string Reason, int? WorkedMinutes, int? ApprovedOvertimeMinutes, string? Status);

public sealed record SaveLeaveRequestRequest(Guid EmployeeId, string Type, DateTimeOffset StartAt, DateTimeOffset EndAt, string? Reason);

// ---- Máy chấm công LAN (chốt 2026-11-14: ZKTeco đẩy ADMS/iClock; chốt 2026-11-23: EMS kết nối máy qua IP tĩnh – mặc định) ----

/// <summary>
/// <paramref name="TimeZoneOffsetMinutes"/>: múi giờ đồng hồ máy (VN = 420); <paramref name="AllowedAddress"/>: IP/CIDR được phép gửi (máy tự đẩy).
/// <paramref name="ConnectionMode"/>: Pull (mặc định – EMS kết nối <paramref name="NetworkAddress"/>:<paramref name="Port"/>) hoặc Push.
/// <paramref name="SerialNumber"/> bỏ trống với Pull = EMS đọc từ máy. <paramref name="CommKey"/> trống khi sửa = giữ nguyên;
/// <paramref name="ClearCommKey"/> = bỏ mật khẩu kết nối.
/// </summary>
public sealed record SaveTimeClockDeviceRequest(string? SerialNumber, string Name, Guid? DepartmentId, int? TimeZoneOffsetMinutes, string? AllowedAddress,
    string? ConnectionMode = null, string? NetworkAddress = null, int? Port = null, int? CommKey = null, bool? ClearCommKey = null);

/// <summary>
/// <paramref name="Online"/>: máy liên lạc trong khoảng cấu hình (Attendance:TimeClock:OfflineAfterMinutes). Mật khẩu kết nối không trả về
/// (<c>Device.CommKey</c> luôn trống) – <paramref name="HasCommKey"/> cho biết đã đặt hay chưa.
/// </summary>
public sealed record TimeClockDeviceViewDto(TimeClockDeviceDto Device, bool Online, DateTimeOffset? LastBatchAt, int ErrorBatches, bool HasCommKey = false)
    : IVersionedDto
{
    public string RowVersion => Device.RowVersion;
}

/// <summary>Tìm máy theo IP tĩnh cài trên máy (cổng trống = 4370).</summary>
public sealed record ProbeTimeClockRequest(string NetworkAddress, int? Port, int? CommKey);

/// <summary>
/// Thông tin máy đọc được khi kết nối: số serial, tên/model, firmware, giờ trên máy, số người và số lượt đang lưu.
/// <paramref name="RegisteredDeviceId"/>: máy đã đăng ký trong công ty; <paramref name="RegisteredElsewhere"/>: serial đã thuộc công ty khác.
/// </summary>
public sealed record TimeClockProbeDto(string SerialNumber, string? DeviceName, string? Platform, string? Firmware, DateTime? DeviceTime, int Users, int Records,
    Guid? RegisteredDeviceId, bool RegisteredElsewhere);

/// <summary>Kết quả một lần tải lượt: số lượt trên máy, số dòng mới đưa vào lô, kết quả nhận (tạo/trùng/lỗi); <paramref name="BatchId"/> trống = không có lượt mới.</summary>
public sealed record TimeClockSyncResultDto(Guid DeviceId, int RecordsOnDevice, int NewLines, int Created, int Duplicates, int Errors, Guid? BatchId,
    DateTimeOffset SyncedAt);

/// <summary>Mã chấm công (PIN trên máy) của nhân viên.</summary>
public sealed record SaveTimeClockEnrollmentRequest(Guid EmployeeId, string Pin);

public sealed record TimeClockEnrollmentViewDto(TimeClockEnrollmentDto Enrollment, string EmployeeCode, string EmployeeName) : IVersionedDto
{
    public string RowVersion => Enrollment.RowVersion;
}

// ---- Phân ca bệnh viện (chốt 2026-11-14) ----

/// <summary><paramref name="Kind"/>: Work (ca làm) hoặc Duty (ca trực); <paramref name="RestAfterMinutes"/>: nghỉ tối thiểu sau ca (0 = cấu hình chung).</summary>
public sealed record SaveShiftSettingRequest(Guid WorkShiftId, string Kind, bool IsNight, int RestAfterMinutes);

/// <summary>Ca kèm thuộc tính phân ca (chưa khai báo: ca làm, ca đêm = ca qua đêm, nghỉ theo cấu hình chung).</summary>
public sealed record ShiftSettingViewDto(WorkShiftDto Shift, string Kind, bool IsNight, int RestAfterMinutes, bool Configured, string? SettingRowVersion);

/// <summary><paramref name="Days"/>: mã ca theo từng ngày của chu kỳ, null = nghỉ.</summary>
public sealed record SaveRotationPatternRequest(string Code, string Name, IReadOnlyList<string?> Days);

public sealed record RotationPatternViewDto(RotationPatternDto Pattern, IReadOnlyList<string?> Days) : IVersionedDto
{
    public string RowVersion => Pattern.RowVersion;
}

/// <summary><paramref name="DaysOfWeek"/>: các số 1–7 (1 = thứ Hai), vd "1234567".</summary>
public sealed record SaveStaffingRequirementRequest(Guid DepartmentId, Guid WorkShiftId, Guid? PositionId, int MinCount, string DaysOfWeek);

public sealed record CreateRosterRequest(Guid DepartmentId, DateOnly StartDate, DateOnly EndDate);

/// <summary>Một ô: <paramref name="WorkShiftId"/> null = bỏ ô (nghỉ).</summary>
public sealed record RosterCellRequest(Guid EmployeeId, DateOnly WorkDate, Guid? WorkShiftId);

public sealed record SetRosterCellsRequest(IReadOnlyList<RosterCellRequest> Cells);

/// <summary>Trải mẫu xoay ca cho nhóm nhân viên: ngày <paramref name="CycleStart"/> ứng với ngày 1 + độ lệch riêng từng người (chia nhóm so le).</summary>
public sealed record ApplyPatternRequest(Guid RotationPatternId, IReadOnlyList<Guid> EmployeeIds, DateOnly? CycleStart, int Offset, bool StaggerEmployees,
    bool Overwrite);

public sealed record NewRosterVersionRequest(string Reason);

public sealed record RosterEmployeeDto(Guid EmployeeId, string Code, string Name, Guid? PositionId);

public sealed record RosterViolationDto(Guid EmployeeId, DateOnly Date, string Kind, string Message);

public sealed record RosterShortageDto(DateOnly Date, Guid WorkShiftId, Guid? PositionId, int Required, int Assigned);

public sealed record RosterLoadDto(Guid EmployeeId, int Shifts, int Nights, int Holidays, int Duties, int Minutes);

/// <summary>
/// Bảng phân ca kèm nhân viên của khoa, ô, phân ca đã có ngoài bảng (<paramref name="External"/>), vi phạm ràng buộc (chặn trình), thiếu định biên
/// (cảnh báo) và số ca/ca đêm/ca lễ từng người.
/// </summary>
public sealed record RosterViewDto(RosterDto Roster, IReadOnlyList<RosterEmployeeDto> Employees, IReadOnlyList<RosterEntryDto> Entries,
    IReadOnlyList<RosterCellRequest> External, IReadOnlyList<RosterViolationDto> Violations, IReadOnlyList<RosterShortageDto> Shortages,
    IReadOnlyList<RosterLoadDto> Loads) : IVersionedDto
{
    public string RowVersion => Roster.RowVersion;
}

/// <summary><paramref name="Type"/>: Swap (đổi ca, chọn ca của đồng nghiệp) hoặc Cover (đồng nghiệp làm thay).</summary>
public sealed record CreateShiftSwapRequest(string Type, Guid ShiftAssignmentId, Guid CounterpartEmployeeId, Guid? CounterpartAssignmentId, string Reason);

public sealed record RespondShiftSwapRequest(bool Accept);

public sealed record SwapShiftInfoDto(Guid AssignmentId, DateOnly WorkDate, string ShiftCode, string ShiftName);

public sealed record ShiftSwapViewDto(ShiftSwapRequestDto Request, string RequesterName, string CounterpartName, SwapShiftInfoDto? RequesterShift,
    SwapShiftInfoDto? CounterpartShift, bool IAmRequester, bool IAmCounterpart) : IVersionedDto
{
    public string RowVersion => Request.RowVersion;
}

/// <summary>Đồng nghiệp cùng khoa và các ca sắp tới của họ (chọn người đổi/làm thay).</summary>
public sealed record SwapCandidateDto(Guid EmployeeId, string Code, string Name, IReadOnlyList<SwapShiftInfoDto> Shifts);

// ---- Chấm công bằng điện thoại (KT-05 / GĐ 7, chốt 2026-11-14) ----

/// <summary><paramref name="RadiusMeters"/>: bỏ trống = 200 m.</summary>
public sealed record SaveGeofenceRequest(string Code, string Name, decimal Latitude, decimal Longitude, int? RadiusMeters, Guid? DepartmentId);

/// <summary>
/// Lượt chấm từ app. <paramref name="ClientEventId"/>: mã do app sinh cho lượt (gửi lại khi mất mạng không tạo lượt thứ hai);
/// <paramref name="IsMocked"/>: hệ điều hành báo vị trí giả lập. Thời điểm tính công = lúc máy chủ nhận.
/// </summary>
public sealed record MobilePunchRequest(string ClientEventId, DateTimeOffset? ClientTime, decimal? Latitude, decimal? Longitude, int? AccuracyMeters,
    bool IsMocked, string? DeviceInfo);

/// <summary>Vùng chấm công đang dùng cho bản đồ trên app (Google Maps, chốt 2026-11-23): tâm và bán kính.</summary>
public sealed record MyGeofenceDto(Guid Id, string Name, decimal Latitude, decimal Longitude, int RadiusMeters);

/// <summary>Lượt chấm kèm tên nhân viên và tên vùng gần nhất.</summary>
/// <param name="Face">Kết quả kiểm tra khuôn mặt (2026-12-06) – null khi lượt chấm không kèm ảnh (chức năng tắt).</param>
public sealed record MobilePunchViewDto(MobilePunchDto Punch, string EmployeeCode, string EmployeeName, string? GeofenceName,
    MobilePunchFaceInfo? Face = null) : IVersionedDto
{
    public string RowVersion => Punch.RowVersion;
}

/// <summary>Kết quả khuôn mặt của lượt chấm: Matched / Mismatch / Not_Enrolled / Liveness_Failed, điểm giống (0–1), có lưu ảnh không (chỉ lượt chờ duyệt).</summary>
public sealed record MobilePunchFaceInfo(string Result, decimal? Score, bool HasSelfie);

/// <summary>Duyệt lượt ngoài vùng: chấp nhận (ghi chú tùy chọn) hoặc loại (bắt buộc lý do).</summary>
public sealed record ReviewMobilePunchRequest(string? Note);

/// <summary>Lịch làm việc cố định (chốt 2026-12-11) kèm mã/tên mẫu ca và mã/tên nhân viên để hiển thị.</summary>
public sealed record WorkScheduleViewDto(WorkScheduleDto Schedule, string PatternCode, string PatternName, string? EmployeeCode, string? EmployeeName)
    : IVersionedDto
{
    public string RowVersion => Schedule.RowVersion;
}

/// <summary>Kết quả sinh phân ca theo lịch cố định: số ca mới và số ngày bỏ qua theo lý do.</summary>
public sealed record ScheduleGenerationDto(int Created, int SkippedExisting, int SkippedHoliday, int SkippedLocked);

/// <summary>Kết quả gán lịch đồng loạt.</summary>
public sealed record WorkScheduleBatchDto(IReadOnlyList<WorkScheduleDto> Schedules, ScheduleGenerationDto Generated);

public sealed record AssignWorkScheduleRequest(IReadOnlyList<Guid>? EmployeeIds, Guid? DepartmentId, Guid RotationPatternId, DateOnly From, DateOnly? To);

public sealed record EndWorkScheduleRequest(DateOnly LastDay);

public sealed record GenerateScheduledShiftsRequest(DateOnly From, DateOnly To, IReadOnlyList<Guid>? EmployeeIds, Guid? DepartmentId);
