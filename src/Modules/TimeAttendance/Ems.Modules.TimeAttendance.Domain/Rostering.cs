using System.Text.Json;
using Ems.SharedKernel.Domain;
using Ems.SharedKernel.Results;

namespace Ems.Modules.TimeAttendance.Domain;

// Phân ca bệnh viện (chốt 2026-11-14): mẫu xoay ca + lịch trực, định biên tối thiểu + ràng buộc cơ bản, tự động xếp ca đề xuất,
// bảng phân ca khoa/tháng Nháp → SYS → Công bố, đổi ca / nhờ trực thay có duyệt.

/// <summary>Thuộc tính phân ca của ca: ca làm/ca trực, ca đêm, nghỉ tối thiểu sau ca (0 = theo cấu hình chung).</summary>
public sealed partial class WorkShiftSetting
{
    public static WorkShiftSetting Create(Guid companyId, Guid workShiftId, WorkShiftSettingKind kind, bool isNight, int restAfterMinutes)
    {
        var setting = new WorkShiftSetting { CompanyId = Guard.Required(companyId, "companyId"), WorkShiftId = Guard.Required(workShiftId, "workShiftId") };
        setting.Update(kind, isNight, restAfterMinutes);
        return setting;
    }

    public void Update(WorkShiftSettingKind kind, bool isNight, int restAfterMinutes)
    {
        Guard.Against(restAfterMinutes is < 0 or > 4320, RosterErrors.RestInvalid);
        Kind = kind;
        IsNight = isNight;
        RestAfterMinutes = restAfterMinutes;
    }
}

/// <summary>Mẫu xoay ca: chu kỳ N ngày, mỗi ngày một mã ca hoặc null (nghỉ).</summary>
public sealed partial class RotationPattern
{
    public const int MaxCycleDays = 62;

    public static RotationPattern Create(Guid companyId, string code, string name, IReadOnlyList<string?> days)
    {
        var pattern = new RotationPattern { CompanyId = Guard.Required(companyId, "companyId"), Code = Guard.Required(code, "code", 30).Trim(),
            Status = RotationPatternStatus.Active };
        pattern.Update(name, days);
        return pattern;
    }

    public void Update(string name, IReadOnlyList<string?> days)
    {
        Guard.Against(days.Count is 0 or > MaxCycleDays, RosterErrors.PatternLengthInvalid);
        Guard.Against(days.All(d => string.IsNullOrWhiteSpace(d)), RosterErrors.PatternEmpty);
        Name = Guard.Required(name, "name", 200);
        Definition = JsonSerializer.Serialize(days.Select(d => string.IsNullOrWhiteSpace(d) ? null : d.Trim()).ToList());
    }

    public IReadOnlyList<string?> Days => JsonSerializer.Deserialize<List<string?>>(Definition) ?? [];

    public void SetActive(bool active) => Status = active ? RotationPatternStatus.Active : RotationPatternStatus.Inactive;

    /// <summary>Mã ca của ngày <paramref name="date"/> khi chu kỳ bắt đầu ở <paramref name="cycleStart"/> với độ lệch <paramref name="offset"/> ngày.</summary>
    public string? ShiftOn(DateOnly date, DateOnly cycleStart, int offset)
    {
        var days = Days;
        var index = ((date.DayNumber - cycleStart.DayNumber + offset) % days.Count + days.Count) % days.Count;
        return days[index];
    }
}

/// <summary>Định biên tối thiểu mỗi ca theo khoa (tùy chọn theo chức danh) trong các thứ áp dụng (1 = thứ Hai … 7 = Chủ nhật).</summary>
public sealed partial class StaffingRequirement
{
    public static StaffingRequirement Create(Guid companyId, Guid departmentId, Guid workShiftId, Guid? positionId, int minCount, string daysOfWeek)
    {
        var item = new StaffingRequirement
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            DepartmentId = Guard.Required(departmentId, "departmentId"),
            Status = StaffingRequirementStatus.Active,
        };
        item.Update(workShiftId, positionId, minCount, daysOfWeek);
        return item;
    }

    public void Update(Guid workShiftId, Guid? positionId, int minCount, string daysOfWeek)
    {
        Guard.Against(minCount is < 1 or > 500, RosterErrors.MinCountInvalid);
        var days = new string((daysOfWeek ?? "").Where(char.IsDigit).Distinct().OrderBy(c => c).ToArray());
        Guard.Against(days.Length == 0 || days.Any(c => c is < '1' or > '7'), RosterErrors.DaysInvalid);
        WorkShiftId = Guard.Required(workShiftId, "workShiftId");
        PositionId = positionId;
        MinCount = minCount;
        DaysOfWeek = days;
    }

    public void SetActive(bool active) => Status = active ? StaffingRequirementStatus.Active : StaffingRequirementStatus.Inactive;

    public bool AppliesOn(DateOnly date) => DaysOfWeek.Contains(IsoDay(date));

    public static char IsoDay(DateOnly date) => (char)('0' + (date.DayOfWeek == DayOfWeek.Sunday ? 7 : (int)date.DayOfWeek));
}

