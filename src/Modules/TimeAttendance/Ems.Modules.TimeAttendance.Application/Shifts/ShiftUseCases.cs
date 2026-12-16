using System.Globalization;
using Ems.BuildingBlocks.Application.Errors;
using Ems.BuildingBlocks.Application.Imports;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Paging;
using Ems.BuildingBlocks.Application.Persistence;
using Ems.BuildingBlocks.Application.Security;
using Ems.BuildingBlocks.Application.Validation;
using Ems.Modules.HumanResource.Contracts;
using Ems.Modules.TimeAttendance.Contracts;
using Ems.Modules.TimeAttendance.Domain;
using Ems.SharedKernel.Results;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace Ems.Modules.TimeAttendance.Application.Shifts;

// FR-TIME-001 (ca thường, qua đêm, nghỉ giữa ca, lịch làm việc), FR-TIME-002 (nhận dữ liệu gốc, chống trùng), API-TIME-09.

[RequirePermission(TimePermissions.WorkShiftRead)]
public sealed record ListWorkShiftsQuery(PageRequest Page, string? Search) : IQuery<PagedResult<WorkShiftDto>>;

[RequirePermission(TimePermissions.WorkShiftManage)]
public sealed record CreateWorkShiftCommand(string Code, string Name, TimeOnly StartTime, TimeOnly EndTime, bool CrossesMidnight, int BreakMinutes)
    : ICommand<WorkShiftDto>;

/// <summary>Đổi tên luôn được; đổi giờ/nghỉ/loại ca chỉ khi ca chưa được phân (BR-TIME-01).</summary>
[RequirePermission(TimePermissions.WorkShiftManage)]
public sealed record UpdateWorkShiftCommand(Guid Id, byte[] RowVersion, string Code, string Name, TimeOnly StartTime, TimeOnly EndTime,
    bool CrossesMidnight, int BreakMinutes) : ICommand<WorkShiftDto>;

[RequirePermission(TimePermissions.ShiftAssignmentRead)]
public sealed record ListShiftAssignmentsQuery(Guid? EmployeeId, DateOnly From, DateOnly To) : IQuery<IReadOnlyList<ShiftAssignmentDto>>;

/// <summary>
/// Phân ca cho nhiều người trong [FromDate, ToDate]. Chốt 2026-12-11: mỗi ngày tối đa một ca chính, thêm được ca làm thêm/trực không chồng giờ – người có
/// quyền phân ca (trong phạm vi của mình, vd khoa) phân được, không cần duyệt và không cần quyền xem công.
/// </summary>
[RequirePermission(TimePermissions.ShiftAssignmentManage)]
public sealed record AssignShiftsCommand(IReadOnlyList<Guid> EmployeeIds, Guid WorkShiftId, DateOnly FromDate, DateOnly ToDate)
    : ICommand<IReadOnlyList<ShiftAssignmentDto>>;

[RequirePermission(TimePermissions.ShiftAssignmentManage)]
public sealed record CancelShiftAssignmentCommand(Guid Id, byte[] RowVersion) : ICommand<ShiftAssignmentDto>;

/// <summary>API-TIME-09: nhận lô lượt chấm công từ một nguồn (máy, tệp, ứng dụng).</summary>
[RequirePermission(TimePermissions.RawImport)]
public sealed record ImportAttendanceRawCommand(string Source, IReadOnlyList<RawPunchRequest> Events) : ICommand<RawImportResultDto>;

[RequirePermission(TimePermissions.RawRead)]
public sealed record ListAttendanceRawQuery(Guid EmployeeId, DateTimeOffset From, DateTimeOffset To) : IQuery<IReadOnlyList<AttendanceRawDto>>;

internal sealed class CreateWorkShiftValidator : AbstractValidator<CreateWorkShiftCommand>
{
    public CreateWorkShiftValidator()
    {
        RuleFor(x => x.Code).RequiredText(30);
        RuleFor(x => x.Name).RequiredText(200);
    }
}

internal sealed class AssignShiftsValidator : AbstractValidator<AssignShiftsCommand>
{
    public AssignShiftsValidator()
    {
        RuleFor(x => x.EmployeeIds).NotEmpty();
        RuleFor(x => x.WorkShiftId).RequiredId();
        RuleFor(x => x.ToDate).GreaterThanOrEqualTo(x => x.FromDate).WithMessage(_ => Texts.T("Đến ngày không được trước từ ngày."));
        RuleFor(x => x).Must(x => x.ToDate.DayNumber - x.FromDate.DayNumber < 366).WithName("ToDate").WithMessage(_ => Texts.T("Phân ca tối đa 366 ngày mỗi lần."));
    }
}

