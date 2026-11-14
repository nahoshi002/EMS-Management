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
}

public sealed record AttendancePeriodInfo(Guid Id, string Code, int VersionNumber, DateOnly StartDate, DateOnly EndDate, string Status);

/// <param name="LeaveType">Loại nghỉ của đơn đã duyệt phủ ngày công khi <paramref name="Status"/> = Leave (PAY phân biệt nghỉ hưởng lương/không lương).</param>
public sealed record LockedAttendanceRow(Guid EmployeeId, DateOnly WorkDate, string Status, int WorkedMinutes, int ApprovedOvertimeMinutes, string RuleVersion,
    string? LeaveType = null);

public sealed record LockedAttendancePeriod(Guid PeriodId, string Code, int VersionNumber, DateOnly StartDate, DateOnly EndDate,
    IReadOnlyList<LockedAttendanceRow> Rows);

/// <summary>Chi tiết công ngày: phút muộn/sớm, giờ ngoài ca, lượt đã ghép – tính lại từ dữ liệu gốc theo phiên bản quy tắc đã ghi.</summary>
public sealed record AttendanceDetailDto(AttendanceDto Attendance, int LateMinutes, int EarlyMinutes, int OutsideShiftMinutes,
    IReadOnlyList<DateTimeOffset> Punches, IReadOnlyList<AttendanceAdjustmentDto> Adjustments) : Ems.SharedKernel.Contracts.IVersionedDto
{
    public string RowVersion => Attendance.RowVersion;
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

// ---- Máy chấm công LAN (chốt 2026-11-14: ZKTeco đẩy dữ liệu ADMS/iClock) ----

/// <summary><paramref name="TimeZoneOffsetMinutes"/>: múi giờ đồng hồ máy (VN = 420); <paramref name="AllowedAddress"/>: IP/CIDR được phép gửi.</summary>
public sealed record SaveTimeClockDeviceRequest(string SerialNumber, string Name, Guid? DepartmentId, int? TimeZoneOffsetMinutes, string? AllowedAddress);

/// <summary><paramref name="Online"/>: máy liên lạc trong khoảng cấu hình (Attendance:TimeClock:OfflineAfterMinutes).</summary>
public sealed record TimeClockDeviceViewDto(TimeClockDeviceDto Device, bool Online, DateTimeOffset? LastBatchAt, int ErrorBatches) : IVersionedDto
{
    public string RowVersion => Device.RowVersion;
}

/// <summary>Mã chấm công (PIN trên máy) của nhân viên.</summary>
public sealed record SaveTimeClockEnrollmentRequest(Guid EmployeeId, string Pin);

public sealed record TimeClockEnrollmentViewDto(TimeClockEnrollmentDto Enrollment, string EmployeeCode, string EmployeeName) : IVersionedDto
{
    public string RowVersion => Enrollment.RowVersion;
}
