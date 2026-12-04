using System.Globalization;
using System.Text.Json;
using Ems.SharedKernel.Results;
using Ems.SharedKernel.Time;

namespace Ems.Modules.Cases.Domain;

/// <summary>
/// Lịch làm việc SLA (NV-09 – chốt 2026-11-12), giờ Việt Nam. JSON:
/// <c>{"days":{"Monday":[["07:30","11:30"],["13:00","17:00"]],…},"holidays":["2026-09-02"]}</c> – khung giờ [đầu, cuối) không chồng lấn.
/// </summary>
public sealed class SlaCalendar
{
    private readonly Dictionary<DayOfWeek, List<(TimeOnly From, TimeOnly To)>> _days;
    private readonly HashSet<DateOnly> _holidays;

    private SlaCalendar(Dictionary<DayOfWeek, List<(TimeOnly, TimeOnly)>> days, HashSet<DateOnly> holidays)
    {
        _days = days;
        _holidays = holidays;
    }

    public static Result<SlaCalendar> Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return CaseErrors.CalendarInvalid(Texts.T("trống"));
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (!root.TryGetProperty("days", out var daysElement) || daysElement.ValueKind != JsonValueKind.Object)
                return CaseErrors.CalendarInvalid(Texts.T("thiếu \"days\""));
            var days = new Dictionary<DayOfWeek, List<(TimeOnly, TimeOnly)>>();
            foreach (var day in daysElement.EnumerateObject())
            {
                if (!Enum.TryParse<DayOfWeek>(day.Name, ignoreCase: false, out var dayOfWeek) || int.TryParse(day.Name, out _))
                    return CaseErrors.CalendarInvalid(Texts.F("ngày '{0}' (dùng Monday…Sunday)", day.Name));
                var windows = new List<(TimeOnly, TimeOnly)>();
                foreach (var window in day.Value.EnumerateArray())
                {
                    var parts = window.EnumerateArray().Select(p => p.GetString()).ToList();
                    if (parts.Count != 2
                        || !TimeOnly.TryParseExact(parts[0], "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var from)
                        || !TimeOnly.TryParseExact(parts[1], "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var to)
                        || to <= from)
                        return CaseErrors.CalendarInvalid(Texts.F("khung giờ của {0} phải là [\"HH:mm\",\"HH:mm\"] với giờ cuối sau giờ đầu", day.Name));
                    windows.Add((from, to));
                }
                windows.Sort((a, b) => a.Item1.CompareTo(b.Item1));
                for (var i = 1; i < windows.Count; i++)
                    if (windows[i].Item1 < windows[i - 1].Item2) return CaseErrors.CalendarInvalid(Texts.F("khung giờ của {0} chồng lấn", day.Name));
                days[dayOfWeek] = windows;
            }
            if (days.Values.All(w => w.Count == 0)) return CaseErrors.CalendarInvalid(Texts.T("không có khung giờ làm việc nào"));
            var holidays = new HashSet<DateOnly>();
            if (root.TryGetProperty("holidays", out var holidaysElement))
                foreach (var holiday in holidaysElement.EnumerateArray())
                {
                    if (!DateOnly.TryParseExact(holiday.GetString(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
                        return CaseErrors.CalendarInvalid(Texts.T("ngày nghỉ dạng yyyy-MM-dd"));
                    holidays.Add(date);
                }
            return new SlaCalendar(days, holidays);
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException)
        {
            return CaseErrors.CalendarInvalid(Texts.T("JSON sai cấu trúc"));
        }
    }

    private IEnumerable<(DateTime From, DateTime To)> WindowsOn(DateOnly date) =>
        _holidays.Contains(date) || !_days.TryGetValue(date.DayOfWeek, out var windows)
            ? []
            : windows.Select(w => (date.ToDateTime(w.From), date.ToDateTime(w.To)));

    private static DateTime Local(DateTimeOffset instant) => TimeZoneInfo.ConvertTime(instant, EmsTime.Vietnam).DateTime;

    private static DateTimeOffset Utc(DateTime local) => new DateTimeOffset(local, EmsTime.Vietnam.GetUtcOffset(local)).ToUniversalTime();

    /// <summary>Số phút làm việc trong [from, to).</summary>
    public int WorkingMinutes(DateTimeOffset from, DateTimeOffset to)
    {
        if (to <= from) return 0;
        var (start, end) = (Local(from), Local(to));
        double total = 0;
        for (var date = DateOnly.FromDateTime(start); date <= DateOnly.FromDateTime(end); date = date.AddDays(1))
            foreach (var (wFrom, wTo) in WindowsOn(date))
            {
                var a = wFrom > start ? wFrom : start;
                var b = wTo < end ? wTo : end;
                if (b > a) total += (b - a).TotalMinutes;
            }
        return (int)Math.Floor(total);
    }

    /// <summary>Thời điểm đạt thêm <paramref name="minutes"/> phút làm việc kể từ <paramref name="from"/> (tối đa 3 năm; null nếu không tới).</summary>
    public DateTimeOffset? AddWorkingMinutes(DateTimeOffset from, int minutes)
    {
        var cursor = Local(from);
        double remaining = Math.Max(0, minutes);
        for (var date = DateOnly.FromDateTime(cursor); date <= DateOnly.FromDateTime(cursor).AddYears(3); date = date.AddDays(1))
            foreach (var (wFrom, wTo) in WindowsOn(date))
            {
                if (wTo <= cursor) continue;
                var start = wFrom > cursor ? wFrom : cursor;
                var available = (wTo - start).TotalMinutes;
                if (remaining <= available) return Utc(start.AddMinutes(remaining));
                remaining -= available;
            }
        return null;
    }
}

/// <summary>Trạng thái hồ sơ được phép dừng SLA – JSON mảng tên trạng thái, vd <c>["Waiting_Info"]</c>.</summary>
public static class SlaPauseStates
{
    public static Result<IReadOnlySet<CaseStatus>> Parse(string? json)
    {
        try
        {
            var names = JsonSerializer.Deserialize<List<string>>(json ?? "") ?? [];
            var states = new HashSet<CaseStatus>();
            foreach (var name in names)
            {
                if (!Enum.TryParse<CaseStatus>(name, ignoreCase: false, out var status) || int.TryParse(name, out _)) return CaseErrors.PauseStatesInvalid;
                states.Add(status);
            }
            return states;
        }
        catch (JsonException)
        {
            return CaseErrors.PauseStatesInvalid;
        }
    }
}

/// <summary>
/// Kết quả tính SLA từ chuỗi sự kiện (BR-CASE-01: không sửa sự kiện; đổi chính sách chỉ đổi thời hạn áp dụng từ đó). Phút làm việc của đoạn chạy tính
/// theo lịch của chính sách có hiệu lực ở đoạn đó. <see cref="PausedMinutes"/> = chờ bổ sung hợp lệ (tách khỏi quá hạn do đơn vị – FR-CASE-008).
/// </summary>
public sealed record SlaFigures(Guid PolicyId, int ResponseTargetMinutes, int ResolutionTargetMinutes, int ElapsedMinutes, int PausedMinutes,
    int? ResponseMinutes, int? ResolutionMinutes, bool Running, bool Paused, DateTimeOffset? ResponseDueAt, DateTimeOffset? ResolutionDueAt)
{
    /// <summary>Quá hạn phản hồi: phản hồi muộn, hoặc chưa phản hồi mà phút làm việc đã vượt thời hạn.</summary>
    public bool ResponseBreached => (ResponseMinutes ?? ElapsedMinutes) > ResponseTargetMinutes;

    public bool ResolutionBreached => (ResolutionMinutes ?? ElapsedMinutes) > ResolutionTargetMinutes;
}

public static class SlaClock
{
    /// <param name="events">Sự kiện của hồ sơ theo thứ tự xảy ra.</param>
    /// <param name="policies">Chính sách theo mã phiên bản (mọi phiên bản xuất hiện trong sự kiện).</param>
    public static SlaFigures? Compute(IReadOnlyList<SLAEvent> events, IReadOnlyDictionary<Guid, SLAPolicy> policies, DateTimeOffset now)
    {
        if (events.Count == 0 || events[0].Type != SLAEventType.Started) return null;
        var calendars = policies.ToDictionary(p => p.Key, p => p.Value.Calendar);
        var policyId = events[0].SLAPolicyId;
        var running = false;
        var paused = false;
        DateTimeOffset segmentStart = default, pauseStart = default;
        var elapsed = 0;
        var pausedTotal = 0;
        int? responded = null, resolved = null;

        int RunningSoFar(DateTimeOffset at) => elapsed + (running ? calendars[policyId].WorkingMinutes(segmentStart, at) : 0);

        foreach (var e in events)
        {
            switch (e.Type)
            {
                case SLAEventType.Started:
                    (running, paused, segmentStart, policyId) = (true, false, e.OccurredAt, e.SLAPolicyId);
                    break;
                case SLAEventType.Paused when running:
                    elapsed = RunningSoFar(e.OccurredAt);
                    (running, paused, pauseStart) = (false, true, e.OccurredAt);
                    break;
                case SLAEventType.Resumed when paused:
                    pausedTotal += calendars[policyId].WorkingMinutes(pauseStart, e.OccurredAt);
                    (running, paused, segmentStart) = (true, false, e.OccurredAt);
                    break;
                case SLAEventType.Responded when responded is null:
                    responded = RunningSoFar(e.OccurredAt);
                    break;
                case SLAEventType.Resolved:
                    if (paused) pausedTotal += calendars[policyId].WorkingMinutes(pauseStart, e.OccurredAt);
                    elapsed = RunningSoFar(e.OccurredAt);
                    (running, paused, resolved) = (false, false, elapsed);
                    break;
                case SLAEventType.Reopened:
                    (running, paused, segmentStart, resolved) = (true, false, e.OccurredAt, null);
                    break;
                case SLAEventType.Policy_Changed:
                    if (running)
                    {
                        elapsed = RunningSoFar(e.OccurredAt);
                        segmentStart = e.OccurredAt;
                    }
                    else if (paused)
                    {
                        pausedTotal += calendars[policyId].WorkingMinutes(pauseStart, e.OccurredAt);
                        pauseStart = e.OccurredAt;
                    }
                    policyId = e.SLAPolicyId;
                    break;
            }
        }

        var total = RunningSoFar(now);
        if (paused) pausedTotal += calendars[policyId].WorkingMinutes(pauseStart, now);
        var policy = policies[policyId];
        var calendar = calendars[policyId];
        DateTimeOffset? Due(int target) => running
            ? total >= target ? null : calendar.AddWorkingMinutes(now, target - total)
            : null;
        return new SlaFigures(policyId, policy.ResponseMinutes, policy.ResolutionMinutes, resolved ?? total, pausedTotal, responded, resolved, running,
            paused, responded is null ? Due(policy.ResponseMinutes) : null, resolved is null ? Due(policy.ResolutionMinutes) : null);
    }
}
