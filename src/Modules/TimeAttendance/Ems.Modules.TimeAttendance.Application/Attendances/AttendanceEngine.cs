using Ems.BuildingBlocks.Application.Security;
using Ems.Modules.TimeAttendance.Domain;
using Ems.SharedKernel.Time;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Ems.Modules.TimeAttendance.Application.Attendances;

/// <summary>
/// Kết quả đánh giá một ngày công: ca chính (<see cref="Assignment"/>, <see cref="Window"/>) + ca bổ sung cùng ngày (<see cref="Extras"/>, chốt
/// 2026-12-11). <see cref="Result"/> là kết quả đã gộp của cả ngày.
/// </summary>
internal sealed record ShiftEvaluation(ShiftAssignment Assignment, ShiftWindow Window, AttendanceRuleSet Rules, DayResult Result)
{
    public WorkShiftSettingKind Kind { get; init; } = WorkShiftSettingKind.Work;

    public string ShiftCode { get; init; } = string.Empty;

    /// <summary>Ca bổ sung của ngày, mỗi ca với kết quả riêng của ca đó.</summary>
    public IReadOnlyList<ShiftEvaluation> Extras { get; init; } = [];

    public ExtraShiftTotals Totals { get; init; } = ExtraShiftTotals.None;

    /// <summary>Ca chính rồi các ca bổ sung.</summary>
    public IEnumerable<ShiftEvaluation> AllShifts => Extras.Prepend(this);
}

/// <summary>
/// Nạp dữ liệu và chạy <see cref="AttendanceCalculator"/> cho một phiên bản kỳ công (FR-TIME-003). Dữ liệu đầu vào: phân ca Planned trong kỳ,
/// lượt gốc của nhân viên (gồm cả ca liền trước/sau kỳ để chia lượt đúng ca qua đêm – UAT-X-020), đơn nghỉ đã duyệt, giải trình đã duyệt của
/// cùng nhân viên – ngày ở mọi phiên bản cùng mã kỳ (mở khóa không làm mất điều chỉnh). Công đã có giữ phiên bản quy tắc đã ghi.
/// </summary>
internal sealed class AttendanceEngine(ITimeDbContext db, ICurrentUser currentUser, IOptions<TimeOptions> options)
{
    public async Task<IReadOnlyList<ShiftEvaluation>> EvaluateAsync(AttendancePeriod period, IReadOnlyCollection<Guid>? employees,
        IReadOnlyCollection<DateOnly>? dates, CancellationToken cancellationToken)
    {
        var existing = await db.Attendances.AsNoTracking().Where(x => x.PeriodId == period.Id)
            .Select(x => new { x.EmployeeId, x.WorkDate, x.RuleVersion }).ToListAsync(cancellationToken);
        var versionOf = existing.ToDictionary(x => (x.EmployeeId, x.WorkDate), x => x.RuleVersion);
        return await EvaluateRangeAsync(period.StartDate, period.EndDate, employees, dates, versionOf, period.Code, cancellationToken);
    }

    /// <summary>
    /// Tạm tính (2026-12-11, chỉ hiển thị – không lưu, không vào lương): cùng bộ tính cho khoảng ngày chưa thuộc kỳ đã tính, theo quy tắc hiệu lực
    /// của từng ngày; chưa có ngày công nên không có giải trình.
    /// </summary>
    public Task<IReadOnlyList<ShiftEvaluation>> PreviewAsync(DateOnly from, DateOnly to, IReadOnlyCollection<Guid>? employees,
        IReadOnlyCollection<DateOnly>? dates, CancellationToken cancellationToken) =>
        EvaluateRangeAsync(from, to, employees, dates, new Dictionary<(Guid, DateOnly), string>(), null, cancellationToken);

