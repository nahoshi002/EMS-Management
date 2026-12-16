
using Ems.SharedKernel.Domain;
using Ems.SharedKernel.Results;

namespace Ems.Modules.TimeAttendance.Domain;

/// <summary>Một ca đã phân (hoặc sắp phân) của một nhân viên, dùng để kiểm trùng.</summary>
public sealed record ShiftSlot(DateOnly WorkDate, ShiftWindow Window, WorkShiftSettingKind Kind);

/// <summary>
/// Ca chính và ca bổ sung (chốt 2026-12-11): mỗi ngày tối đa một ca chính (ca làm – <see cref="WorkShiftSettingKind.Work"/>), thêm được nhiều ca
/// làm thêm/trực cùng ngày; không ca nào của cùng nhân viên được chồng giờ nhau (kể cả ca qua đêm hôm trước).
/// </summary>
public static class ShiftPlanning
{
    public static bool IsExtra(WorkShiftSettingKind kind) => kind is WorkShiftSettingKind.Duty or WorkShiftSettingKind.Overtime;

    /// <summary>Lỗi nếu <paramref name="candidate"/> không xếp được cạnh các ca đã có; null = xếp được.</summary>
    public static Error? Conflict(ShiftSlot candidate, IEnumerable<ShiftSlot> existing)
    {
        foreach (var other in existing)
        {
            if (other.WorkDate == candidate.WorkDate && other.Kind == WorkShiftSettingKind.Work && candidate.Kind == WorkShiftSettingKind.Work)
                return TimeErrors.ShiftAssignmentExists;
            if (other.Window.Start < candidate.Window.End && candidate.Window.Start < other.Window.End) return TimeErrors.ShiftOverlap;
        }
        return null;
    }

    /// <summary>
    /// Ca dùng làm dòng công của ngày: ca làm nếu có, rồi ca trực, rồi ca làm thêm (ngày chỉ có ca làm thêm); cùng loại thì ca bắt đầu sớm hơn.
    /// </summary>
    public static int PrimaryIndex(IReadOnlyList<(WorkShiftSettingKind Kind, ShiftWindow Window)> shifts) =>
        shifts.Select((s, i) => (s, i))
            .OrderBy(x => x.s.Kind switch { WorkShiftSettingKind.Work => 0, WorkShiftSettingKind.Duty => 1, _ => 2 })
            .ThenBy(x => x.s.Window.Start).First().i;
}

/// <summary>Tổng ca bổ sung của một ngày công.</summary>
/// <param name="OvertimeOnly">Ngày chỉ có ca làm thêm: giờ có mặt là giờ làm thêm, không tính là ngày công hưởng lương.</param>
public sealed record ExtraShiftTotals(int DutyCount, int DutyMinutes, int OvertimeMinutes, bool OvertimeOnly, string? Codes)
{
    public static readonly ExtraShiftTotals None = new(0, 0, 0, false, null);

    public bool IsEmpty => DutyCount == 0 && DutyMinutes == 0 && OvertimeMinutes == 0 && !OvertimeOnly && Codes is null;
}

/// <summary>Kết quả từng ca của một ngày → một dòng công (chốt 2026-12-11).</summary>
public static class DayCombiner
{
    public sealed record ShiftResult(WorkShiftSettingKind Kind, string Code, DayResult Result);