/// <summary>
/// Bảng phân ca khoa theo kỳ. <code>Draft ─trình→ Pending_Approval ─duyệt→ Published ; ─từ chối/trả→ Draft ; Draft ─hủy→ Cancelled</code>
/// Phiên bản mới (N+1) sao chép ô; duyệt xong bản trước Superseded và phân ca của bản trước được thay.
/// </summary>
public sealed partial class Roster
{
    public const int MaxDays = 62;

    private static readonly StateMachine<RosterStatus> Transitions = new StateMachine<RosterStatus>("TIME_ROSTER")
        .Allow(RosterStatus.Draft, RosterStatus.Pending_Approval, RosterStatus.Cancelled)
        .Allow(RosterStatus.Pending_Approval, RosterStatus.Published, RosterStatus.Draft)
        .Allow(RosterStatus.Published, RosterStatus.Superseded);

    public static Roster Create(Guid companyId, Guid departmentId, DateOnly start, DateOnly end, int versionNumber = 1, string? note = null)
    {
        Guard.Against(end < start || end.DayNumber - start.DayNumber + 1 > MaxDays, RosterErrors.RangeInvalid);
        return new Roster
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            DepartmentId = Guard.Required(departmentId, "departmentId"),
            StartDate = start,
            EndDate = end,
            VersionNumber = versionNumber,
            Note = Guard.Optional(note, "note", 1000),
            Status = RosterStatus.Draft,
        };
    }

    public bool IsDraft => Status == RosterStatus.Draft;

    public bool Contains(DateOnly date) => date >= StartDate && date <= EndDate;

    public void EnsureDraft() => Guard.Against(!IsDraft, RosterErrors.NotDraft);

    public void Submit() => Status = Transitions.Move(Status, RosterStatus.Pending_Approval);

    public void ReturnToDraft() => Status = Transitions.Move(Status, RosterStatus.Draft);

    public void Publish() => Status = Transitions.Move(Status, RosterStatus.Published);

    public void Supersede() => Status = Transitions.Move(Status, RosterStatus.Superseded);

    public void Cancel() => Status = Transitions.Move(Status, RosterStatus.Cancelled);

    public void AppendNote(string text)
    {
        var note = string.IsNullOrWhiteSpace(Note) ? text : $"{Note}\n{text}";
        Note = note.Length > 1000 ? note[..1000] : note;
    }
}

public sealed partial class RosterEntry
{
    public static RosterEntry Create(Guid companyId, Guid rosterId, Guid employeeId, DateOnly workDate, Guid workShiftId, RosterEntrySource source) =>
        new()
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            RosterId = Guard.Required(rosterId, "rosterId"),
            EmployeeId = Guard.Required(employeeId, "employeeId"),
            WorkDate = workDate,
            WorkShiftId = Guard.Required(workShiftId, "workShiftId"),
            Source = source,
            Status = RosterEntryStatus.Active,
        };

    public bool IsActive => Status == RosterEntryStatus.Active;

    /// <summary>Bỏ ô (không xóa cứng – AGENTS quy tắc 10).</summary>
    public void Remove() => Status = RosterEntryStatus.Removed;

    public void Change(Guid workShiftId, RosterEntrySource source)
    {
        WorkShiftId = Guard.Required(workShiftId, "workShiftId");
        Source = source;
    }

    public void LinkAssignment(Guid assignmentId) => ShiftAssignmentId = assignmentId;
}

