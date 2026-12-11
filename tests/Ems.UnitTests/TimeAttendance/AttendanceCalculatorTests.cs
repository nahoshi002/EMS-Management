using Ems.Modules.TimeAttendance.Domain;

namespace Ems.UnitTests.TimeAttendance;

/// <summary>Bộ tính công thuần (FR-TIME-001, 003, 005; BR-TIME-01, 02; UAT-X-020; thiết kế NAH M07). Giờ Việt Nam = UTC+7.</summary>
public sealed class AttendanceCalculatorTests
{
    private static readonly TimeSpan Vn = TimeSpan.FromHours(7);
    private static readonly AttendanceRuleSet Rules = new("TIME-1", new DateOnly(2000, 1, 1), 240, 240, 5, 5);

    private static DateTimeOffset T(int day, int hour, int minute = 0) => new(2026, 11, day, hour, minute, 0, Vn);

    private static readonly WorkShift Day = WorkShift.Create(Guid.NewGuid(), "HC", "Hành chính", new TimeOnly(8, 0), new TimeOnly(17, 0), false, 60);
    private static readonly WorkShift Night = WorkShift.Create(Guid.NewGuid(), "DEM", "Ca đêm", new TimeOnly(22, 0), new TimeOnly(6, 0), true, 30);

    private static DayResult Calc(ShiftWindow shift, IEnumerable<DateTimeOffset> punches, IReadOnlyCollection<(DateTimeOffset, DateTimeOffset)>? leaves = null,
        params AdjustmentValue[] adjustments) =>
        AttendanceCalculator.Calculate(shift, punches.ToList(), leaves ?? [], Rules, adjustments);

    [Fact]
    public void FR_TIME_001_shift_type_must_match_times()
    {
        Assert.Throws<Ems.SharedKernel.Domain.DomainException>(() =>
            WorkShift.Create(Guid.NewGuid(), "X", "X", new TimeOnly(22, 0), new TimeOnly(6, 0), false, 0));
        Assert.Throws<Ems.SharedKernel.Domain.DomainException>(() =>
            WorkShift.Create(Guid.NewGuid(), "X", "X", new TimeOnly(8, 0), new TimeOnly(17, 0), true, 0));
        Assert.Equal(480, Night.DurationMinutes);
    }

    [Fact]
    public void UAT_X_020_overnight_shift_pairs_punches_across_midnight_into_one_shift_of_start_date()
    {
        var shift = Night.WindowOn(new DateOnly(2026, 11, 10));
        Assert.Equal((T(10, 22), T(11, 6)), (shift.Start, shift.End));

        var result = Calc(shift, [T(10, 21, 55), T(11, 6, 2)]);

        Assert.Equal(AttendanceStatus.Present, result.Status);
        Assert.Equal(480 - 30, result.WorkedMinutes);
        Assert.Equal(7, result.OutsideShiftMinutes); // 5 phút trước + 2 phút sau ca: chỉ báo cáo
    }

    [Fact]
    public void Punches_between_adjacent_shifts_go_to_the_nearest_shift_not_the_server_day()
    {
        var night = Night.WindowOn(new DateOnly(2026, 11, 10));
        var morning = Day.WindowOn(new DateOnly(2026, 11, 11));

        var matched = AttendanceCalculator.MatchPunches([night, morning], [T(10, 21, 58), T(11, 6, 1), T(11, 7, 55), T(11, 17, 5)], Rules);

        Assert.Equal([T(10, 21, 58), T(11, 6, 1)], matched[night]);
        Assert.Equal([T(11, 7, 55), T(11, 17, 5)], matched[morning]);
    }

    [Fact]
    public void FR_TIME_003_late_beyond_grace_is_flagged_and_within_grace_is_present()
    {
        var shift = Day.WindowOn(new DateOnly(2026, 11, 10));

        var late = Calc(shift, [T(10, 8, 20), T(10, 17, 0)]);
        Assert.Equal((AttendanceStatus.Late_Or_Early, 20, 0), (late.Status, late.LateMinutes, late.EarlyMinutes));
        Assert.Equal(520 - 60, late.WorkedMinutes);

        Assert.Equal(AttendanceStatus.Present, Calc(shift, [T(10, 8, 4), T(10, 16, 56)]).Status);
        Assert.Equal(AttendanceStatus.Incomplete, Calc(shift, [T(10, 8, 0)]).Status);
        Assert.Equal(AttendanceStatus.Absent, Calc(shift, []).Status);
    }

    [Fact]
    public void FR_TIME_005_presence_outside_shift_is_not_overtime()
    {
        var result = Calc(Day.WindowOn(new DateOnly(2026, 11, 10)), [T(10, 7, 0), T(10, 19, 0)]);

        Assert.Equal(540 - 60, result.WorkedMinutes);
        Assert.Equal(180, result.OutsideShiftMinutes);
        Assert.Equal(0, result.ApprovedOvertimeMinutes);
    }

    [Fact]
    public void FR_TIME_006_approved_adjustments_apply_last_and_give_overtime()
    {
        var result = Calc(Day.WindowOn(new DateOnly(2026, 11, 10)), [T(10, 8, 0)],
            null, new AdjustmentValue(480, null, AttendanceStatus.Present), new AdjustmentValue(null, 120, null));

        Assert.Equal((AttendanceStatus.Present, 480, 120), (result.Status, result.WorkedMinutes, result.ApprovedOvertimeMinutes));
    }