internal sealed class ImportAttendanceRawValidator : AbstractValidator<ImportAttendanceRawCommand>
{
    public ImportAttendanceRawValidator()
    {
        RuleFor(x => x.Source).RequiredText(100);
        RuleFor(x => x.Events).Cascade(CascadeMode.Stop).NotEmpty().Must(e => e.Count <= 10_000).WithMessage(_ => Texts.T("Tối đa 10.000 lượt mỗi lô."));
    }
}

internal sealed class ShiftHandlers(ITimeDbContext db, ICurrentUser currentUser, TimeAccess access, IHumanResourceModuleApi humanResource,
    ShiftPlanner planner) :
    IQueryHandler<ListWorkShiftsQuery, PagedResult<WorkShiftDto>>,
    ICommandHandler<CreateWorkShiftCommand, WorkShiftDto>,
    ICommandHandler<UpdateWorkShiftCommand, WorkShiftDto>,
    IQueryHandler<ListShiftAssignmentsQuery, IReadOnlyList<ShiftAssignmentDto>>,
    ICommandHandler<AssignShiftsCommand, IReadOnlyList<ShiftAssignmentDto>>,
    ICommandHandler<CancelShiftAssignmentCommand, ShiftAssignmentDto>
{
    private static readonly SortMap<WorkShift> Sort = new SortMap<WorkShift>().Add("code", s => s.Code).Add("name", s => s.Name).Default("code");

    public Task<Result<PagedResult<WorkShiftDto>>> Handle(ListWorkShiftsQuery query, CancellationToken cancellationToken)
    {
        var search = query.Search?.Trim();
        return db.WorkShifts.AsNoTracking().WhereIf(!string.IsNullOrEmpty(search), s => s.Code.Contains(search!) || s.Name.Contains(search!))
            .ToPageAsync(query.Page, Sort, WorkShiftMappings.Projection, cancellationToken);
    }

    public async Task<Result<WorkShiftDto>> Handle(CreateWorkShiftCommand command, CancellationToken cancellationToken)
    {
        var code = command.Code.Trim();
        if (await db.WorkShifts.AnyAsync(s => s.Code == code, cancellationToken)) return CommonErrors.DuplicateCode(nameof(WorkShift), code);
        var shift = WorkShift.Create(currentUser.CompanyId, code, command.Name, command.StartTime, command.EndTime, command.CrossesMidnight, command.BreakMinutes);
        db.WorkShifts.Add(shift);
        await db.SaveChangesAsync(cancellationToken);
        return shift.ToDto();
    }

    public async Task<Result<WorkShiftDto>> Handle(UpdateWorkShiftCommand command, CancellationToken cancellationToken)
    {
        var shift = await db.WorkShifts.FirstOrDefaultAsync(s => s.Id == command.Id, cancellationToken);
        if (shift is null) return CommonErrors.NotFound(nameof(WorkShift));
        var version = db.CheckAndTrackVersion(shift, command.RowVersion);
        if (version.IsFailure) return version.Error;
        if (!string.Equals(command.Code.Trim(), shift.Code, StringComparison.Ordinal)) return TimeErrors.ShiftInUse;

        if (!shift.HasSameTimes(command.StartTime, command.EndTime, command.CrossesMidnight, command.BreakMinutes))
        {
            if (await db.ShiftAssignments.AnyAsync(a => a.WorkShiftId == shift.Id, cancellationToken)) return TimeErrors.ShiftInUse;
            shift.SetTimes(command.StartTime, command.EndTime, command.CrossesMidnight, command.BreakMinutes);
        }
        shift.Rename(command.Name);
        await db.SaveChangesAsync(cancellationToken);
        return shift.ToDto();
    }

    public async Task<Result<IReadOnlyList<ShiftAssignmentDto>>> Handle(ListShiftAssignmentsQuery query, CancellationToken cancellationToken)
    {
        var allowed = await access.EmployeesAsync(TimePermissions.ShiftAssignmentRead, cancellationToken);
        var items = await db.ShiftAssignments.AsNoTracking()
            .Where(a => a.WorkDate >= query.From && a.WorkDate <= query.To)
            .WhereIf(query.EmployeeId.HasValue, a => a.EmployeeId == query.EmployeeId)
            .WhereIf(allowed is not null, a => allowed!.Contains(a.EmployeeId))
            .OrderBy(a => a.WorkDate).Select(ShiftAssignmentMappings.Projection).ToListAsync(cancellationToken);
        return Result.Success<IReadOnlyList<ShiftAssignmentDto>>(items);
    }

    public async Task<Result<IReadOnlyList<ShiftAssignmentDto>>> Handle(AssignShiftsCommand command, CancellationToken cancellationToken)
    {
        if (!await db.WorkShifts.AnyAsync(s => s.Id == command.WorkShiftId, cancellationToken))
            return CommonErrors.ReferenceNotFound(nameof(WorkShift), "workShiftId");
        var employees = command.EmployeeIds.Distinct().ToList();
        var existing = await humanResource.GetExistingEmployeeIdsAsync(employees, cancellationToken);
        var scope = await access.EmployeesAsync(TimePermissions.ShiftAssignmentManage, cancellationToken);
        foreach (var employee in employees)
        {
            if (!existing.Contains(employee)) return CommonErrors.ReferenceNotFound("Employee", "employeeIds");
            if (scope is not null && !scope.Contains(employee)) return CommonErrors.NotFound("Employee");
        }
        // Kỳ đã khóa giữ nguyên (FR-TIME-007): không phân ca mới vào ngày thuộc kỳ đang khóa.
        if (await db.AttendancePeriods.AnyAsync(p => p.Status == AttendancePeriodStatus.Locked && p.StartDate <= command.ToDate && p.EndDate >= command.FromDate,
                cancellationToken))
            return TimeErrors.PeriodNotOpen;

        return await planner.ExclusiveAsync(async () =>
        {
            await planner.LoadAsync(employees, command.FromDate, command.ToDate, null, cancellationToken);
            await planner.LoadShiftsAsync([command.WorkShiftId], cancellationToken);
            var created = new List<ShiftAssignment>();
            foreach (var employee in employees)
                for (var day = command.FromDate; day <= command.ToDate; day = day.AddDays(1))
                {
                    if (planner.Check(employee, command.WorkShiftId, day) is { } conflict) return Result.Failure<IReadOnlyList<ShiftAssignmentDto>>(conflict);
                    planner.Accept(employee, command.WorkShiftId, day);
                    created.Add(ShiftAssignment.Create(currentUser.CompanyId, employee, command.WorkShiftId, day));
                }
            db.ShiftAssignments.AddRange(created);
            await db.SaveChangesAsync(cancellationToken);
            return Result.Success<IReadOnlyList<ShiftAssignmentDto>>(created.Select(a => a.ToDto()).ToList());
        }, cancellationToken);
    }

    public async Task<Result<ShiftAssignmentDto>> Handle(CancelShiftAssignmentCommand command, CancellationToken cancellationToken)
    {
        var assignment = await db.ShiftAssignments.FirstOrDefaultAsync(a => a.Id == command.Id, cancellationToken);
        if (assignment is null || !await access.CanAccessAsync(TimePermissions.ShiftAssignmentManage, assignment.EmployeeId, cancellationToken))
            return CommonErrors.NotFound(nameof(ShiftAssignment));
        var version = db.CheckAndTrackVersion(assignment, command.RowVersion);
        if (version.IsFailure) return version.Error;
        if (await db.AttendancePeriods.AnyAsync(p => p.Status == AttendancePeriodStatus.Locked && p.StartDate <= assignment.WorkDate
                                                     && p.EndDate >= assignment.WorkDate, cancellationToken))
            return TimeErrors.PeriodNotOpen;
        // Ngày đã có công tính từ ca này: công đã tính chỉ đổi qua giải trình được duyệt (FR-TIME-006) – hủy ca sẽ để lại dòng công không còn ca.
        if (await db.Attendances.AnyAsync(a => a.EmployeeId == assignment.EmployeeId && a.WorkDate == assignment.WorkDate, cancellationToken))
            return Error.Conflict("TIME_ATTENDANCE_ALREADY_CALCULATED",
                "Ngày này đã có công: không hủy phân ca; điều chỉnh công qua giải trình được duyệt (FR-TIME-006).");
        assignment.Cancel();
        await db.SaveChangesAsync(cancellationToken);
        return assignment.ToDto();
    }
}