/// <summary>
/// Đổi ca / làm thay. <code>Pending_Counterpart ─đồng nghiệp đồng ý→ Pending_Approval ─SYS duyệt→ Approved ; ─từ chối/trả→ Rejected</code>
/// Đồng nghiệp từ chối → Declined; người đề nghị hủy khi chưa duyệt → Cancelled.
/// </summary>
public sealed partial class ShiftSwapRequest
{
    private static readonly StateMachine<ShiftSwapRequestStatus> Transitions = new StateMachine<ShiftSwapRequestStatus>("TIME_SWAP")
        .Allow(ShiftSwapRequestStatus.Pending_Counterpart, ShiftSwapRequestStatus.Pending_Approval, ShiftSwapRequestStatus.Declined,
            ShiftSwapRequestStatus.Cancelled)
        .Allow(ShiftSwapRequestStatus.Pending_Approval, ShiftSwapRequestStatus.Approved, ShiftSwapRequestStatus.Rejected, ShiftSwapRequestStatus.Cancelled);

    public static ShiftSwapRequest Create(Guid companyId, ShiftSwapRequestType type, Guid requesterEmployeeId, Guid assignmentId, Guid counterpartEmployeeId,
        Guid? counterpartAssignmentId, string reason)
    {
        Guard.Against(requesterEmployeeId == counterpartEmployeeId, RosterErrors.SwapSelf);
        Guard.Against(type == ShiftSwapRequestType.Swap && counterpartAssignmentId is null, RosterErrors.SwapNeedsCounterpartShift);
        Guard.Against(type == ShiftSwapRequestType.Cover && counterpartAssignmentId is not null, RosterErrors.CoverNoCounterpartShift);
        return new ShiftSwapRequest
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            Type = type,
            RequesterEmployeeId = Guard.Required(requesterEmployeeId, "requesterEmployeeId"),
            ShiftAssignmentId = Guard.Required(assignmentId, "shiftAssignmentId"),
            CounterpartEmployeeId = Guard.Required(counterpartEmployeeId, "counterpartEmployeeId"),
            CounterpartAssignmentId = counterpartAssignmentId,
            Reason = Guard.Required(reason, "reason", 1000),
            Status = ShiftSwapRequestStatus.Pending_Counterpart,
        };
    }

    public bool IsOpen => Status is ShiftSwapRequestStatus.Pending_Counterpart or ShiftSwapRequestStatus.Pending_Approval;

    public void Accept(DateTimeOffset at)
    {
        Status = Transitions.Move(Status, ShiftSwapRequestStatus.Pending_Approval);
        RespondedAt = at;
    }

    public void Decline(DateTimeOffset at)
    {
        Status = Transitions.Move(Status, ShiftSwapRequestStatus.Declined);
        RespondedAt = at;
    }

    /// <summary>Trình SYS không được (vd chưa cấu hình quy trình): về chờ đồng nghiệp để trả lời lại.</summary>
    public void SubmissionFailed()
    {
        Guard.Against(Status != ShiftSwapRequestStatus.Pending_Approval, RosterErrors.SwapShiftChanged);
        Status = ShiftSwapRequestStatus.Pending_Counterpart;
        RespondedAt = null;
    }

    public void Approve() => Status = Transitions.Move(Status, ShiftSwapRequestStatus.Approved);

    public void Reject() => Status = Transitions.Move(Status, ShiftSwapRequestStatus.Rejected);

    public void Cancel() => Status = Transitions.Move(Status, ShiftSwapRequestStatus.Cancelled);
}

// ---------------- Ràng buộc và xếp ca tự động (hàm thuần) ----------------

/// <summary>Ca dùng để kiểm/xếp: khoảng thời gian theo ngày, ca đêm, nghỉ tối thiểu sau ca.</summary>
public sealed record PlannedShift(Guid Id, string Code, WorkShift Shift, bool IsNight, int RestAfterMinutes, bool IsDuty);

/// <summary>Một ô phân ca (bảng nháp hoặc phân ca đã có ngoài bảng).</summary>
public sealed record PlanCell(Guid EmployeeId, DateOnly Date, Guid ShiftId, bool Fixed);

public sealed record PlanEmployee(Guid EmployeeId, string Code, string Name, Guid? PositionId);

/// <summary>Vi phạm ràng buộc cứng (chặn trình): Overlap, Rest, Leave, DoubleBooked.</summary>
public sealed record RosterViolation(Guid EmployeeId, DateOnly Date, string Kind, string Message);

