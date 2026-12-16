using Ems.BuildingBlocks.Application.Errors;
using Ems.BuildingBlocks.Application.Imports;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Paging;
using Ems.BuildingBlocks.Application.Persistence;
using Ems.BuildingBlocks.Application.Security;
using Ems.BuildingBlocks.Application.Validation;
using Ems.BuildingBlocks.Application.Workflow;
using Ems.Modules.HumanResource.Contracts;
using Ems.Modules.Platform.Contracts;
using Ems.Modules.TimeAttendance.Contracts;
using Ems.Modules.TimeAttendance.Domain;
using Ems.SharedKernel.Domain;
using Ems.SharedKernel.Results;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Ems.Modules.TimeAttendance.Application.Attendances;

// API-TIME-01..06 · FR-TIME-003 (tính công), FR-TIME-005 (làm thêm chỉ qua duyệt), FR-TIME-006 (giải trình duyệt trước khi cập nhật).

[RequirePermission(TimePermissions.AttendanceRead)]
/// <summary>Search: theo mã/họ tên nhân viên hoặc mã kỳ công.</summary>
public sealed record ListAttendancesQuery(PageRequest Page, Guid? PeriodId, Guid? EmployeeId, DateOnly? From, DateOnly? To, AttendanceStatus? Status,
    string? Search = null, IReadOnlyList<Guid>? EmployeeIds = null, Guid? DepartmentId = null)
    : IQuery<PagedResult<AttendanceListItemDto>>;

[RequirePermission(TimePermissions.AttendanceRead)]
public sealed record GetAttendanceQuery(Guid Id) : IQuery<AttendanceDetailDto>;

/// <summary>
/// Bảng công lưới theo kỳ (2026-12-11): nhân viên có ngày công trong kỳ, trong phạm vi quyền, sắp theo mã; Search theo mã/họ tên; DepartmentId =
/// nhân viên có đơn vị công tác chính là đơn vị đó vào ngày đầu hoặc ngày cuối kỳ. Export = lấy hết (không phân trang) và ghi nhật ký xuất.
/// </summary>
/// <remarks>
/// Theo khoảng ngày (2026-12-11): bỏ PeriodId, gửi From/To (≤ 62 ngày). Ngày đã thuộc kỳ đã tính lấy công của phiên bản kỳ mới nhất (bỏ bản
/// Superseded); ngày có phân ca nhưng chưa thuộc kỳ nào đã tính được tạm tính để xem. EmployeeIds = chỉ những nhân viên đã chọn.
/// </remarks>
[RequirePermission(TimePermissions.AttendanceRead)]
public sealed record GetAttendanceGridQuery(Guid? PeriodId, string? Search, int? PageNumber, int? PageSize, Guid? DepartmentId = null, bool Export = false,
    DateOnly? From = null, DateOnly? To = null, IReadOnlyList<Guid>? EmployeeIds = null)
    : IQuery<AttendanceGridDto>;

/// <summary>API-TIME-02: công nhập tay (nháp) vào kỳ đang mở chứa ngày công.</summary>
[RequirePermission(TimePermissions.AttendanceCreate)]
public sealed record CreateManualAttendanceCommand(Guid EmployeeId, DateOnly WorkDate, int WorkedMinutes) : ICommand<AttendanceDto>;

/// <summary>API-TIME-04: chỉ công nhập tay còn nháp (If-Match).</summary>
[RequirePermission(TimePermissions.AttendanceUpdate)]
public sealed record UpdateManualAttendanceCommand(Guid Id, byte[] RowVersion, int WorkedMinutes) : ICommand<AttendanceDto>;

/// <summary>API-TIME-05: trình xác nhận công nhập tay qua SYS (202).</summary>
[RequirePermission(TimePermissions.AttendanceSubmit)]
public sealed record SubmitAttendanceCommand(Guid Id) : ICommand<WorkflowInstanceDto>;

[RequirePermission(TimePermissions.AdjustmentCreate)]
public sealed record CreateAttendanceAdjustmentCommand(Guid AttendanceId, string Reason, AdjustmentValue Value) : ICommand<AttendanceAdjustmentDto>;

[RequirePermission(TimePermissions.AdjustmentSubmit)]
public sealed record SubmitAttendanceAdjustmentCommand(Guid Id) : ICommand<WorkflowInstanceDto>;

/// <summary>API-TIME-06: tổng hợp theo nhân viên của một phiên bản kỳ (trong phạm vi quyền đọc công).</summary>
[RequirePermission(TimePermissions.AttendanceReport)]
public sealed record GetAttendanceReportQuery(Guid PeriodId, bool Export) : IQuery<AttendanceReportDto>;

internal sealed class CreateAttendanceAdjustmentValidator : AbstractValidator<CreateAttendanceAdjustmentCommand>
{
    public CreateAttendanceAdjustmentValidator() => RuleFor(x => x.Reason).RequiredText(1000);
}

