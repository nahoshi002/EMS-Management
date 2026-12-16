using Ems.SharedKernel.Results;

namespace Ems.Modules.TimeAttendance.Domain;

/// <summary>Lỗi nghiệp vụ TIME (mã ổn định, dẫn FR/BR).</summary>
/// <summary>Giới hạn bảng công theo khoảng ngày (2026-12-11).</summary>
public static class AttendanceGridLimits
{
    public const int MaxDays = 62;
}

public static class TimeErrors
{
    private static Dictionary<string, string[]> Field(string field, string message) => new() { [field] = [message] };

    /// <summary>FR-TIME-001: ca qua đêm ↔ giờ kết thúc không sau giờ bắt đầu.</summary>
    public static readonly Error ShiftTimesInvalid = Error.Validation("TIME_SHIFT_TIMES_INVALID",
        "Ca thường phải kết thúc sau giờ bắt đầu; ca qua đêm (Crosses_Midnight) kết thúc vào ngày hôm sau, không sau giờ bắt đầu.",
        Field("endTime", "Giờ kết thúc không khớp loại ca."));

    public static readonly Error ShiftBreakInvalid = Error.Validation("TIME_SHIFT_BREAK_INVALID",
        "Số phút nghỉ giữa ca phải từ 0 và nhỏ hơn thời lượng ca.", Field("breakMinutes", "Không hợp lệ."));

    /// <summary>BR-TIME-01: quy tắc ca có phiên bản – giờ của ca đã phân không đổi (tạo ca mới).</summary>
    public static readonly Error ShiftInUse = Error.Conflict("TIME_SHIFT_IN_USE",
        "Ca đã được phân cho nhân viên: không đổi giờ, nghỉ giữa ca hay loại ca – tạo mã ca mới để kết quả tính công cũ không đổi (BR-TIME-01).");

    public static readonly Error ShiftAssignmentExists = Error.Conflict("TIME_SHIFT_ASSIGNMENT_EXISTS",
        "Nhân viên đã có ca chính trong ngày này; hủy phân ca cũ trước khi phân ca khác (ca làm thêm/trực thì phân thêm được).");

    /// <summary>Chốt 2026-12-11: ca bổ sung (làm thêm/trực) không được chồng giờ với ca khác của cùng nhân viên.</summary>
    public static readonly Error ShiftOverlap = Error.Conflict("TIME_SHIFT_OVERLAP",
        "Ca mới chồng giờ với ca khác đã phân cho nhân viên này.");

    public static readonly Error WorkScheduleOverlap = Error.Conflict("TIME_WORK_SCHEDULE_OVERLAP",
        "Nhân viên đã có lịch làm việc cố định trùng khoảng hiệu lực; kết thúc lịch cũ trước.");

    public static readonly Error WorkScheduleEnded = Error.Conflict("TIME_WORK_SCHEDULE_ENDED", "Lịch làm việc đã kết thúc.");

    public static readonly Error WorkScheduleEndInvalid = Error.Validation("TIME_WORK_SCHEDULE_END_INVALID",
        "Ngày kết thúc không được trước ngày bắt đầu áp dụng.", Field("to", "Ngày kết thúc không hợp lệ."));

    /// <summary>Bảng công theo khoảng ngày (2026-12-11): cần từ ngày – đến ngày, tối đa <see cref="AttendanceGridLimits.MaxDays"/> ngày.</summary>
    public static readonly Error GridRangeInvalid = Error.Validation("TIME_GRID_RANGE_INVALID",
        "Chọn kỳ công hoặc khoảng ngày (từ ngày – đến ngày, đến ngày không trước từ ngày, tối đa 62 ngày).", Field("to", "Không hợp lệ."));

    public static readonly Error PeriodOverlap = Error.Conflict("TIME_PERIOD_OVERLAP", "Khoảng ngày trùng với kỳ công khác.");

    public static readonly Error PeriodRangeInvalid = Error.Validation("TIME_PERIOD_RANGE_INVALID", "Ngày kết thúc kỳ không được trước ngày bắt đầu.",
        Field("endDate", "Không hợp lệ."));

    /// <summary>FR-TIME-007: kỳ đã khóa giữ nguyên (AC02).</summary>
    public static readonly Error PeriodNotOpen = Error.Conflict("TIME_PERIOD_NOT_OPEN",
        "Kỳ công đã khóa: điều chỉnh cần mở khóa có quyền (tạo phiên bản mới) (FR-TIME-007).");