/// <summary>Thiếu định biên (cảnh báo): cần <paramref name="Required"/>, có <paramref name="Assigned"/>.</summary>
public sealed record RosterShortage(DateOnly Date, Guid ShiftId, Guid? PositionId, int Required, int Assigned);

/// <summary>Số ca, ca đêm, ca ngày lễ, ca trực của từng người (chia đều).</summary>
public sealed record RosterLoad(Guid EmployeeId, int Shifts, int Nights, int Holidays, int Duties, int Minutes);

/// <summary>
/// Kiểm ràng buộc cơ bản và xếp ca tự động (chốt 2026-11-14): không chồng giờ, nghỉ tối thiểu giữa hai ca (cấu hình chung hoặc theo ca – vd nghỉ bù
/// sau trực 24 giờ), không xếp vào ngày nghỉ phép đã duyệt, mỗi người một ca mỗi ngày; xếp tự động theo định biên tối thiểu, ưu tiên ca đêm, chia đều
/// ca đêm/lễ/tổng ca, giữ nguyên ô đã có; thiếu người thì báo thiếu.
/// </summary>
public sealed class RosterPlanner(IReadOnlyDictionary<Guid, PlannedShift> shifts, int defaultRestMinutes, IReadOnlySet<DateOnly> holidays,
    IReadOnlyDictionary<Guid, IReadOnlySet<DateOnly>> leaveDays)
{
    public IReadOnlyList<RosterViolation> Check(IReadOnlyList<PlanCell> cells)
    {
        var violations = new List<RosterViolation>();
        foreach (var group in cells.GroupBy(c => c.EmployeeId))
        {
            var ordered = group.OrderBy(c => c.Date).ThenBy(c => Window(c).Start).ToList();
            foreach (var day in ordered.GroupBy(c => c.Date).Where(g => g.Count() > 1))
                violations.Add(new RosterViolation(group.Key, day.Key, "DoubleBooked", Texts.T("Hai ca trong cùng một ngày.")));
            for (var i = 0; i < ordered.Count; i++)
            {
                var cell = ordered[i];
                if (!cell.Fixed && leaveDays.TryGetValue(cell.EmployeeId, out var leave) && leave.Contains(cell.Date))
                    violations.Add(new RosterViolation(cell.EmployeeId, cell.Date, "Leave", Texts.T("Xếp ca vào ngày nghỉ phép đã duyệt.")));
                if (i == 0) continue;
                var prev = ordered[i - 1];
                if (prev.Date == cell.Date) continue; // đã báo DoubleBooked
                if (cell.Fixed && prev.Fixed) continue; // cả hai đều ngoài bảng – không thuộc trách nhiệm bảng này
                var (gap, needed) = Gap(prev, cell);
                if (gap < 0)
                    violations.Add(new RosterViolation(cell.EmployeeId, cell.Date, "Overlap", Texts.T("Ca chồng giờ với ca ngày trước.")));
                else if (gap < needed)
                    violations.Add(new RosterViolation(cell.EmployeeId, cell.Date, "Rest",
                        Texts.F("Nghỉ giữa hai ca {0}g{1:00}, cần tối thiểu {2}g{3:00}.", gap / 60, gap % 60, needed / 60, needed % 60)));
            }
        }
        return violations.OrderBy(v => v.Date).ThenBy(v => v.EmployeeId).ToList();
    }

    public IReadOnlyList<RosterShortage> Shortages(IReadOnlyList<StaffingRequirement> requirements, IReadOnlyList<PlanCell> cells,
        IReadOnlyDictionary<Guid, PlanEmployee> employees, DateOnly start, DateOnly end)
    {
        var result = new List<RosterShortage>();
        for (var date = start; date <= end; date = date.AddDays(1))
            foreach (var r in requirements.Where(r => r.Status == StaffingRequirementStatus.Active && r.AppliesOn(date)))
            {
                var assigned = cells.Count(c => c.Date == date && c.ShiftId == r.WorkShiftId
                                                && (r.PositionId is null || employees.GetValueOrDefault(c.EmployeeId)?.PositionId == r.PositionId));
                if (assigned < r.MinCount) result.Add(new RosterShortage(date, r.WorkShiftId, r.PositionId, r.MinCount, assigned));
            }
        return result;
    }

    public IReadOnlyList<RosterLoad> Loads(IReadOnlyList<PlanCell> cells, IEnumerable<Guid> employeeIds) =>
        employeeIds.Distinct().Select(id =>
        {
            var mine = cells.Where(c => c.EmployeeId == id && shifts.ContainsKey(c.ShiftId)).ToList();
            return new RosterLoad(id, mine.Count, mine.Count(c => shifts[c.ShiftId].IsNight), mine.Count(c => holidays.Contains(c.Date)),
                mine.Count(c => shifts[c.ShiftId].IsDuty), mine.Sum(c => shifts[c.ShiftId].Shift.DurationMinutes - shifts[c.ShiftId].Shift.BreakMinutes));
        }).ToList();

    /// <summary>
    /// Xếp tự động: giữ mọi ô có sẵn; với từng ngày, từng định biên (ca đêm trước, có yêu cầu chức danh trước) chọn người đủ điều kiện ít ca đêm/lễ/tổng ca
    /// nhất tới khi đủ định biên. Trả các ô mới (chưa gồm ô có sẵn).
    /// </summary>
    public IReadOnlyList<PlanCell> Generate(IReadOnlyList<StaffingRequirement> requirements, IReadOnlyList<PlanCell> existing,
        IReadOnlyList<PlanEmployee> employees, DateOnly start, DateOnly end)
    {
        var all = existing.ToList();
        var added = new List<PlanCell>();
        var active = requirements.Where(r => r.Status == StaffingRequirementStatus.Active && shifts.ContainsKey(r.WorkShiftId)).ToList();
        for (var date = start; date <= end; date = date.AddDays(1))
        {
            var today = active.Where(r => r.AppliesOn(date))
                .OrderByDescending(r => shifts[r.WorkShiftId].IsNight).ThenByDescending(r => r.PositionId is not null).ThenBy(r => shifts[r.WorkShiftId].Code)
                .ToList();
            foreach (var r in today)
            {
                var shift = shifts[r.WorkShiftId];
                bool Matches(Guid employeeId) => r.PositionId is null || employees.FirstOrDefault(e => e.EmployeeId == employeeId)?.PositionId == r.PositionId;
                var have = all.Count(c => c.Date == date && c.ShiftId == r.WorkShiftId && Matches(c.EmployeeId));
                while (have < r.MinCount)
                {
                    var loads = Loads(all, employees.Select(e => e.EmployeeId)).ToDictionary(l => l.EmployeeId);
                    var candidate = employees
                        .Where(e => Matches(e.EmployeeId) && !all.Any(c => c.EmployeeId == e.EmployeeId && c.Date == date))
                        .Where(e => !(leaveDays.TryGetValue(e.EmployeeId, out var leave) && leave.Contains(date)))
                        .Where(e => Fits(all, new PlanCell(e.EmployeeId, date, r.WorkShiftId, false)))
                        .OrderBy(e => shift.IsNight ? loads[e.EmployeeId].Nights : 0)
                        .ThenBy(e => holidays.Contains(date) ? loads[e.EmployeeId].Holidays : 0)
                        .ThenBy(e => loads[e.EmployeeId].Minutes)
                        .ThenBy(e => e.Code, StringComparer.Ordinal)
                        .FirstOrDefault();
                    if (candidate is null) break; // thiếu người – báo ở Shortages
                    var cell = new PlanCell(candidate.EmployeeId, date, r.WorkShiftId, false);
                    all.Add(cell);
                    added.Add(cell);
                    have++;
                }
            }
        }
        return added;
    }

    /// <summary>Ô mới không vi phạm nghỉ tối thiểu/chồng giờ với ca liền trước và liền sau của người đó.</summary>
    private bool Fits(IReadOnlyList<PlanCell> cells, PlanCell candidate)
    {
        var mine = cells.Where(c => c.EmployeeId == candidate.EmployeeId).ToList();
        var window = Window(candidate);
        var prev = mine.Where(c => Window(c).Start < window.Start).OrderByDescending(c => Window(c).Start).FirstOrDefault();
        var next = mine.Where(c => Window(c).Start > window.Start).OrderBy(c => Window(c).Start).FirstOrDefault();
        if (prev is not null) { var (gap, need) = Gap(prev, candidate); if (gap < need) return false; }
        if (next is not null) { var (gap, need) = Gap(candidate, next); if (gap < need) return false; }
        return true;
    }

    private ShiftWindow Window(PlanCell cell) => shifts[cell.ShiftId].Shift.WindowOn(cell.Date);

    /// <summary>Phút nghỉ giữa hết ca trước và bắt đầu ca sau; mức cần = max(cấu hình chung, nghỉ sau ca trước).</summary>
    private (int Gap, int Needed) Gap(PlanCell earlier, PlanCell later)
    {
        var gap = (int)(Window(later).Start - Window(earlier).End).TotalMinutes;
        var rest = shifts[earlier.ShiftId].RestAfterMinutes;
        return (gap, Math.Max(defaultRestMinutes, rest));
    }
}