internal sealed class AttendanceHandlers(
    ITimeDbContext db,
    ICurrentUser currentUser,
    TimeAccess access,
    AttendanceEngine engine,
    IHumanResourceModuleApi humanResource,
    IWorkflowModuleApi workflow,
    TimeProvider timeProvider) :
    IQueryHandler<ListAttendancesQuery, PagedResult<AttendanceListItemDto>>,
    IQueryHandler<GetAttendanceQuery, AttendanceDetailDto>,
    IQueryHandler<GetAttendanceGridQuery, AttendanceGridDto>,
    ICommandHandler<CreateManualAttendanceCommand, AttendanceDto>,
    ICommandHandler<UpdateManualAttendanceCommand, AttendanceDto>,
    ICommandHandler<SubmitAttendanceCommand, WorkflowInstanceDto>,
    ICommandHandler<CreateAttendanceAdjustmentCommand, AttendanceAdjustmentDto>,
    ICommandHandler<SubmitAttendanceAdjustmentCommand, WorkflowInstanceDto>,
    IQueryHandler<GetAttendanceReportQuery, AttendanceReportDto>
{
    /// <summary>Dùng chung với bộ xuất (lọc theo cột, ADR-0011).</summary>
    internal static readonly SortMap<Attendance> Sort = new SortMap<Attendance>()
        .Add("workDate", a => a.WorkDate).Add("status", a => a.Status).Add("workedMinutes", a => a.WorkedMinutes).Default("workDate");

    public async Task<Result<PagedResult<AttendanceListItemDto>>> Handle(ListAttendancesQuery query, CancellationToken cancellationToken)
    {
        var allowed = await access.EmployeesAsync(TimePermissions.AttendanceRead, cancellationToken);
        var search = query.Search?.Trim();
        var people = string.IsNullOrEmpty(search) ? null : await humanResource.FindEmployeeIdsAsync(search, 500, cancellationToken);
        var chosen = query.EmployeeIds is { Count: > 0 } picked ? picked.Distinct().ToList() : null;
        var members = query.DepartmentId is { } unit
            ? await DepartmentMembersAsync(unit, query.From ?? EmsToday(), query.To ?? query.From ?? EmsToday(), cancellationToken) : null;
        var page = await db.Attendances.AsNoTracking()
            .WhereIf(chosen is not null, a => chosen!.Contains(a.EmployeeId))
            .WhereIf(members is not null, a => members!.Contains(a.EmployeeId))
            .WhereIf(people is not null, a => people!.Contains(a.EmployeeId) || db.AttendancePeriods.Any(p => p.Id == a.PeriodId && p.Code.Contains(search!)))
            .WhereIf(allowed is not null, a => allowed!.Contains(a.EmployeeId))
            .WhereIf(query.PeriodId.HasValue, a => a.PeriodId == query.PeriodId)
            .WhereIf(query.EmployeeId.HasValue, a => a.EmployeeId == query.EmployeeId)
            .WhereIf(query.From.HasValue, a => a.WorkDate >= query.From)
            .WhereIf(query.To.HasValue, a => a.WorkDate <= query.To)
            .WhereIf(query.Status.HasValue, a => a.Status == query.Status)
            .ToPageAsync(query.Page, Sort, AttendanceMappings.Projection, cancellationToken);
        if (page.IsFailure) return page.Error;
        return new PagedResult<AttendanceListItemDto>(await ToListItemsAsync(page.Value.Items, cancellationToken),
            page.Value.PageNumber, page.Value.PageSize, page.Value.TotalCount) { Fields = page.Value.Fields };
    }

    public async Task<Result<AttendanceGridDto>> Handle(GetAttendanceGridQuery query, CancellationToken cancellationToken)
    {
        AttendancePeriod? period = null;
        DateOnly from, to;
        if (query.PeriodId is { } periodId)
        {
            period = await db.AttendancePeriods.AsNoTracking().FirstOrDefaultAsync(p => p.Id == periodId, cancellationToken);
            if (period is null) return CommonErrors.NotFound(nameof(AttendancePeriod));
            (from, to) = (period.StartDate, period.EndDate);
        }
        else
        {
            if (query.From is not { } f || query.To is not { } t || t < f || t.DayNumber - f.DayNumber + 1 > AttendanceGridLimits.MaxDays)
                return TimeErrors.GridRangeInvalid;
            (from, to) = (f, t);
        }
        var allowed = await access.EmployeesAsync(TimePermissions.AttendanceRead, cancellationToken);
        var search = query.Search?.Trim();
        var people = string.IsNullOrEmpty(search) ? null : await humanResource.FindEmployeeIdsAsync(search, 500, cancellationToken);
        var members = query.DepartmentId is { } department ? await DepartmentMembersAsync(department, from, to, cancellationToken) : null;
        var chosen = query.EmployeeIds is { Count: > 0 } picked ? picked.Distinct().ToList() : null;

        // Dòng công đã lưu trong khoảng: theo kỳ đã chọn, hoặc mọi kỳ chưa bị thay thế (Superseded).
        var (start, end, onlyPeriod) = (from, to, period?.Id);
        var stored = db.Attendances.AsNoTracking()
            .Join(db.AttendancePeriods.AsNoTracking(), a => a.PeriodId, p => p.Id, (a, p) => new { a.Id, a.EmployeeId, a.WorkDate, a.PeriodId, p.VersionNumber, p.Status })
            .Where(x => x.WorkDate >= start && x.WorkDate <= end)
            .Where(x => onlyPeriod != null ? x.PeriodId == onlyPeriod : x.Status != AttendancePeriodStatus.Superseded);
        stored = stored.WhereIf(allowed is not null, a => allowed!.Contains(a.EmployeeId))
            .WhereIf(people is not null, a => people!.Contains(a.EmployeeId))
            .WhereIf(members is not null, a => members!.Contains(a.EmployeeId))
            .WhereIf(chosen is not null, a => chosen!.Contains(a.EmployeeId));
        var employeeIds = await stored.Select(a => a.EmployeeId).Distinct().ToListAsync(cancellationToken);
        if (period is null)
        {
            var planned = await db.ShiftAssignments.AsNoTracking()
                .Where(a => a.Status == ShiftAssignmentStatus.Planned && a.WorkDate >= from && a.WorkDate <= to)
                .WhereIf(allowed is not null, a => allowed!.Contains(a.EmployeeId))
                .WhereIf(people is not null, a => people!.Contains(a.EmployeeId))
                .WhereIf(members is not null, a => members!.Contains(a.EmployeeId))
                .WhereIf(chosen is not null, a => chosen!.Contains(a.EmployeeId))
                .Select(a => a.EmployeeId).Distinct().ToListAsync(cancellationToken);
            employeeIds = employeeIds.Union(planned).ToList();
        }
        var contacts = (await humanResource.GetEmployeeContactsAsync(employeeIds, to, cancellationToken)).ToDictionary(c => c.EmployeeId);
        var ordered = employeeIds.OrderBy(id => contacts.TryGetValue(id, out var c) ? c.Code : "\uffff", StringComparer.Ordinal).ThenBy(id => id).ToList();
        var paging = query.Export ? PageRequest.ForExport(Math.Max(1, ordered.Count), null, null) : new PageRequest(query.PageNumber, query.PageSize ?? 20);
        var pageIds = ordered.Skip(paging.Skip).Take(paging.PageSize).ToList();

        // Một ngày chỉ một dòng: phiên bản kỳ mới nhất.
        var keys = (await stored.Where(a => pageIds.Contains(a.EmployeeId)).ToListAsync(cancellationToken))
            .GroupBy(a => (a.EmployeeId, a.WorkDate)).Select(g => g.MaxBy(x => x.VersionNumber)!.Id).ToList();
        var rows = await db.Attendances.AsNoTracking().Where(a => keys.Contains(a.Id))
            .OrderBy(a => a.WorkDate).Select(AttendanceMappings.Projection).ToListAsync(cancellationToken);
        var items = await ToListItemsAsync(rows, cancellationToken);
        if (period is null && pageIds.Count > 0)
        {
            var have = items.Select(i => (i.EmployeeId, i.WorkDate)).ToHashSet();
            var preview = (await engine.PreviewAsync(from, to, pageIds, null, cancellationToken))
                .Where(e => !have.Contains((e.Assignment.EmployeeId, e.Assignment.WorkDate))).ToList();
            var clocks = await ClocksOfAsync(preview, cancellationToken);
            items.AddRange(preview.Select((e, i) =>
            {
                var (shiftCode, clockIn, clockOut) = clocks[i];
                return new AttendanceListItemDto(Guid.Empty, e.Assignment.EmployeeId, e.Assignment.Id, Guid.Empty, e.Assignment.WorkDate,
                    e.Result.WorkedMinutes, e.Result.ApprovedOvertimeMinutes, e.Rules.Version, e.Result.Status.ToString(), default, null, "", false)
                {
                    Provisional = true, ShiftCode = shiftCode, ClockIn = clockIn, ClockOut = clockOut,
                    LateMinutes = e.Result.LateMinutes, EarlyMinutes = e.Result.EarlyMinutes, ExtraShiftCodes = e.Totals.Codes,
                    DutyCount = e.Totals.DutyCount, DutyMinutes = e.Totals.DutyMinutes, OvertimeOnly = e.Totals.OvertimeOnly,
                };
            }));
        }
        var grid = pageIds.Select(id =>
        {
            var days = items.Where(i => i.EmployeeId == id).OrderBy(i => i.WorkDate).ToList();
            contacts.TryGetValue(id, out var c);
            return new AttendanceGridRowDto(id, c?.Code ?? "", c?.Name ?? "", days, days.Sum(d => d.WorkedMinutes), days.Sum(d => d.ApprovedOvertimeMinutes),
                days.GroupBy(d => d.Status).ToDictionary(g => g.Key, g => g.Count()))
            { DutyMinutes = days.Sum(d => d.DutyMinutes), DutyCount = days.Sum(d => d.DutyCount) };
        }).ToList();
        if (query.Export)
        {
            db.RecordAccess("Attendance_Grid", period?.Id ?? Guid.Empty, "Export",
                new { period?.Code, period?.VersionNumber, From = from, To = to, query.DepartmentId, Employees = chosen?.Count, Rows = grid.Count });
            await db.SaveChangesAsync(cancellationToken);
        }
        return new AttendanceGridDto(period?.Id, period?.Code, from, to, grid, paging.PageNumber, paging.PageSize, ordered.Count);
    }

    /// <summary>Nhân viên có đơn vị công tác chính là đơn vị đó vào ngày đầu hoặc ngày cuối khoảng.</summary>
    private async Task<List<Guid>> DepartmentMembersAsync(Guid department, DateOnly from, DateOnly to, CancellationToken cancellationToken) =>
        (await humanResource.GetPrimaryEmployeeIdsAsync(department, from, cancellationToken))
            .Union(await humanResource.GetPrimaryEmployeeIdsAsync(department, to, cancellationToken)).ToList();

    private DateOnly EmsToday() => Ems.SharedKernel.Time.EmsTime.ToLocalDate(timeProvider.GetUtcNow());

    /// <summary>Dòng danh sách đủ thông tin hiển thị: chờ duyệt, nguồn số liệu, ca, giờ vào/ra, muộn/sớm (dùng chung cho danh sách và lưới).</summary>
    private async Task<List<AttendanceListItemDto>> ToListItemsAsync(IReadOnlyList<AttendanceDto> rows, CancellationToken cancellationToken)
    {
        var drafts = rows.Where(a => a.Status == nameof(AttendanceStatus.Draft)).Select(a => a.Id).ToList();
        var pending = await workflow.GetPendingResourceIdsAsync(ManualAttendanceWorkflow.Type, drafts, cancellationToken);
        var ids = rows.Select(a => a.Id).ToList();
        var adjusted = (await db.AttendanceAdjustments.AsNoTracking()
            .Where(j => ids.Contains(j.AttendanceId) && j.Status == AttendanceAdjustmentStatus.Approved)
            .Select(j => j.AttendanceId).Distinct().ToListAsync(cancellationToken)).ToHashSet();
        var clocks = await ClockSummariesAsync(rows, cancellationToken);
        var extras = await db.AttendanceExtraShifts.AsNoTracking().Where(x => ids.Contains(x.AttendanceId))
            .ToDictionaryAsync(x => x.AttendanceId, x => x.Totals, cancellationToken);
        return rows.Select(a =>
        {
            var extra = extras.GetValueOrDefault(a.Id) ?? ExtraShiftTotals.None;
            var item = AttendanceListItemDto.From(a, pending.Contains(a.Id)) with
            {
                Origin = OriginOf(a.RuleVersion, adjusted.Contains(a.Id)), ExtraShiftCodes = extra.Codes, DutyCount = extra.DutyCount,
                DutyMinutes = extra.DutyMinutes, OvertimeOnly = extra.OvertimeOnly,
            };
            return clocks.TryGetValue(a.Id, out var c)
                ? item with { ShiftCode = c.ShiftCode, ClockIn = c.In, ClockOut = c.Out, LateMinutes = c.Late, EarlyMinutes = c.Early }
                : item;
        }).ToList();
    }

    /// <summary>
    /// Giờ vào/ra, ca, đi muộn/về sớm cho các dòng của trang (chỉ hiển thị – cùng bộ tính với màn chi tiết, FR-TIME-003). Một lượt duy nhất
    /// (thiếu lượt) được đặt vào cột gần mốc ca hơn.
    /// </summary>
    private async Task<Dictionary<Guid, (string ShiftCode, AttendanceClockDto? In, AttendanceClockDto? Out, int Late, int Early)>> ClockSummariesAsync(
        IReadOnlyList<AttendanceDto> items, CancellationToken cancellationToken)
    {
        var output = new Dictionary<Guid, (string, AttendanceClockDto?, AttendanceClockDto?, int, int)>();
        var calculated = items.Where(a => a.RuleVersion != AttendanceRuleSet.Manual).ToList();
        if (calculated.Count == 0) return output;
        var periodIds = calculated.Select(a => a.PeriodId).Distinct().ToList();
        var periods = await db.AttendancePeriods.AsNoTracking().Where(p => periodIds.Contains(p.Id)).ToListAsync(cancellationToken);
        var evaluations = new List<ShiftEvaluation>();
        foreach (var period in periods)
        {
            var rows = calculated.Where(a => a.PeriodId == period.Id).ToList();
            evaluations.AddRange(await engine.EvaluateAsync(period, rows.Select(a => a.EmployeeId).Distinct().ToList(),
                rows.Select(a => a.WorkDate).Distinct().ToList(), cancellationToken));
        }
        if (evaluations.Count == 0) return output;
        var clocks = await ClocksOfAsync(evaluations, cancellationToken);
        foreach (var row in calculated)
        {
            var index = evaluations.FindIndex(x => x.Assignment.EmployeeId == row.EmployeeId && x.Assignment.WorkDate == row.WorkDate);
            if (index < 0) continue;
            var (shiftCode, clockIn, clockOut) = clocks[index];
            output[row.Id] = (shiftCode, clockIn, clockOut, evaluations[index].Result.LateMinutes, evaluations[index].Result.EarlyMinutes);
        }
        return output;
    }

    /// <summary>Mã ca, giờ vào/ra (lượt sớm nhất / muộn nhất, kèm loại nguồn) của từng đánh giá; một lượt duy nhất đặt vào cột gần mốc ca hơn.</summary>
    private async Task<List<(string ShiftCode, AttendanceClockDto? In, AttendanceClockDto? Out)>> ClocksOfAsync(IReadOnlyList<ShiftEvaluation> evaluations,
        CancellationToken cancellationToken)
    {
        if (evaluations.Count == 0) return [];
        var shiftIds = evaluations.Select(e => e.Assignment.WorkShiftId).Distinct().ToList();
        var shiftCodes = await db.WorkShifts.AsNoTracking().Where(s => shiftIds.Contains(s.Id)).ToDictionaryAsync(s => s.Id, s => s.Code, cancellationToken);
        var employees = evaluations.Select(e => e.Assignment.EmployeeId).Distinct().ToList();
        var times = evaluations.SelectMany(e => e.Result.Punches).ToList();
        var sources = times.Count == 0 ? []
            : (await db.AttendanceRaws.AsNoTracking()
                .Where(r => employees.Contains(r.EmployeeId) && r.OccurredAt >= times.Min() && r.OccurredAt <= times.Max())
                .Select(r => new { r.EmployeeId, r.OccurredAt, r.Source }).ToListAsync(cancellationToken))
              .GroupBy(r => (r.EmployeeId, r.OccurredAt)).ToDictionary(g => g.Key, g => PunchSourceKind.Of(g.First().Source));
        AttendanceClockDto Clock(Guid employee, DateTimeOffset at) => new(at, sources.GetValueOrDefault((employee, at), PunchSourceKind.Import));

        return evaluations.Select(e =>
        {
            var employee = e.Assignment.EmployeeId;
            var punches = e.Result.Punches.Order().ToList();
            AttendanceClockDto? clockIn = null, clockOut = null;
            if (punches.Count >= 2) (clockIn, clockOut) = (Clock(employee, punches[0]), Clock(employee, punches[^1]));
            else if (punches.Count == 1)
            {
                var only = punches[0];
                if ((only - e.Window.Start).Duration() <= (e.Window.End - only).Duration()) clockIn = Clock(employee, only);
                else clockOut = Clock(employee, only);
            }
            return (shiftCodes.GetValueOrDefault(e.Assignment.WorkShiftId, ""), clockIn, clockOut);
        }).ToList();
    }

    public async Task<Result<AttendanceDetailDto>> Handle(GetAttendanceQuery query, CancellationToken cancellationToken)
    {
        var attendance = await FindAsync(TimePermissions.AttendanceRead, query.Id, cancellationToken);
        if (attendance is null) return CommonErrors.NotFound(nameof(Attendance));
        var adjustments = await db.AttendanceAdjustments.AsNoTracking().Where(j => j.AttendanceId == attendance.Id).OrderBy(j => j.CreatedAt)
            .Select(AttendanceAdjustmentMappings.Projection).ToListAsync(cancellationToken);
        var pending = await workflow.GetPendingResourceIdsAsync(ManualAttendanceWorkflow.Type, [attendance.Id], cancellationToken);
        var pendingAdjustments = (await workflow.GetPendingResourceIdsAsync(AdjustmentWorkflow.Type, adjustments.Select(j => j.Id).ToList(), cancellationToken)).ToList();
        var origin = OriginOf(attendance.RuleVersion, adjustments.Any(j => j.Status == nameof(AttendanceAdjustmentStatus.Approved)));
        if (attendance.IsManual)
            return new AttendanceDetailDto(attendance.ToDto(), 0, 0, 0, [], adjustments, pending.Count > 0, pendingAdjustments) { Origin = origin };

        var period = await db.AttendancePeriods.AsNoTracking().FirstAsync(p => p.Id == attendance.PeriodId, cancellationToken);
        var evaluation = (await engine.EvaluateAsync(period, [attendance.EmployeeId], [attendance.WorkDate], cancellationToken)).FirstOrDefault();
        var detail = evaluation?.Result;
        var result = new AttendanceDetailDto(attendance.ToDto(), detail?.LateMinutes ?? 0, detail?.EarlyMinutes ?? 0, detail?.OutsideShiftMinutes ?? 0,
            detail?.Punches ?? [], adjustments, pending.Count > 0, pendingAdjustments) { Origin = origin };
        if (evaluation is null) return result;
        var extraNames = await db.WorkShifts.AsNoTracking().Where(s => evaluation.Extras.Select(e => e.Assignment.WorkShiftId).Contains(s.Id))
            .ToDictionaryAsync(s => s.Id, s => s.Name, cancellationToken);
        return result with
        {
            ShiftKind = evaluation.Kind.ToString(), DutyCount = evaluation.Totals.DutyCount, DutyMinutes = evaluation.Totals.DutyMinutes,
            ExtraShifts = evaluation.Extras.Select(e => new AttendanceDayShiftDto(e.Kind.ToString(), e.ShiftCode,
                extraNames.GetValueOrDefault(e.Assignment.WorkShiftId) ?? e.ShiftCode, e.Window.Start, e.Window.End, e.Result.Status.ToString(),
                e.Result.WorkedMinutes, e.Result.Punches.Count > 0 ? e.Result.Punches[0] : null, e.Result.Punches.Count > 1 ? e.Result.Punches[^1] : null)).ToList(),
            Shift = await ShiftInfoAsync(evaluation, cancellationToken),
            PunchDetails = await PunchDetailsAsync(attendance.EmployeeId, evaluation, cancellationToken),
            UncountedMobilePunches = await UncountedMobileAsync(attendance.EmployeeId, evaluation, cancellationToken),
        };
    }

    private static string OriginOf(string ruleVersion, bool adjusted) =>
        ruleVersion == AttendanceRuleSet.Manual ? AttendanceOrigin.Manual : adjusted ? AttendanceOrigin.Adjusted : AttendanceOrigin.Calculated;

    /// <summary>Khoảng nhận lượt của ngày: từ ca bắt đầu sớm nhất đến ca kết thúc muộn nhất (ca chính + ca bổ sung).</summary>
    private static (DateTimeOffset From, DateTimeOffset To) AcceptRange(ShiftEvaluation e) =>
        (e.AllShifts.Min(s => s.Window.Start).AddMinutes(-e.Rules.MatchBeforeMinutes), e.AllShifts.Max(s => s.Window.End).AddMinutes(e.Rules.MatchAfterMinutes));

    private async Task<AttendanceShiftInfoDto?> ShiftInfoAsync(ShiftEvaluation e, CancellationToken cancellationToken)
    {
        var shift = await db.WorkShifts.AsNoTracking().Where(s => s.Id == e.Assignment.WorkShiftId)
            .Select(s => new { s.Code, s.Name }).FirstOrDefaultAsync(cancellationToken);
        var (from, to) = AcceptRange(e);
        return shift is null ? null : new AttendanceShiftInfoDto(shift.Code, shift.Name, e.Window.Start, e.Window.End, e.Window.BreakMinutes, from, to);
    }

    /// <summary>Lượt gốc trong khoảng nhận lượt của ca, kèm nguồn (tên máy chấm công theo số serial) và lượt nào đã được ghép vào ca này.</summary>
    private async Task<IReadOnlyList<AttendancePunchDto>> PunchDetailsAsync(Guid employeeId, ShiftEvaluation e, CancellationToken cancellationToken)
    {
        var (from, to) = AcceptRange(e);
        var raws = await db.AttendanceRaws.AsNoTracking()
            .Where(r => r.EmployeeId == employeeId && r.OccurredAt >= from && r.OccurredAt < to)
            .OrderBy(r => r.OccurredAt).Select(r => new { r.OccurredAt, r.Source }).ToListAsync(cancellationToken);
        var serials = raws.Where(r => PunchSourceKind.Of(r.Source) == PunchSourceKind.TimeClock)
            .Select(r => r.Source[PunchSourceKind.TimeClockPrefix.Length..]).Distinct().ToList();
        var clocks = serials.Count == 0 ? new Dictionary<string, string>()
            : await db.TimeClockDevices.AsNoTracking().Where(d => serials.Contains(d.SerialNumber))
                .ToDictionaryAsync(d => d.SerialNumber, d => d.Name, cancellationToken);
        var counted = e.Result.Punches.ToHashSet();
        return raws.Select(r =>
        {
            var kind = PunchSourceKind.Of(r.Source);
            var name = kind == PunchSourceKind.TimeClock ? clocks.GetValueOrDefault(r.Source[PunchSourceKind.TimeClockPrefix.Length..]) : null;
            return new AttendancePunchDto(r.OccurredAt, kind, r.Source, name, counted.Contains(r.OccurredAt));
        }).ToList();
    }

    private async Task<IReadOnlyList<AttendanceUncountedPunchDto>> UncountedMobileAsync(Guid employeeId, ShiftEvaluation e, CancellationToken cancellationToken)
    {
        var (from, to) = AcceptRange(e);
        return await db.MobilePunches.AsNoTracking()
            .Where(p => p.EmployeeId == employeeId && p.OccurredAt >= from && p.OccurredAt < to && p.Status != MobilePunchStatus.Accepted)
            .OrderBy(p => p.OccurredAt)
            .Select(p => new AttendanceUncountedPunchDto(p.Id, p.OccurredAt, p.Status.ToString(), p.ReviewReason))
            .ToListAsync(cancellationToken);
    }

    public async Task<Result<AttendanceDto>> Handle(CreateManualAttendanceCommand command, CancellationToken cancellationToken)
    {
        if (!await humanResource.EmployeeExistsAsync(command.EmployeeId, cancellationToken)) return CommonErrors.ReferenceNotFound("Employee", "employeeId");
        if (!await access.CanAccessAsync(TimePermissions.AttendanceCreate, command.EmployeeId, cancellationToken)) return CommonErrors.NotFound("Employee");
        var period = await db.AttendancePeriods.FirstOrDefaultAsync(p => p.Status == AttendancePeriodStatus.Open && p.StartDate <= command.WorkDate
                                                                         && p.EndDate >= command.WorkDate, cancellationToken);
        if (period is null) return TimeErrors.NoOpenPeriod;
        if (await db.Attendances.AnyAsync(a => a.PeriodId == period.Id && a.EmployeeId == command.EmployeeId && a.WorkDate == command.WorkDate,
                cancellationToken))
            return TimeErrors.AttendanceExists;

        var shift = await db.ShiftAssignments.Where(a => a.EmployeeId == command.EmployeeId && a.WorkDate == command.WorkDate
                                                         && a.Status == ShiftAssignmentStatus.Planned)
            .Select(a => (Guid?)a.Id).FirstOrDefaultAsync(cancellationToken);
        var attendance = Attendance.CreateManual(currentUser.CompanyId, command.EmployeeId, period.Id, command.WorkDate, command.WorkedMinutes, shift);
        db.Attendances.Add(attendance);
        await db.SaveChangesAsync(cancellationToken);
        return attendance.ToDto();
    }

    public async Task<Result<AttendanceDto>> Handle(UpdateManualAttendanceCommand command, CancellationToken cancellationToken)
    {
        var attendance = await FindAsync(TimePermissions.AttendanceUpdate, command.Id, cancellationToken);
        if (attendance is null) return CommonErrors.NotFound(nameof(Attendance));
        var version = db.CheckAndTrackVersion(attendance, command.RowVersion);
        if (version.IsFailure) return version.Error;
        (await db.AttendancePeriods.FirstAsync(p => p.Id == attendance.PeriodId, cancellationToken)).EnsureOpen();
        attendance.UpdateManual(command.WorkedMinutes);
        await db.SaveChangesAsync(cancellationToken);
        return attendance.ToDto();
    }

    public async Task<Result<WorkflowInstanceDto>> Handle(SubmitAttendanceCommand command, CancellationToken cancellationToken) =>
        await FindAsync(TimePermissions.AttendanceSubmit, command.Id, cancellationToken) is null
            ? CommonErrors.NotFound(nameof(Attendance))
            : await workflow.SubmitAsync(ManualAttendanceWorkflow.Type, command.Id, cancellationToken);

    public async Task<Result<AttendanceAdjustmentDto>> Handle(CreateAttendanceAdjustmentCommand command, CancellationToken cancellationToken)
    {
        var attendance = await FindAsync(TimePermissions.AdjustmentCreate, command.AttendanceId, cancellationToken);
        if (attendance is null) return CommonErrors.NotFound(nameof(Attendance));
        (await db.AttendancePeriods.FirstAsync(p => p.Id == attendance.PeriodId, cancellationToken)).EnsureOpen();
        if (attendance.Status == AttendanceStatus.Draft) return TimeErrors.AttendanceNotDraft; // công nhập tay nháp: sửa trực tiếp

        var adjustment = AttendanceAdjustment.Create(currentUser.CompanyId, attendance.Id, command.Reason, command.Value);
        db.AttendanceAdjustments.Add(adjustment);
        await db.SaveChangesAsync(cancellationToken);
        return adjustment.ToDto();
    }

    public async Task<Result<WorkflowInstanceDto>> Handle(SubmitAttendanceAdjustmentCommand command, CancellationToken cancellationToken)
    {
        var adjustment = await db.AttendanceAdjustments.AsNoTracking().FirstOrDefaultAsync(j => j.Id == command.Id, cancellationToken);
        if (adjustment is null || await FindAsync(TimePermissions.AdjustmentSubmit, adjustment.AttendanceId, cancellationToken) is null)
            return CommonErrors.NotFound(nameof(AttendanceAdjustment));
        return await workflow.SubmitAsync(AdjustmentWorkflow.Type, command.Id, cancellationToken);
    }

    public async Task<Result<AttendanceReportDto>> Handle(GetAttendanceReportQuery query, CancellationToken cancellationToken)
    {
        var period = await db.AttendancePeriods.AsNoTracking().FirstOrDefaultAsync(p => p.Id == query.PeriodId, cancellationToken);
        if (period is null) return CommonErrors.NotFound(nameof(AttendancePeriod));
        var allowed = await access.EmployeesAsync(TimePermissions.AttendanceRead, cancellationToken);
        var rows = await db.Attendances.AsNoTracking().Where(a => a.PeriodId == period.Id)
            .WhereIf(allowed is not null, a => allowed!.Contains(a.EmployeeId)).ToListAsync(cancellationToken);
        var employeeIds = rows.Select(r => r.EmployeeId).Distinct().ToList();
        var details = (await engine.EvaluateAsync(period, employeeIds, null, cancellationToken))
            .ToDictionary(e => (e.Assignment.EmployeeId, e.Assignment.WorkDate), e => e.Result);
        var contacts = (await humanResource.GetEmployeeContactsAsync(employeeIds, period.EndDate, cancellationToken)).ToDictionary(c => c.EmployeeId);

        var report = rows.GroupBy(r => r.EmployeeId).Select(g =>
        {
            var d = g.Where(r => !r.IsManual).Select(r => details.GetValueOrDefault((r.EmployeeId, r.WorkDate))).OfType<DayResult>().ToList();
            var contact = contacts.GetValueOrDefault(g.Key);
            return new AttendanceReportRowDto(g.Key, contact?.Code, contact?.Name, g.Count(),
                g.Count(r => r.Status == AttendanceStatus.Present), g.Count(r => r.Status == AttendanceStatus.Late_Or_Early),
                g.Count(r => r.Status == AttendanceStatus.Incomplete), g.Count(r => r.Status == AttendanceStatus.Absent),
                g.Count(r => r.Status == AttendanceStatus.Leave), g.Sum(r => r.WorkedMinutes), g.Sum(r => r.ApprovedOvertimeMinutes),
                d.Sum(x => x.LateMinutes), d.Sum(x => x.EarlyMinutes), d.Sum(x => x.OutsideShiftMinutes));
        }).OrderBy(r => r.EmployeeCode).ToList();

        if (query.Export)
        {
            db.RecordAccess("Attendance_Report", period.Id, "Export", new { period.Code, period.VersionNumber });
            await db.SaveChangesAsync(cancellationToken);
        }
        return new AttendanceReportDto(period.Id, period.Code, period.VersionNumber, period.Status.ToString(), period.StartDate, period.EndDate, report);
    }

    private async Task<Attendance?> FindAsync(string permission, Guid id, CancellationToken cancellationToken)
    {
        var attendance = await db.Attendances.FirstOrDefaultAsync(a => a.Id == id, cancellationToken);
        return attendance is not null && await access.CanAccessAsync(permission, attendance.EmployeeId, cancellationToken) ? attendance : null;
    }
}