/// <summary>Một lượt cần nhận (từ API hoặc tệp CSV).</summary>
/// <param name="EmployeeId">Đã xác định sẵn nhân viên (vd máy chấm công tra mã chấm công) – bỏ qua tra theo mã nhân viên.</param>
internal sealed record RawPunch(int Index, string? EmployeeCode, string? Source, string? SourceEventId, DateTimeOffset? OccurredAt, string? PayloadHash,
    Guid? EmployeeId = null);

/// <summary>
/// Nhận lượt gốc (FR-TIME-002, BR-INT-01): chống trùng theo (nguồn, mã sự kiện) – gửi lại cùng nội dung bỏ qua; cùng mã khác nội dung là xung đột,
/// KHÔNG ghi đè (Audit_Log ghi lại để đối soát). Lượt gốc chỉ thêm. Unique index (công ty, nguồn, mã sự kiện) chặn hai lô song song.
/// </summary>
internal sealed class RawIngestion(ITimeDbContext db, ICurrentUser currentUser, IHumanResourceModuleApi humanResource)
{
    public sealed record Outcome(int Index, string? SourceEventId, string Kind, string? Message);

    public async Task<IReadOnlyList<Outcome>> CheckAndAddAsync(IReadOnlyList<RawPunch> punches, bool write, CancellationToken cancellationToken)
    {
        var codes = punches.Select(p => p.EmployeeCode).Where(c => !string.IsNullOrWhiteSpace(c)).Select(c => c!.Trim()).Distinct().ToList();
        var employees = await humanResource.FindEmployeeIdsByCodesAsync(codes, cancellationToken);
        var keys = punches.Where(p => p.Source is not null && p.SourceEventId is not null).Select(p => p.SourceEventId!.Trim()).Distinct().ToList();
        var existing = await db.AttendanceRaws.Where(r => keys.Contains(r.SourceEventId)).ToListAsync(cancellationToken);
        var seen = new Dictionary<(string, string), AttendanceRaw>();
        var outcomes = new List<Outcome>();

        foreach (var p in punches)
        {
            var errors = new List<string>();
            if (string.IsNullOrWhiteSpace(p.Source) || p.Source.Trim().Length > 100) errors.Add(Texts.T("Thiếu nguồn hoặc quá 100 ký tự."));
            if (string.IsNullOrWhiteSpace(p.SourceEventId) || p.SourceEventId.Trim().Length > 150) errors.Add(Texts.T("Thiếu mã sự kiện nguồn hoặc quá 150 ký tự."));
            if (p.OccurredAt is null) errors.Add(Texts.T("Thiếu hoặc sai thời điểm (ISO 8601 có múi giờ)."));
            if (p.PayloadHash is { } h && !string.IsNullOrWhiteSpace(h) && h.Trim().Length != 64) errors.Add(Texts.T("Mã băm phải có 64 ký tự."));
            Guid employeeId = default;
            if (p.EmployeeId is { } known) employeeId = known;
            else if (string.IsNullOrWhiteSpace(p.EmployeeCode) || !employees.TryGetValue(p.EmployeeCode.Trim(), out employeeId))
                errors.Add(Texts.F("Không tìm thấy nhân viên mã '{0}'.", p.EmployeeCode));
            if (errors.Count > 0)
            {
                outcomes.Add(new Outcome(p.Index, p.SourceEventId, "Error", string.Join(" ", errors)));
                continue;
            }

            var key = (p.Source!.Trim(), p.SourceEventId!.Trim());
            var prior = existing.FirstOrDefault(r => r.Source == key.Item1 && r.SourceEventId == key.Item2) ?? seen.GetValueOrDefault(key);
            if (prior is not null)
            {
                outcomes.Add(prior.SameAs(employeeId, p.OccurredAt!.Value, p.PayloadHash)
                    ? new Outcome(p.Index, key.Item2, "Duplicate", null)
                    : new Outcome(p.Index, key.Item2, "Conflict", Texts.T(TimeErrors.RawConflict.Message)));
                continue;
            }

            var raw = AttendanceRaw.Create(currentUser.CompanyId, employeeId, key.Item1, key.Item2, p.OccurredAt!.Value, p.PayloadHash);
            seen[key] = raw;
            if (write) db.AttendanceRaws.Add(raw);
            outcomes.Add(new Outcome(p.Index, key.Item2, "Created", null));
        }

        if (write)
        {
            var conflicts = outcomes.Where(o => o.Kind == "Conflict").Select(o => o.SourceEventId).ToList();
            if (conflicts.Count > 0) db.RecordAccess("Attendance_Raw", null, "Import_Conflict", new { conflicts });
            await db.SaveChangesAsync(cancellationToken);
        }
        return outcomes;
    }
}

