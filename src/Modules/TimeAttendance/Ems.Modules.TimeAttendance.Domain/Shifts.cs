using Ems.SharedKernel.Domain;
using Ems.SharedKernel.Time;

namespace Ems.Modules.TimeAttendance.Domain;

/// <summary>
/// Ca làm việc (FR-TIME-001): ca thường hoặc qua đêm, nghỉ giữa ca. Ca qua đêm thuộc ngày bắt đầu ca (thiết kế NAH M07).
/// Giờ ca đã phân không đổi (BR-TIME-01 "quy tắc ca có phiên bản") – tầng ứng dụng chặn khi ca đã dùng.
/// </summary>
public sealed partial class WorkShift
{
    public static WorkShift Create(Guid companyId, string code, string name, TimeOnly start, TimeOnly end, bool crossesMidnight, int breakMinutes)
    {
        var shift = new WorkShift { CompanyId = Guard.Required(companyId, "companyId"), Code = Guard.Required(code, "code", 30) };
        shift.Name = Guard.Required(name, "name", 200);
        shift.SetTimes(start, end, crossesMidnight, breakMinutes);
        return shift;
    }

    /// <summary>Thời lượng ca (phút), chưa trừ nghỉ giữa ca.</summary>
    public int DurationMinutes => Duration(StartTime, EndTime, CrossesMidnight);

    public bool HasSameTimes(TimeOnly start, TimeOnly end, bool crossesMidnight, int breakMinutes) =>
        StartTime == start && EndTime == end && CrossesMidnight == crossesMidnight && BreakMinutes == breakMinutes;

    public void Rename(string name) => Name = Guard.Required(name, "name", 200);

    public void SetTimes(TimeOnly start, TimeOnly end, bool crossesMidnight, int breakMinutes)
    {
        Guard.Against(crossesMidnight ? end > start : end <= start, TimeErrors.ShiftTimesInvalid);
        var duration = Duration(start, end, crossesMidnight);
        Guard.Against(breakMinutes < 0 || breakMinutes >= duration, TimeErrors.ShiftBreakInvalid);
        StartTime = start;
        EndTime = end;
        CrossesMidnight = crossesMidnight;
        BreakMinutes = breakMinutes;
    }

    /// <summary>Khoảng thời điểm của ca vào ngày công (giờ Việt Nam, NFR-TIME-001).</summary>
    public ShiftWindow WindowOn(DateOnly workDate)
    {
        var day = EmsTime.StartOfLocalDayUtc(workDate);
        var start = day + StartTime.ToTimeSpan();
        var end = EmsTime.StartOfLocalDayUtc(CrossesMidnight ? workDate.AddDays(1) : workDate) + EndTime.ToTimeSpan();
        return new ShiftWindow(workDate, start, end, BreakMinutes);
    }

    private static int Duration(TimeOnly start, TimeOnly end, bool crosses) =>
        (int)((crosses ? end.ToTimeSpan() + TimeSpan.FromDays(1) : end.ToTimeSpan()) - start.ToTimeSpan()).TotalMinutes;
}

/// <summary>Phân ca theo người, ngày (FR-TIME-001). Hủy thay cho xóa.</summary>
public sealed partial class ShiftAssignment
{
    public static ShiftAssignment Create(Guid companyId, Guid employeeId, Guid workShiftId, DateOnly workDate) =>
        new()
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            EmployeeId = Guard.Required(employeeId, "employeeId"),
            WorkShiftId = Guard.Required(workShiftId, "workShiftId"),
            WorkDate = workDate,
            Status = ShiftAssignmentStatus.Planned,
        };

    public bool IsPlanned => Status == ShiftAssignmentStatus.Planned;

    public void Cancel() => Status = ShiftAssignmentStatus.Cancelled;
}

/// <summary>Lượt chấm công gốc (FR-TIME-002, BR-TIME-01): chỉ thêm, không sửa; chống trùng theo (nguồn, mã sự kiện).</summary>
public sealed partial class AttendanceRaw
{
    public static AttendanceRaw Create(Guid companyId, Guid employeeId, string source, string sourceEventId, DateTimeOffset occurredAt, string? payloadHash) =>
        new()
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            EmployeeId = Guard.Required(employeeId, "employeeId"),
            Source = Guard.Required(source, "source", 100),
            SourceEventId = Guard.Required(sourceEventId, "sourceEventId", 150),
            OccurredAt = occurredAt.ToUniversalTime(),
            PayloadHash = Guard.Optional(payloadHash, "payloadHash", 64)?.ToLowerInvariant(),
        };

    /// <summary>Cùng sự kiện gửi lại: cùng nhân viên, cùng thời điểm, cùng mã băm (nếu có).</summary>
    public bool SameAs(Guid employeeId, DateTimeOffset occurredAt, string? payloadHash) =>
        EmployeeId == employeeId && OccurredAt == occurredAt.ToUniversalTime()
        && (string.IsNullOrWhiteSpace(payloadHash) || string.Equals(PayloadHash, payloadHash.Trim(), StringComparison.OrdinalIgnoreCase));
}

/// <summary>
/// Kỳ công có phiên bản (FR-TIME-007, CL03 <c>Attendance_Period_Lock()</c>). <code>Open ─Close→ Locked ─(mở khóa)→ Superseded</code>
/// Mở khóa tạo phiên bản mới cùng mã (<see cref="NextVersion"/>); phiên bản cũ giữ nguyên làm lịch sử.
/// Ngày kết thúc kỳ là ngày cuối thuộc kỳ (bao gồm).
/// </summary>
public sealed partial class AttendancePeriod
{
    private static readonly StateMachine<AttendancePeriodStatus> Transitions = new StateMachine<AttendancePeriodStatus>("TIME_PERIOD")
        .Allow(AttendancePeriodStatus.Open, AttendancePeriodStatus.Locked)
        .Allow(AttendancePeriodStatus.Locked, AttendancePeriodStatus.Superseded);

    public static AttendancePeriod Create(Guid companyId, string code, DateOnly start, DateOnly end)
    {
        Guard.Against(end < start, TimeErrors.PeriodRangeInvalid);
        return new AttendancePeriod
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            Code = Guard.Required(code, "code", 30),
            StartDate = start,
            EndDate = end,
            VersionNumber = 1,
            Status = AttendancePeriodStatus.Open,
        };
    }

    public bool IsOpen => Status == AttendancePeriodStatus.Open;

    public bool Contains(DateOnly date) => date >= StartDate && date <= EndDate;

    public bool Overlaps(DateOnly start, DateOnly end) => start <= EndDate && StartDate <= end;

    public void EnsureOpen() => Guard.Against(!IsOpen, TimeErrors.PeriodNotOpen);

    public void Lock() => Status = Transitions.Move(Status, AttendancePeriodStatus.Locked);

    /// <summary>Mở khóa: phiên bản này Superseded, trả phiên bản mới (Open) cùng mã và khoảng ngày.</summary>
    public AttendancePeriod NextVersion()
    {
        Status = Transitions.Move(Status, AttendancePeriodStatus.Superseded);
        return new AttendancePeriod
        {
            CompanyId = CompanyId, Code = Code, StartDate = StartDate, EndDate = EndDate, VersionNumber = VersionNumber + 1,
            Status = AttendancePeriodStatus.Open,
        };
    }
}