    private async Task<IReadOnlyList<ShiftEvaluation>> EvaluateRangeAsync(DateOnly start, DateOnly end, IReadOnlyCollection<Guid>? employees,
        IReadOnlyCollection<DateOnly>? dates, IReadOnlyDictionary<(Guid, DateOnly), string> versionOf, string? periodCode, CancellationToken cancellationToken)
    {
        var ruleSets = options.Value.EffectiveRuleSets;
        var (firstDay, lastDay) = (start.AddDays(-1), end.AddDays(1));
        var assignments = await (from a in db.ShiftAssignments.AsNoTracking()
                                 join s in db.WorkShifts.AsNoTracking() on a.WorkShiftId equals s.Id
                                 where a.Status == ShiftAssignmentStatus.Planned && a.WorkDate >= firstDay && a.WorkDate <= lastDay
                                       && (employees == null || employees.Contains(a.EmployeeId))
                                 select new { a, s }).ToListAsync(cancellationToken);
        if (assignments.Count == 0) return [];
        var shiftIds = assignments.Select(x => x.s.Id).Distinct().ToList();
        var kinds = await db.WorkShiftSettings.AsNoTracking().Where(k => shiftIds.Contains(k.WorkShiftId))
            .ToDictionaryAsync(k => k.WorkShiftId, k => k.Kind, cancellationToken);

        var adjustments = periodCode is null ? []
            : await ApprovedAdjustmentsAsync(periodCode, assignments.Select(x => x.a.EmployeeId).Distinct().ToList(), cancellationToken);

        var output = new List<ShiftEvaluation>();
        foreach (var group in assignments.GroupBy(x => x.a.EmployeeId))
        {
            var windows = group.Select(x => (x.a, Window: x.s.WindowOn(x.a.WorkDate))).ToList();
            var maxBefore = ruleSets.Max(r => r.MatchBeforeMinutes);
            var maxAfter = ruleSets.Max(r => r.MatchAfterMinutes);
            var rangeFrom = windows.Min(w => w.Window.Start).AddMinutes(-maxBefore);
            var rangeTo = windows.Max(w => w.Window.End).AddMinutes(maxAfter);
            var punches = await db.AttendanceRaws.AsNoTracking()
                .Where(r => r.EmployeeId == group.Key && r.OccurredAt >= rangeFrom && r.OccurredAt < rangeTo)
                .Select(r => r.OccurredAt).ToListAsync(cancellationToken);
            var leaves = await db.LeaveRequests.AsNoTracking()
                .Where(l => l.EmployeeId == group.Key && l.Status == LeaveRequestStatus.Approved && l.StartAt < rangeTo && l.EndAt > rangeFrom)
                .Select(l => new { l.StartAt, l.EndAt }).ToListAsync(cancellationToken);

            var codeOf = group.ToDictionary(x => x.a.Id, x => x.s.Code);
            var kindOf = group.ToDictionary(x => x.a.Id, x => kinds.TryGetValue(x.s.Id, out var k) ? k : WorkShiftSettingKind.Work);
            var leaveRanges = leaves.Select(l => (l.StartAt, l.EndAt)).ToList();
            foreach (var day in windows.Where(w => w.a.WorkDate >= start && w.a.WorkDate <= end && (dates is null || dates.Contains(w.a.WorkDate)))
                         .GroupBy(w => w.a.WorkDate))
            {
                var rules = versionOf.TryGetValue((group.Key, day.Key), out var stored)
                    ? ruleSets.FirstOrDefault(r => r.Version == stored)
                    : AttendanceRuleSet.For(ruleSets, day.Key);
                if (rules is null) continue; // công nhập tay hoặc phiên bản quy tắc không còn trong cấu hình: không tính lại
                var matched = AttendanceCalculator.MatchPunches(windows.Select(w => w.Window).ToList(), punches, rules,
                    options.Value.AdjacentShiftGapMinutes);
                var values = adjustments.TryGetValue((group.Key, day.Key), out var found) ? found : [];
                var shifts = day.ToList();
                var primaryIndex = ShiftPlanning.PrimaryIndex(shifts.Select(x => (kindOf[x.a.Id], x.Window)).ToList());
                ShiftEvaluation Evaluate((ShiftAssignment a, ShiftWindow Window) x, IEnumerable<AdjustmentValue> applied) =>
                    new(x.a, x.Window, rules, AttendanceCalculator.Calculate(x.Window, matched[x.Window], leaveRanges, rules, applied))
                    { Kind = kindOf[x.a.Id], ShiftCode = codeOf[x.a.Id] };
                var primary = Evaluate(shifts[primaryIndex], values);
                var extras = shifts.Where((_, i) => i != primaryIndex).OrderBy(x => x.Window.Start).Select(x => Evaluate(x, [])).ToList();
                var (combined, totals) = DayCombiner.Combine(new DayCombiner.ShiftResult(primary.Kind, primary.ShiftCode, primary.Result),
                    extras.Select(e => new DayCombiner.ShiftResult(e.Kind, e.ShiftCode, e.Result)).ToList(),
                    values.Any(v => v.ApprovedOvertimeMinutes is not null));
                output.Add(primary with { Result = combined, Extras = extras, Totals = totals });
            }
        }
        return output;
    }