internal sealed class RawHandlers(ITimeDbContext db, RawIngestion ingestion, TimeAccess access) :
    ICommandHandler<ImportAttendanceRawCommand, RawImportResultDto>,
    IQueryHandler<ListAttendanceRawQuery, IReadOnlyList<AttendanceRawDto>>
{
    public async Task<Result<RawImportResultDto>> Handle(ImportAttendanceRawCommand command, CancellationToken cancellationToken)
    {
        var outcomes = await ingestion.CheckAndAddAsync(
            command.Events.Select((e, i) => new RawPunch(i, e.EmployeeCode, command.Source, e.SourceEventId, e.OccurredAt, e.PayloadHash)).ToList(),
            write: true, cancellationToken);
        RawImportIssueDto Issue(RawIngestion.Outcome o) => new(o.Index, o.SourceEventId, o.Message ?? string.Empty);
        return new RawImportResultDto(outcomes.Count(o => o.Kind == "Created"), outcomes.Count(o => o.Kind == "Duplicate"),
            outcomes.Where(o => o.Kind == "Conflict").Select(Issue).ToList(), outcomes.Where(o => o.Kind == "Error").Select(Issue).ToList());
    }

    public async Task<Result<IReadOnlyList<AttendanceRawDto>>> Handle(ListAttendanceRawQuery query, CancellationToken cancellationToken)
    {
        if (!await access.CanAccessAsync(TimePermissions.RawRead, query.EmployeeId, cancellationToken)) return CommonErrors.NotFound("Employee");
        var items = await db.AttendanceRaws.AsNoTracking()
            .Where(r => r.EmployeeId == query.EmployeeId && r.OccurredAt >= query.From && r.OccurredAt < query.To)
            .OrderBy(r => r.OccurredAt).Select(AttendanceRawMappings.Projection).ToListAsync(cancellationToken);
        return Result.Success<IReadOnlyList<AttendanceRawDto>>(items);
    }
}