public static class AttendanceReportCsv
{
    public static byte[] Write(AttendanceReportDto report) =>
        Csv.Write(new[]
            {
                new[] { "Attendance_Period_Code", "Attendance_Period_Version_Number", "Employee_Code", "Employee_Name", "So_Ngay", "Present",
                    "Late_Or_Early", "Incomplete", "Absent", "Leave", "Attendance_Worked_Minutes", "Attendance_Approved_Overtime_Minutes",
                    "Phut_Di_Muon", "Phut_Ve_Som", "Phut_Ngoai_Ca" },
            }
            .Concat(report.Employees.Select(e => new[]
            {
                report.Code, report.VersionNumber.ToString(), e.EmployeeCode, e.EmployeeName, e.Days.ToString(), e.Present.ToString(),
                e.LateOrEarly.ToString(), e.Incomplete.ToString(), e.Absent.ToString(), e.Leave.ToString(), e.WorkedMinutes.ToString(),
                e.ApprovedOvertimeMinutes.ToString(), e.LateMinutes.ToString(), e.EarlyMinutes.ToString(), e.OutsideShiftMinutes.ToString(),
            })));
}

internal static class RecordVersion
{
    /// <summary>Phiên bản hồ sơ cho SYS (BR-WF-01): Row_Version + thời điểm sửa cuối.</summary>
    public static string Of(AuditableEntity _, byte[] rowVersion, DateTimeOffset? updatedAt, DateTimeOffset createdAt) =>
        $"{Convert.ToBase64String(rowVersion)}|{(updatedAt ?? createdAt).UtcTicks}";
}