    /// <summary>Rà soát B1: khóa/mở khóa kỳ công cần phạm vi toàn công ty.</summary>
    public static readonly Error CompanyScopeRequired = Error.Forbidden("TIME_COMPANY_SCOPE_REQUIRED",
        "Khóa hoặc mở khóa kỳ công tác động công của toàn công ty: cần quyền phạm vi toàn công ty.");

    public static readonly Error NoOpenPeriod =Error.BusinessRule("TIME_NO_OPEN_PERIOD", "Ngày công không thuộc kỳ công đang mở nào.");

    /// <summary>API-TIME-07: khóa kỳ có kiểm tra điều kiện.</summary>
    public static Error PeriodNotReady(IReadOnlyDictionary<string, string[]> pending) => new("TIME_PERIOD_NOT_READY",
        "Kỳ công còn giải trình, đơn phép hoặc công nhập tay chưa xử lý xong (API-TIME-07).", ErrorType.Conflict) { FieldErrors = pending };

    public static readonly Error AttendanceNotManual = Error.Conflict("TIME_ATTENDANCE_NOT_MANUAL",
        "Công tính từ lượt chấm công chỉ thay đổi qua giải trình được duyệt (FR-TIME-006).");

    public static readonly Error AttendanceNotDraft = Error.Conflict("TIME_ATTENDANCE_NOT_DRAFT", "Công nhập tay đã xác nhận: không sửa trực tiếp.");

    public static readonly Error AttendanceExists = Error.Conflict("TIME_ATTENDANCE_EXISTS", "Đã có công của nhân viên trong ngày này ở kỳ công.");

    public static readonly Error MinutesInvalid = Error.Validation("TIME_MINUTES_INVALID", "Số phút phải từ 0 đến 1440.", Field("workedMinutes", "Không hợp lệ."));

    public static readonly Error AdjustmentEmpty = Error.Validation("TIME_ADJUSTMENT_EMPTY",
        "Đề nghị điều chỉnh phải có ít nhất một giá trị (giờ công, giờ làm thêm được duyệt hoặc trạng thái).", Field("proposedValue", "Trống."));

    public static readonly Error AdjustmentNotDraft = Error.Conflict("TIME_ADJUSTMENT_NOT_DRAFT", "Giải trình đã được xử lý.");

    public static readonly Error LeaveRangeInvalid = Error.Validation("TIME_LEAVE_RANGE_INVALID", "Thời điểm kết thúc nghỉ phải sau thời điểm bắt đầu.",
        Field("endAt", "Không hợp lệ."));

    public static Error LeaveTypeUnknown(string type) => Error.Validation("TIME_LEAVE_TYPE_UNKNOWN",
        Texts.F("Loại nghỉ '{0}' chưa được cấu hình.", type), Field("type", "Loại nghỉ chưa cấu hình."));

    /// <summary>FR-TIME-004: chặn khoảng thời gian trùng.</summary>
    public static readonly Error LeaveOverlap = Error.Conflict("TIME_LEAVE_OVERLAP", "Đã có đơn nghỉ khác (nháp hoặc đã duyệt) trùng khoảng thời gian (FR-TIME-004).");

    public static readonly Error LeaveNotDraft = Error.Conflict("TIME_LEAVE_NOT_DRAFT", "Đơn nghỉ không còn nháp.");

    public static readonly Error LeaveNotApproved = Error.Conflict("TIME_LEAVE_NOT_APPROVED", "Chỉ hủy qua quy trình đơn nghỉ đã duyệt.");

    public static readonly Error LeaveNoShift = Error.BusinessRule("TIME_LEAVE_NO_SHIFT",
        "Khoảng nghỉ không giao với ca nào đã phân: chưa xác định được số ngày nghỉ.");

    public static Error LeaveQuotaExceeded(decimal requested, decimal remaining) => Error.BusinessRule("TIME_LEAVE_QUOTA_EXCEEDED",
        Texts.F("Không đủ quỹ phép: đề nghị {0} ngày, còn {1} ngày (FR-TIME-004).", requested, remaining));

    public static readonly Error RawConflict = Error.Conflict("TIME_RAW_CONFLICT",
        "Mã sự kiện nguồn đã có với nội dung khác: không ghi đè dữ liệu gốc (FR-TIME-002, BR-INT-01).");
}