public static class RosterErrors
{
    public static readonly Error RestInvalid = Error.Validation("restAfterMinutes", "Nghỉ sau ca từ 0 đến 4320 phút (3 ngày).");
    public static readonly Error PatternLengthInvalid = Error.Validation("days", $"Mẫu xoay ca từ 1 đến {RotationPattern.MaxCycleDays} ngày.");
    public static readonly Error PatternEmpty = Error.Validation("days", "Mẫu xoay ca phải có ít nhất một ngày làm.");
    public static readonly Error MinCountInvalid = Error.Validation("minCount", "Định biên tối thiểu từ 1 đến 500 người.");
    public static readonly Error DaysInvalid = Error.Validation("daysOfWeek", "Thứ áp dụng gồm các số 1–7 (1 = thứ Hai, 7 = Chủ nhật), vd 1234567.");
    public static readonly Error RangeInvalid = Error.Validation("endDate", $"Kỳ phân ca từ 1 đến {Roster.MaxDays} ngày, ngày cuối không trước ngày đầu.");
    public static readonly Error NotDraft = Error.Conflict("TIME_ROSTER_NOT_DRAFT", "Chỉ sửa bảng phân ca nháp; bảng đã công bố sửa bằng đổi ca có duyệt hoặc phiên bản mới.");
    public static readonly Error RosterExists = Error.Conflict("TIME_ROSTER_EXISTS", "Khoa đã có bảng phân ca chồng lên kỳ này (chưa hủy).");
    public static readonly Error NotPublished = Error.Conflict("TIME_ROSTER_NOT_PUBLISHED", "Chỉ lập phiên bản mới từ bảng đã công bố.");
    public static readonly Error OutsideRoster = Error.Validation("workDate", "Ngày nằm ngoài kỳ của bảng phân ca.");
    public static readonly Error NotInDepartment = Error.Validation("employeeId", "Nhân viên không thuộc khoa của bảng phân ca.");
    public static readonly Error SwapSelf = Error.Validation("counterpartEmployeeId", "Không đổi ca với chính mình.");
    public static readonly Error SwapNeedsCounterpartShift = Error.Validation("counterpartAssignmentId", "Đổi ca cần chọn ca của đồng nghiệp.");
    public static readonly Error CoverNoCounterpartShift = Error.Validation("counterpartAssignmentId", "Nhờ làm thay không chọn ca của đồng nghiệp.");
    public static readonly Error SwapNotOwnShift = Error.Forbidden("TIME_SWAP_NOT_OWN_SHIFT", "Chỉ đề nghị đổi ca của chính mình.");
    public static readonly Error SwapPastShift = Error.Validation("shiftAssignmentId", "Chỉ đổi ca từ hôm nay trở đi.");
    public static readonly Error SwapNotCounterpart = Error.Forbidden("TIME_SWAP_NOT_COUNTERPART", "Chỉ đồng nghiệp được đề nghị mới trả lời.");
    public static readonly Error SwapNotRequester = Error.Forbidden("TIME_SWAP_NOT_REQUESTER", "Chỉ người đề nghị được hủy.");
    public static readonly Error SwapShiftChanged = Error.Conflict("TIME_SWAP_SHIFT_CHANGED", "Ca liên quan đã thay đổi hoặc bị hủy.");
    public static Error ConstraintsViolated(IEnumerable<RosterViolation> violations) => Error.BusinessRule("TIME_ROSTER_CONSTRAINTS",
        Texts.F("Vi phạm ràng buộc phân ca: {0}", string.Join("; ", violations.Take(5).Select(v => $"{v.Date:dd/MM} {v.Message}")) + (violations.Count() > 5 ? " …" : "")));
}