    [Fact]
    public void FR_TIME_004_leave_covering_shift_or_its_first_half()
    {
        var shift = Day.WindowOn(new DateOnly(2026, 11, 10));
        Assert.Equal(AttendanceStatus.Leave, Calc(shift, [], [(T(10, 0), T(11, 0))]).Status);

        var halfDay = Calc(shift, [T(10, 12, 30), T(10, 17, 0)], [(T(10, 8), T(10, 12, 30))]);
        Assert.Equal((AttendanceStatus.Present, 0), (halfDay.Status, halfDay.LateMinutes));

        Assert.Equal(0.5m, AttendanceCalculator.LeaveDays(T(10, 8), T(10, 12, 30), [shift]));
        Assert.Equal(1m, AttendanceCalculator.LeaveDays(T(10, 0), T(11, 0), [shift]));
    }

    [Fact]
    public void Rule_version_is_chosen_by_work_date()
    {
        var sets = new[] { Rules, Rules with { Version = "TIME-2", EffectiveFrom = new DateOnly(2026, 11, 5) } };
        Assert.Equal("TIME-1", AttendanceRuleSet.For(sets, new DateOnly(2026, 11, 4))!.Version);
        Assert.Equal("TIME-2", AttendanceRuleSet.For(sets, new DateOnly(2026, 11, 5))!.Version);
    }

    // ---- Ca sát nhau / ca bổ sung (chốt 2026-12-11) ----

    private static readonly WorkShift Extra = WorkShift.Create(Guid.NewGuid(), "LT", "Làm thêm", new TimeOnly(17, 20), new TimeOnly(20, 0), false, 0);

    [Fact]
    public void Adjacent_shifts_share_a_single_boundary_punch_and_split_two_boundary_punches()
    {
        var main = Day.WindowOn(new DateOnly(2026, 11, 2));
        var extra = Extra.WindowOn(new DateOnly(2026, 11, 2)); // bắt đầu 20 phút sau khi ca chính kết thúc

        var one = AttendanceCalculator.MatchPunches([main, extra], [T(2, 8), T(2, 17, 10), T(2, 20)], Rules, 30);
        Assert.Equal([T(2, 8), T(2, 17, 10)], one[main]);
        Assert.Equal([T(2, 17, 10), T(2, 20)], one[extra]);

        var two = AttendanceCalculator.MatchPunches([main, extra], [T(2, 8), T(2, 17, 25), T(2, 17, 2), T(2, 20)], Rules, 30);
        Assert.Equal([T(2, 8), T(2, 17, 2)], two[main]);
        Assert.Equal([T(2, 17, 25), T(2, 20)], two[extra]);

        // Cách nhau quá ngưỡng cấu hình → ghép theo ca gần nhất như trước (cách đều thì ca sớm hơn), không dùng chung.
        var apart = AttendanceCalculator.MatchPunches([main, extra], [T(2, 8), T(2, 17, 10), T(2, 20)], Rules, 10);
        Assert.Equal([T(2, 8), T(2, 17, 10)], apart[main]);
        Assert.Equal([T(2, 20)], apart[extra]);
    }

    [Fact]
    public void Day_combiner_keeps_main_shift_status_adds_overtime_minutes_unless_an_approved_adjustment_set_overtime()
    {
        DayResult R(AttendanceStatus status, int worked, int overtime = 0) => new(status, worked, overtime, 0, 0, 0, []);
        var main = new DayCombiner.ShiftResult(WorkShiftSettingKind.Work, "HC", R(AttendanceStatus.Present, 480));
        var ot = new DayCombiner.ShiftResult(WorkShiftSettingKind.Overtime, "LT", R(AttendanceStatus.Present, 150));
        var duty = new DayCombiner.ShiftResult(WorkShiftSettingKind.Duty, "TR", R(AttendanceStatus.Absent, 0));

        var (day, totals) = DayCombiner.Combine(main, [ot, duty], overtimeAdjusted: false);
        Assert.Equal((AttendanceStatus.Present, 480, 150), (day.Status, day.WorkedMinutes, day.ApprovedOvertimeMinutes));
        Assert.Equal((0, 0, 150, false, "LT, TR"), (totals.DutyCount, totals.DutyMinutes, totals.OvertimeMinutes, totals.OvertimeOnly, totals.Codes));

        var adjusted = main with { Result = R(AttendanceStatus.Present, 480, 60) };
        Assert.Equal(60, DayCombiner.Combine(adjusted, [ot], overtimeAdjusted: true).Day.ApprovedOvertimeMinutes);

        var (onlyOt, onlyTotals) = DayCombiner.Combine(ot, [], overtimeAdjusted: false);
        Assert.Equal((0, 150, true), (onlyOt.WorkedMinutes, onlyOt.ApprovedOvertimeMinutes, onlyTotals.OvertimeOnly));
        Assert.Equal(0, ShiftPlanning.PrimaryIndex([(WorkShiftSettingKind.Overtime, Extra.WindowOn(new DateOnly(2026, 11, 2))),
            (WorkShiftSettingKind.Work, Day.WindowOn(new DateOnly(2026, 11, 2)))]) - 1);
    }
}
