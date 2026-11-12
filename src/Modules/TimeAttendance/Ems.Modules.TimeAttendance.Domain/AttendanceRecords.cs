using System.Text.Json;
using System.Text.Json.Serialization;
using Ems.SharedKernel.Domain;

namespace Ems.Modules.TimeAttendance.Domain;

/// <summary>
/// Công ngày (FR-TIME-003, CL03 <c>Attendance_Recalculate()</c>). Hai nguồn:
/// <list type="bullet">
/// <item>Tính từ lượt (Rule_Version = phiên bản quy tắc): chỉ đổi bằng tính lại hoặc giải trình được duyệt (FR-TIME-006).</item>
/// <item>Nhập tay (Rule_Version = MANUAL, API-TIME-02): <c>Draft</c> sửa được → trình SYS (API-TIME-05) → <c>Present</c>.</item>
/// </list>
/// Giờ hiện diện (Worked_Minutes) và giờ làm thêm được duyệt (Approved_Overtime_Minutes) là hai đại lượng riêng (BR-TIME-02).
/// </summary>
public sealed partial class Attendance
{
    public static Attendance CreateCalculated(Guid companyId, Guid employeeId, Guid shiftAssignmentId, Guid periodId, DateOnly workDate,
        string ruleVersion, DayResult result)
    {
        var attendance = new Attendance
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            EmployeeId = Guard.Required(employeeId, "employeeId"),
            ShiftAssignmentId = shiftAssignmentId,
            PeriodId = Guard.Required(periodId, "periodId"),
            WorkDate = workDate,
        };
        attendance.Apply(ruleVersion, result);
        return attendance;
    }

    public static Attendance CreateManual(Guid companyId, Guid employeeId, Guid periodId, DateOnly workDate, int workedMinutes, Guid? shiftAssignmentId) =>
        new()
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            EmployeeId = Guard.Required(employeeId, "employeeId"),
            PeriodId = Guard.Required(periodId, "periodId"),
            ShiftAssignmentId = shiftAssignmentId,
            WorkDate = workDate,
            WorkedMinutes = ValidMinutes(workedMinutes),
            RuleVersion = AttendanceRuleSet.Manual,
            Status = AttendanceStatus.Draft,
        };

    public bool IsManual => RuleVersion == AttendanceRuleSet.Manual;

    /// <summary>Kết quả tính lại (cùng phiên bản quy tắc đã ghi, trừ khi tạo mới).</summary>
    public void Apply(string ruleVersion, DayResult result)
    {
        Guard.Against(IsManual, TimeErrors.AttendanceNotManual);
        RuleVersion = Guard.Required(ruleVersion, "ruleVersion", 50);
        WorkedMinutes = ValidMinutes(result.WorkedMinutes);
        ApprovedOvertimeMinutes = ValidMinutes(result.ApprovedOvertimeMinutes);
        Status = result.Status;
    }

    public void UpdateManual(int workedMinutes)
    {
        Guard.Against(!IsManual, TimeErrors.AttendanceNotManual);
        Guard.Against(Status != AttendanceStatus.Draft, TimeErrors.AttendanceNotDraft);
        WorkedMinutes = ValidMinutes(workedMinutes);
    }

    /// <summary>SYS duyệt công nhập tay → Present.</summary>
    public void ConfirmManual()
    {
        Guard.Against(!IsManual, TimeErrors.AttendanceNotManual);
        Guard.Against(Status != AttendanceStatus.Draft, TimeErrors.AttendanceNotDraft);
        Status = AttendanceStatus.Present;
    }

    /// <summary>Giải trình được duyệt cho công nhập tay đã xác nhận: áp trực tiếp (không có lượt để tính lại).</summary>
    public void ApplyManualAdjustment(AdjustmentValue value)
    {
        if (value.WorkedMinutes is { } w) WorkedMinutes = ValidMinutes(w);
        if (value.ApprovedOvertimeMinutes is { } o) ApprovedOvertimeMinutes = ValidMinutes(o);
        if (value.Status is { } s) Status = s;
    }

    /// <summary>Mở khóa kỳ: sao chép công sang phiên bản kỳ mới (bản cũ giữ nguyên).</summary>
    public Attendance CopyTo(Guid periodId) => new()
    {
        CompanyId = CompanyId, EmployeeId = EmployeeId, ShiftAssignmentId = ShiftAssignmentId, PeriodId = periodId, WorkDate = WorkDate,
        WorkedMinutes = WorkedMinutes, ApprovedOvertimeMinutes = ApprovedOvertimeMinutes, RuleVersion = RuleVersion, Status = Status,
    };

    private static int ValidMinutes(int minutes)
    {
        Guard.Against(minutes is < 0 or > 1440, TimeErrors.MinutesInvalid);
        return minutes;
    }
}

