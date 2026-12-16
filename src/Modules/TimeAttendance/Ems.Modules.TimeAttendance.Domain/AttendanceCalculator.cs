namespace Ems.Modules.TimeAttendance.Domain;

/// <summary>Khoảng [Start, End) của một ca vào ngày công (ca qua đêm: End ở ngày hôm sau, vẫn thuộc ngày bắt đầu).</summary>
public sealed record ShiftWindow(DateOnly WorkDate, DateTimeOffset Start, DateTimeOffset End, int BreakMinutes)
{
    public int DurationMinutes => (int)(End - Start).TotalMinutes;
}

/// <summary>
/// Bộ quy tắc tính công có phiên bản (D10 – chốt 2026-11-11, tham số trong cấu hình "Attendance:RuleSets").
/// <paramref name="MatchBeforeMinutes"/>/<paramref name="MatchAfterMinutes"/>: lượt trong [đầu ca − trước, cuối ca + sau) được ghép vào ca.
/// <paramref name="LateGraceMinutes"/>/<paramref name="EarlyGraceMinutes"/>: đi muộn/về sớm không quá số phút này vẫn tính Present.
/// </summary>
public sealed record AttendanceRuleSet(string Version, DateOnly EffectiveFrom, int MatchBeforeMinutes, int MatchAfterMinutes,
    int LateGraceMinutes, int EarlyGraceMinutes)
{
    public const string Manual = "MANUAL";

    /// <summary>Phiên bản áp dụng cho ngày công: hiệu lực gần nhất không sau ngày đó.</summary>
    public static AttendanceRuleSet? For(IEnumerable<AttendanceRuleSet> sets, DateOnly workDate) =>
        sets.Where(s => s.EffectiveFrom <= workDate).MaxBy(s => s.EffectiveFrom);
}

/// <summary>Giá trị đề nghị điều chỉnh (Attendance_Adjustment_Proposed_Value) – trường null = không đổi.</summary>
public sealed record AdjustmentValue(int? WorkedMinutes, int? ApprovedOvertimeMinutes, AttendanceStatus? Status);

/// <summary>Kết quả ngày công; phút muộn/sớm và giờ ngoài ca không có cột trong sổ 06 – tính lại khi xem/báo cáo.</summary>
public sealed record DayResult(AttendanceStatus Status, int WorkedMinutes, int ApprovedOvertimeMinutes, int LateMinutes, int EarlyMinutes,
    int OutsideShiftMinutes, IReadOnlyList<DateTimeOffset> Punches);

/// <summary>
/// Tính công ngày (FR-TIME-001, 003, 005; BR-TIME-01, 02; UAT-X-020). Hàm thuần: cùng lượt gốc, phân ca, đơn nghỉ đã duyệt, giải trình đã duyệt
/// và cùng phiên bản quy tắc → cùng kết quả (FR-TIME-003).
/// <list type="bullet">
/// <item>Ghép lượt theo ca, không theo ngày máy chủ: lượt thuộc ca có cửa sổ chứa nó; nếu hai ca liền nhau cùng chứa thì thuộc ca gần hơn.</item>
/// <item>Giờ công = phần giao [lượt đầu, lượt cuối) với ca, trừ nghỉ giữa ca (không trừ quá phần giao). Có mặt ngoài ca chỉ để báo cáo,
///   không thành làm thêm được tính lương (FR-TIME-005, AC02).</item>
/// <item>Nghỉ đã duyệt phủ cả ca → Leave; phủ đầu/cuối ca → mốc muộn/sớm dời theo phần nghỉ.</item>
/// <item>Không lượt → Absent; một lượt → Incomplete; muộn/sớm vượt ân hạn → Late_Or_Early; còn lại Present.</item>
/// <item>Giải trình đã duyệt áp sau cùng theo thứ tự duyệt; giờ làm thêm được duyệt chỉ đến từ giải trình (FR-TIME-005).</item>
/// </list>
/// </summary>
public static class AttendanceCalculator
{
    /// <summary>Chia lượt cho các ca của một nhân viên (đã sắp xếp hay không đều được).</summary>
    public static IReadOnlyDictionary<ShiftWindow, List<DateTimeOffset>> MatchPunches(IReadOnlyCollection<ShiftWindow> shifts,
        IEnumerable<DateTimeOffset> punches, AttendanceRuleSet rules, int? adjacentGapMinutes = null)
    {
        var result = shifts.ToDictionary(s => s, _ => new List<DateTimeOffset>());
        foreach (var punch in punches)
        {
            var owner = shifts
                .Where(s => punch >= s.Start.AddMinutes(-rules.MatchBeforeMinutes) && punch < s.End.AddMinutes(rules.MatchAfterMinutes))
                .OrderBy(s => Distance(s, punch)).ThenBy(s => s.Start)
                .FirstOrDefault();
            if (owner is not null) result[owner].Add(punch);
        }
        foreach (var list in result.Values) list.Sort();
        if (adjacentGapMinutes is { } gap) ShareBoundaryPunches(result, gap);
        return result;
    }