/// <summary>Công nhập tay là hồ sơ nguồn quy trình xác nhận (Resource_Type = "Attendance", API-TIME-05).</summary>
internal sealed class ManualAttendanceWorkflow(ITimeDbContext db, ILogger<ManualAttendanceWorkflow> logger) : IWorkflowResourceProvider, IWorkflowOutcomeHandler
{
    public const string Type = nameof(Attendance);

    public string ResourceType => Type;

    public async Task<Result<WorkflowResourceSnapshot>> GetSnapshotAsync(Guid resourceId, CancellationToken cancellationToken = default)
    {
        var a = await db.Attendances.AsNoTracking().FirstOrDefaultAsync(x => x.Id == resourceId, cancellationToken);
        if (a is null) return CommonErrors.NotFound(nameof(Attendance));
        if (!a.IsManual) return TimeErrors.AttendanceNotManual;
        if (a.Status != AttendanceStatus.Draft) return TimeErrors.AttendanceNotDraft;
        if (!await db.AttendancePeriods.AnyAsync(p => p.Id == a.PeriodId && p.Status == AttendancePeriodStatus.Open, cancellationToken))
            return TimeErrors.PeriodNotOpen;
        return new WorkflowResourceSnapshot(RecordVersion.Of(a, a.RowVersion, a.UpdatedAt, a.CreatedAt), a.CreatedByUserId, null);
    }