    /// <summary>
    /// Ca chính quyết định trạng thái, giờ công, muộn/sớm; vắng ca bổ sung không làm ngày thành vắng. Giờ có mặt của ca làm thêm cộng vào giờ làm
    /// thêm được duyệt (phân ca bởi người có quyền = cho phép trước, không cần duyệt thêm); giải trình đã duyệt có ghi giờ làm thêm thì giữ đúng giá
    /// trị giải trình (<paramref name="overtimeAdjusted"/>). Ca trực ghi riêng số buổi và giờ trực. Ngày chỉ có ca làm thêm: giờ công = 0, toàn bộ là
    /// giờ làm thêm.
    /// </summary>
    public static (DayResult Day, ExtraShiftTotals Totals) Combine(ShiftResult primary, IReadOnlyList<ShiftResult> extras, bool overtimeAdjusted)
    {
        var all = extras.Prepend(primary).ToList();
        var duty = all.Where(s => s.Kind == WorkShiftSettingKind.Duty).ToList();
        var overtime = all.Where(s => s.Kind == WorkShiftSettingKind.Overtime).Sum(s => s.Result.WorkedMinutes);
        var overtimeOnly = primary.Kind == WorkShiftSettingKind.Overtime;
        var codes = extras.Count == 0 ? null : string.Join(", ", extras.Select(e => e.Code));
        var totals = new ExtraShiftTotals(duty.Count(s => s.Result.WorkedMinutes > 0), duty.Sum(s => s.Result.WorkedMinutes), overtime, overtimeOnly, codes);

        var day = primary.Result;
        var approvedOvertime = overtimeAdjusted ? day.ApprovedOvertimeMinutes : day.ApprovedOvertimeMinutes + overtime;
        var punches = all.SelectMany(s => s.Result.Punches).Distinct().Order().ToList();
        day = day with
        {
            WorkedMinutes = overtimeOnly ? 0 : day.WorkedMinutes, ApprovedOvertimeMinutes = approvedOvertime,
            OutsideShiftMinutes = extras.Count == 0 ? day.OutsideShiftMinutes : 0, Punches = punches,
        };
        return (day, totals);
    }
}

public sealed partial class AttendanceExtraShift
{
    public static AttendanceExtraShift Create(Guid companyId, Guid attendanceId, ExtraShiftTotals totals)
    {
        var row = new AttendanceExtraShift { CompanyId = Guard.Required(companyId, "companyId"), AttendanceId = Guard.Required(attendanceId, "attendanceId") };
        row.Apply(totals);
        return row;
    }

    public void Apply(ExtraShiftTotals totals)
    {
        (DutyCount, DutyMinutes, OvertimeMinutes, OvertimeOnly) = (totals.DutyCount, totals.DutyMinutes, totals.OvertimeMinutes, totals.OvertimeOnly);
        Codes = totals.Codes is null ? null : totals.Codes.Length > 200 ? totals.Codes[..200] : totals.Codes;
    }

    public ExtraShiftTotals Totals => new(DutyCount, DutyMinutes, OvertimeMinutes, OvertimeOnly, Codes);
}

public sealed partial class WorkSchedule
{
    public static WorkSchedule Create(Guid companyId, Guid employeeId, Guid rotationPatternId, DateOnly from, DateOnly? to)
    {
        Guard.Against(to is { } end && end < from, TimeErrors.WorkScheduleEndInvalid);
        return new WorkSchedule
        {
            CompanyId = Guard.Required(companyId, "companyId"), EmployeeId = Guard.Required(employeeId, "employeeId"),
            RotationPatternId = Guard.Required(rotationPatternId, "rotationPatternId"), EffectiveFrom = from, EffectiveTo = to,
            Status = WorkScheduleStatus.Active,
        };
    }

    /// <summary>Khoảng hiệu lực giao nhau (đến ngày trống = không thời hạn).</summary>
    public static bool Overlaps(DateOnly fromA, DateOnly? toA, DateOnly fromB, DateOnly? toB) =>
        fromA <= (toB ?? DateOnly.MaxValue) && fromB <= (toA ?? DateOnly.MaxValue);

    /// <summary>Kết thúc lịch: áp dụng đến hết ngày <paramref name="lastDay"/>; ngày trước ngày bắt đầu → lịch không còn ngày nào.</summary>
    public void End(DateOnly lastDay)
    {
        Guard.Against(Status == WorkScheduleStatus.Ended, TimeErrors.WorkScheduleEnded);
        Guard.Against(lastDay < EffectiveFrom.AddDays(-1), TimeErrors.WorkScheduleEndInvalid);
        EffectiveTo = EffectiveTo is { } current && current < lastDay ? current : lastDay;
        Status = WorkScheduleStatus.Ended;
    }

    public bool Covers(DateOnly date) => date >= EffectiveFrom && date <= (EffectiveTo ?? DateOnly.MaxValue);

    /// <summary>Chu kỳ tính từ thứ Hai của tuần bắt đầu áp dụng: mẫu 7 ngày → ngày đầu mẫu là thứ Hai.</summary>
    public DateOnly CycleStart => EffectiveFrom.AddDays(-(((int)EffectiveFrom.DayOfWeek + 6) % 7));
}