    /// <summary>
    /// Ca sát nhau (chốt 2026-12-11): ca sau bắt đầu không quá <paramref name="gap"/> phút sau khi ca trước kết thúc. Lượt trong vùng ranh giới
    /// [hết ca trước − m, đầu ca sau + m) (m = max(gap, 30)): một lượt → vừa là giờ ra ca trước vừa là giờ vào ca sau; từ hai lượt → lượt sớm nhất
    /// thuộc ca trước (giờ ra), lượt muộn nhất thuộc ca sau (giờ vào), lượt ở giữa thuộc ca trước.
    /// </summary>
    private static void ShareBoundaryPunches(Dictionary<ShiftWindow, List<DateTimeOffset>> result, int gap)
    {
        var ordered = result.Keys.OrderBy(s => s.Start).ToList();
        var margin = Math.Max(gap, 30);
        for (var i = 0; i + 1 < ordered.Count; i++)
        {
            var (earlier, later) = (ordered[i], ordered[i + 1]);
            var between = (later.Start - earlier.End).TotalMinutes;
            if (between < 0 || between > gap) continue;
            var (zoneFrom, zoneTo) = (earlier.End.AddMinutes(-margin), later.Start.AddMinutes(margin));
            bool InZone(DateTimeOffset p) => p >= zoneFrom && p < zoneTo;
            var zone = result[earlier].Concat(result[later]).Where(InZone).Distinct().Order().ToList();
            if (zone.Count == 0) continue;
            result[earlier].RemoveAll(InZone);
            result[later].RemoveAll(InZone);
            if (zone.Count == 1)
            {
                result[earlier].Add(zone[0]);
                result[later].Add(zone[0]);
            }
            else
            {
                result[earlier].AddRange(zone.Take(zone.Count - 1));
                result[later].Add(zone[^1]);
            }
            result[earlier].Sort();
            result[later].Sort();
        }
    }

    public static DayResult Calculate(ShiftWindow shift, IReadOnlyList<DateTimeOffset> punches, IReadOnlyCollection<(DateTimeOffset From, DateTimeOffset To)> leaves,
        AttendanceRuleSet rules, IEnumerable<AdjustmentValue> approvedAdjustments)
    {
        var sorted = punches.Order().ToList();

        // Nghỉ đã duyệt: dời mốc đầu/cuối dự kiến theo phần nghỉ phủ liên tục từ đầu/cuối ca.
        var expectedStart = shift.Start;
        var expectedEnd = shift.End;
        foreach (var (from, to) in leaves.OrderBy(l => l.From))
            if (from <= expectedStart && to > expectedStart) expectedStart = to < shift.End ? to : shift.End;
        foreach (var (from, to) in leaves.OrderByDescending(l => l.To))
            if (to >= expectedEnd && from < expectedEnd) expectedEnd = from > shift.Start ? from : shift.Start;
        var fullyOnLeave = expectedStart >= expectedEnd;

        int worked = 0, late = 0, early = 0, outside = 0;
        AttendanceStatus status;
        if (fullyOnLeave) status = AttendanceStatus.Leave;
        else if (sorted.Count == 0) status = AttendanceStatus.Absent;
        else if (sorted.Count == 1) status = AttendanceStatus.Incomplete;
        else
        {
            var (first, last) = (sorted[0], sorted[^1]);
            var overlap = Minutes(Max(first, shift.Start), Min(last, shift.End));
            worked = Math.Max(0, overlap - Math.Min(shift.BreakMinutes, overlap));
            outside = Math.Max(0, Minutes(first, last) - overlap);
            late = Math.Max(0, Minutes(expectedStart, first));
            early = Math.Max(0, Minutes(last, expectedEnd));
            status = late > rules.LateGraceMinutes || early > rules.EarlyGraceMinutes ? AttendanceStatus.Late_Or_Early : AttendanceStatus.Present;
        }

        var overtime = 0;
        foreach (var adjustment in approvedAdjustments)
        {
            if (adjustment.WorkedMinutes is { } w) worked = w;
            if (adjustment.ApprovedOvertimeMinutes is { } o) overtime = o;
            if (adjustment.Status is { } s) status = s;
        }
        return new DayResult(status, worked, overtime, late, early, outside, sorted);
    }

    /// <summary>
    /// Số ngày nghỉ của một khoảng (FR-TIME-004, chốt 2026-11-11): Σ phần giao với từng ca đã phân / thời lượng ca (nửa ca = 0,5 ngày).
    /// </summary>
    public static decimal LeaveDays(DateTimeOffset from, DateTimeOffset to, IEnumerable<ShiftWindow> shifts) =>
        Math.Round(shifts.Sum(s => (decimal)Minutes(Max(from, s.Start), Min(to, s.End)) / s.DurationMinutes), 2);

    private static double Distance(ShiftWindow s, DateTimeOffset t) =>
        t < s.Start ? (s.Start - t).TotalMinutes : t >= s.End ? (t - s.End).TotalMinutes : 0;

    private static int Minutes(DateTimeOffset from, DateTimeOffset to) => to > from ? (int)(to - from).TotalMinutes : 0;

    private static DateTimeOffset Max(DateTimeOffset a, DateTimeOffset b) => a > b ? a : b;

    private static DateTimeOffset Min(DateTimeOffset a, DateTimeOffset b) => a < b ? a : b;
}