    public async Task ApplyAsync(WorkflowCompletion completion, CancellationToken cancellationToken = default)
    {
        if (completion.Outcome != WorkflowOutcome.Approved) return;
        var a = await db.Attendances.FirstOrDefaultAsync(x => x.Id == completion.ResourceId, cancellationToken);
        if (a is null || a.Status != AttendanceStatus.Draft) return;
        if (RecordVersion.Of(a, a.RowVersion, a.UpdatedAt, a.CreatedAt) != completion.ResourceVersion
            || !await db.AttendancePeriods.AnyAsync(p => p.Id == a.PeriodId && p.Status == AttendancePeriodStatus.Open, cancellationToken))
        {
            logger.LogWarning("Công {AttendanceId} đã đổi hoặc kỳ đã khóa sau khi trình (quy trình {InstanceId}).", a.Id, completion.InstanceId);
            return;
        }
        a.ConfirmManual();
        await db.SaveChangesAsync(cancellationToken);
    }
}

/// <summary>
/// Giải trình là hồ sơ nguồn quy trình duyệt (Resource_Type = "Attendance_Adjustment", FR-TIME-006). Duyệt xong: giải trình Approved và công
/// được tính lại (công từ lượt) hoặc áp trực tiếp (công nhập tay đã xác nhận). Kỳ đã khóa → không áp, cần mở khóa và trình lại.
/// </summary>
internal sealed class AdjustmentWorkflow(ITimeDbContext db, AttendanceEngine engine, ILogger<AdjustmentWorkflow> logger)
    : IWorkflowResourceProvider, IWorkflowOutcomeHandler
{
    public const string Type = "Attendance_Adjustment";

    public string ResourceType => Type;

    public async Task<Result<WorkflowResourceSnapshot>> GetSnapshotAsync(Guid resourceId, CancellationToken cancellationToken = default)
    {
        var j = await db.AttendanceAdjustments.AsNoTracking().FirstOrDefaultAsync(x => x.Id == resourceId, cancellationToken);
        if (j is null) return CommonErrors.NotFound(nameof(AttendanceAdjustment));
        if (!j.IsDraft) return TimeErrors.AdjustmentNotDraft;
        var periodOpen = await (from a in db.Attendances
                                join p in db.AttendancePeriods on a.PeriodId equals p.Id
                                where a.Id == j.AttendanceId
                                select p.Status == AttendancePeriodStatus.Open).FirstOrDefaultAsync(cancellationToken);
        if (!periodOpen) return TimeErrors.PeriodNotOpen;
        return new WorkflowResourceSnapshot(RecordVersion.Of(j, j.RowVersion, j.UpdatedAt, j.CreatedAt), j.CreatedByUserId, null);
    }

    public async Task ApplyAsync(WorkflowCompletion completion, CancellationToken cancellationToken = default)
    {
        var j = await db.AttendanceAdjustments.FirstOrDefaultAsync(x => x.Id == completion.ResourceId, cancellationToken);
        if (j is null) return;
        if (!j.IsDraft)
        {
            // Xử lý lại sau khi bước tính công lỗi (Outbox thử lại): công tính từ lượt được tính lại (idempotent); công nhập tay đã áp cùng lần duyệt.
            if (completion.Outcome == WorkflowOutcome.Approved && j.Status == AttendanceAdjustmentStatus.Approved)
            {
                var row = await db.Attendances.FirstAsync(a => a.Id == j.AttendanceId, cancellationToken);
                var open = await db.AttendancePeriods.FirstAsync(p => p.Id == row.PeriodId, cancellationToken);
                if (!row.IsManual && open.IsOpen)
                {
                    await engine.CalculateAsync(open, [row.EmployeeId], [row.WorkDate], cancellationToken);
                    await db.SaveChangesAsync(cancellationToken);
                }
            }
            return;
        }
        if (completion.Outcome == WorkflowOutcome.Rejected)
        {
            j.Reject();
            await db.SaveChangesAsync(cancellationToken);
            return;
        }
        if (completion.Outcome != WorkflowOutcome.Approved) return;

        var attendance = await db.Attendances.FirstAsync(a => a.Id == j.AttendanceId, cancellationToken);
        var period = await db.AttendancePeriods.FirstAsync(p => p.Id == attendance.PeriodId, cancellationToken);
        if (!period.IsOpen || RecordVersion.Of(j, j.RowVersion, j.UpdatedAt, j.CreatedAt) != completion.ResourceVersion)
        {
            logger.LogWarning("Giải trình {AdjustmentId} không áp được: kỳ đã khóa hoặc hồ sơ đổi (quy trình {InstanceId}).", j.Id, completion.InstanceId);
            return;
        }

        j.Approve();
        if (attendance.IsManual)
        {
            attendance.ApplyManualAdjustment(j.Value); // cùng một lần ghi với trạng thái duyệt
            await db.SaveChangesAsync(cancellationToken);
            return;
        }
        await db.SaveChangesAsync(cancellationToken); // bộ tính công đọc giải trình đã duyệt từ CSDL
        await engine.CalculateAsync(period, [attendance.EmployeeId], [attendance.WorkDate], cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
    }
}