/// <summary>
/// Giải trình/điều chỉnh công (FR-TIME-006): <c>Draft</c> → trình SYS → <c>Approved</c> (áp vào kết quả tính công) | <c>Rejected</c>.
/// Lượt gốc không bị ghi đè; giá trị đề nghị lưu riêng.
/// </summary>
public sealed partial class AttendanceAdjustment
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public static AttendanceAdjustment Create(Guid companyId, Guid attendanceId, string reason, AdjustmentValue value)
    {
        Guard.Against(value.WorkedMinutes is null && value.ApprovedOvertimeMinutes is null && value.Status is null, TimeErrors.AdjustmentEmpty);
        Guard.Against(value.WorkedMinutes is < 0 or > 1440 || value.ApprovedOvertimeMinutes is < 0 or > 1440, TimeErrors.MinutesInvalid);
        Guard.Against(value.Status == AttendanceStatus.Draft, TimeErrors.AdjustmentEmpty);
        return new AttendanceAdjustment
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            AttendanceId = Guard.Required(attendanceId, "attendanceId"),
            Reason = Guard.Required(reason, "reason", 1000),
            ProposedValue = JsonSerializer.Serialize(value, Json),
            Status = AttendanceAdjustmentStatus.Draft,
        };
    }

    public AdjustmentValue Value => JsonSerializer.Deserialize<AdjustmentValue>(ProposedValue, Json)!;

    public bool IsDraft => Status == AttendanceAdjustmentStatus.Draft;

    public void Approve() => Decide(AttendanceAdjustmentStatus.Approved);

    public void Reject() => Decide(AttendanceAdjustmentStatus.Rejected);

    public void Cancel() => Decide(AttendanceAdjustmentStatus.Cancelled);

    private void Decide(AttendanceAdjustmentStatus status)
    {
        Guard.Against(!IsDraft, TimeErrors.AdjustmentNotDraft);
        Status = status;
    }
}

/// <summary>
/// Đơn nghỉ (FR-TIME-004): <c>Draft</c> → trình SYS → <c>Approved</c> | <c>Rejected</c>; hủy nháp trực tiếp; hủy đơn đã duyệt qua quy trình hủy
/// (SYS) – duyệt xong mới <c>Cancelled</c> và hoàn quỹ. Khoảng [Start_At, End_At).
/// </summary>
public sealed partial class LeaveRequest
{
    public static LeaveRequest Create(Guid companyId, Guid employeeId, string type, DateTimeOffset startAt, DateTimeOffset endAt, string? reason)
    {
        var request = new LeaveRequest
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            EmployeeId = Guard.Required(employeeId, "employeeId"),
            Status = LeaveRequestStatus.Draft,
        };
        request.Update(type, startAt, endAt, reason);
        return request;
    }

    public bool IsDraft => Status == LeaveRequestStatus.Draft;

    /// <summary>Đơn còn chiếm khoảng thời gian (nháp hoặc đã duyệt) – dùng khi chặn trùng.</summary>
    public bool Holds => Status is LeaveRequestStatus.Draft or LeaveRequestStatus.Approved;

    public bool Overlaps(DateTimeOffset from, DateTimeOffset to) => StartAt < to && from < EndAt;

    public void Update(string type, DateTimeOffset startAt, DateTimeOffset endAt, string? reason)
    {
        Guard.Against(Status != LeaveRequestStatus.Draft, TimeErrors.LeaveNotDraft);
        Guard.Against(endAt <= startAt, TimeErrors.LeaveRangeInvalid);
        Type = Guard.Required(type, "type", 50);
        StartAt = startAt.ToUniversalTime();
        EndAt = endAt.ToUniversalTime();
        Reason = Guard.Optional(reason, "reason", 1000);
    }

    public void Approve()
    {
        Guard.Against(!IsDraft, TimeErrors.LeaveNotDraft);
        Status = LeaveRequestStatus.Approved;
    }

    public void Reject()
    {
        Guard.Against(!IsDraft, TimeErrors.LeaveNotDraft);
        Status = LeaveRequestStatus.Rejected;
    }

    /// <summary>Hủy đơn nháp (người lập) hoặc áp kết quả quy trình hủy đơn đã duyệt.</summary>
    public void Cancel()
    {
        Guard.Against(Status is not (LeaveRequestStatus.Draft or LeaveRequestStatus.Approved), TimeErrors.LeaveNotDraft);
        Status = LeaveRequestStatus.Cancelled;
    }
}