/// <summary>Nhập lượt chấm công bằng tệp CSV qua Import_Batch (FR-SYS-006, FR-TIME-002). Lượt đã có báo "trùng"/"xung đột", không tạo thêm.</summary>
internal sealed class AttendanceRawImportHandler(RawIngestion ingestion) : IImportHandler
{
    private const string Code = "Employee_Code";
    private const string Source = "Attendance_Raw_Source";
    private const string EventId = "Attendance_Raw_Source_Event_ID";
    private const string OccurredAt = "Attendance_Raw_Occurred_At";
    private const string Hash = "Attendance_Raw_Payload_Hash";

    public string ImportType => "Attendance_Raw";

    public string RequiredPermission => TimePermissions.RawImport;

    public IReadOnlyList<ImportColumn> Columns { get; } =
    [
        new(Code, true, "Mã nhân viên"),
        new(Source, true, "Mã nguồn dữ liệu (máy, tệp, ứng dụng), tối đa 100 ký tự"),
        new(EventId, true, "Mã sự kiện của nguồn – dùng chống trùng, tối đa 150 ký tự"),
        new(OccurredAt, true, "Thời điểm ISO 8601 có múi giờ, vd 2026-11-10T07:58:00+07:00"),
        new(Hash, false, "Mã SHA-256 nội dung nguồn (64 ký tự)"),
    ];

    public Task<IReadOnlyList<ImportRowResult>> ValidateAsync(IReadOnlyList<ImportRow> rows, CancellationToken cancellationToken = default) =>
        RunAsync(rows, write: false, cancellationToken);

    public Task<IReadOnlyList<ImportRowResult>> ImportAsync(IReadOnlyList<ImportRow> rows, CancellationToken cancellationToken = default) =>
        RunAsync(rows, write: true, cancellationToken);

    /// <summary>NFR-TIME-001: thời điểm phải ghi rõ múi giờ (Z hoặc ±hh:mm) – không suy theo múi giờ máy chủ.</summary>
    private static bool HasExplicitOffset(string? value) =>
        value is { Length: > 10 } && System.Text.RegularExpressions.Regex.IsMatch(value.Trim(), @"(Z|[+-]\d{2}:?\d{2})$", System.Text.RegularExpressions.RegexOptions.IgnoreCase);

    private async Task<IReadOnlyList<ImportRowResult>> RunAsync(IReadOnlyList<ImportRow> rows, bool write, CancellationToken cancellationToken)
    {
        var punches = rows.Select(r => new RawPunch(r.LineNumber, r[Code], r[Source], r[EventId],
            HasExplicitOffset(r[OccurredAt]) && DateTimeOffset.TryParse(r[OccurredAt], CultureInfo.InvariantCulture, DateTimeStyles.None, out var at) ? at : null,
            r[Hash])).ToList();
        var outcomes = await ingestion.CheckAndAddAsync(punches, write, cancellationToken);
        return outcomes.Select(o => o.Kind switch
        {
            "Created" => ImportRowResult.Ok(o.Index),
            "Duplicate" => new ImportRowResult(o.Index, ["Lượt đã có (trùng mã sự kiện nguồn), không tạo thêm."]),
            _ => new ImportRowResult(o.Index, [o.Message ?? "Lỗi."]),
        }).ToList();
    }
}