    /// <summary>Tính (tạo mới hoặc tính lại) công trong kỳ đang mở; công nhập tay giữ nguyên. Người gọi SaveChanges.</summary>
    public async Task<(int Created, int Recalculated, int Skipped)> CalculateAsync(AttendancePeriod period, IReadOnlyCollection<Guid>? employees,
        IReadOnlyCollection<DateOnly>? dates, CancellationToken cancellationToken)
    {
        period.EnsureOpen();
        var evaluations = await EvaluateAsync(period, employees, dates, cancellationToken);
        var keys = evaluations.Select(e => e.Assignment.EmployeeId).Distinct().ToList();
        var rows = await db.Attendances.Where(a => a.PeriodId == period.Id && keys.Contains(a.EmployeeId)).ToListAsync(cancellationToken);
        var rowIds = rows.Select(r => r.Id).ToList();
        var extraRows = await db.AttendanceExtraShifts.Where(x => rowIds.Contains(x.AttendanceId)).ToDictionaryAsync(x => x.AttendanceId, cancellationToken);
        int created = 0, recalculated = 0, skipped = 0;
        foreach (var evaluation in evaluations)
        {
            var row = rows.FirstOrDefault(r => r.EmployeeId == evaluation.Assignment.EmployeeId && r.WorkDate == evaluation.Assignment.WorkDate);
            if (row is null)
            {
                row = Attendance.CreateCalculated(currentUser.CompanyId, evaluation.Assignment.EmployeeId, evaluation.Assignment.Id,
                    period.Id, evaluation.Assignment.WorkDate, evaluation.Rules.Version, evaluation.Result);
                db.Attendances.Add(row);
                created++;
            }
            else if (row.IsManual)
            {
                skipped++;
                continue;
            }
            else
            {
                row.Apply(evaluation.Rules.Version, evaluation.Result);
                recalculated++;
            }
            // Ca bổ sung (chốt 2026-12-11): bảng mở rộng 1–1; ngày không còn ca bổ sung thì đưa về 0 (không xóa).
            if (extraRows.TryGetValue(row.Id, out var extra)) extra.Apply(evaluation.Totals);
            else if (!evaluation.Totals.IsEmpty) db.AttendanceExtraShifts.Add(AttendanceExtraShift.Create(currentUser.CompanyId, row.Id, evaluation.Totals));
        }
        return (created, recalculated, skipped);
    }

    /// <summary>Tính lại các ngày bị ảnh hưởng (đơn nghỉ/giải trình vừa duyệt) trong các kỳ đang mở chứa ngày đó.</summary>
    public async Task RecalculateDatesAsync(Guid employeeId, IReadOnlyCollection<DateOnly> dates, CancellationToken cancellationToken)
    {
        if (dates.Count == 0) return;
        var (min, max) = (dates.Min(), dates.Max());
        var periods = await db.AttendancePeriods.Where(p => p.Status == AttendancePeriodStatus.Open && p.StartDate <= max && p.EndDate >= min)
            .ToListAsync(cancellationToken);
        foreach (var period in periods)
            await CalculateAsync(period, [employeeId], dates.Where(period.Contains).ToList(), cancellationToken);
    }

    /// <summary>Ngày (giờ Việt Nam) có ca bị khoảng [from, to) chạm tới – kể cả ca qua đêm bắt đầu hôm trước.</summary>
    public static IReadOnlyList<DateOnly> DatesTouched(DateTimeOffset from, DateTimeOffset to)
    {
        var first = EmsTime.ToLocalDate(from).AddDays(-1);
        var last = EmsTime.ToLocalDate(to.AddTicks(-1));
        return Enumerable.Range(0, last.DayNumber - first.DayNumber + 1).Select(first.AddDays).ToList();
    }

    private async Task<Dictionary<(Guid, DateOnly), List<AdjustmentValue>>> ApprovedAdjustmentsAsync(string periodCode, List<Guid> employees,
        CancellationToken cancellationToken)
    {
        var rows = await (from adj in db.AttendanceAdjustments.AsNoTracking()
                          join att in db.Attendances.AsNoTracking() on adj.AttendanceId equals att.Id
                          join p in db.AttendancePeriods.AsNoTracking() on att.PeriodId equals p.Id
                          where adj.Status == AttendanceAdjustmentStatus.Approved && p.Code == periodCode && employees.Contains(att.EmployeeId)
                          select new { att.EmployeeId, att.WorkDate, adj.ProposedValue, At = adj.UpdatedAt ?? adj.CreatedAt, adj })
            .ToListAsync(cancellationToken);
        return rows.OrderBy(r => r.At).GroupBy(r => (r.EmployeeId, r.WorkDate))
            .ToDictionary(g => g.Key, g => g.Select(r => r.adj.Value).ToList());
    }
}
