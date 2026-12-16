using System.Security.Cryptography;
using System.Text;
using Ems.BuildingBlocks.Application.Errors;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Persistence;
using Ems.BuildingBlocks.Application.Security;
using Ems.BuildingBlocks.Application.Validation;
using Ems.BuildingBlocks.Application.Workflow;
using Ems.Modules.Communication.Contracts;
using Ems.Modules.HumanResource.Contracts;
using Ems.Modules.Platform.Contracts;
using Ems.Modules.Security.Contracts;
using Ems.Modules.TimeAttendance.Contracts;
using Ems.Modules.TimeAttendance.Domain;
using Ems.SharedKernel.Results;
using Ems.SharedKernel.Time;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Ems.Modules.TimeAttendance.Application.Rosters;

// Phân ca bệnh viện (chốt 2026-11-14): mẫu xoay ca + lịch trực, định biên tối thiểu + ràng buộc cơ bản, tự động xếp ca đề xuất,
// bảng phân ca khoa/kỳ: trưởng khoa lập → SYS duyệt → công bố (ghi phân ca, báo nhân viên); sửa sau công bố = đổi ca có duyệt hoặc phiên bản mới.

/// <summary>Cấu hình mục "Attendance:Rostering".</summary>
public sealed class RosterOptions
{
    /// <summary>Nghỉ tối thiểu giữa hai ca (phút) khi ca không khai báo riêng – mặc định 11 giờ.</summary>
    public int MinRestMinutes { get; set; } = 660;

    /// <summary>Ngày lễ (chia đều ca ngày lễ). Chưa có lịch nghỉ lễ trong sổ 06 – khai báo ở cấu hình.</summary>
    public List<DateOnly> Holidays { get; set; } = [];
}

[RequirePermission(TimePermissions.RosterRead)]
public sealed record ListShiftSettingsQuery : IQuery<IReadOnlyList<ShiftSettingViewDto>>;

[RequirePermission(TimePermissions.RosterManage)]
public sealed record SaveShiftSettingCommand(Guid WorkShiftId, string Kind, bool IsNight, int RestAfterMinutes) : ICommand<ShiftSettingViewDto>;

[RequirePermission(TimePermissions.RosterRead)]
public sealed record ListRotationPatternsQuery : IQuery<IReadOnlyList<RotationPatternViewDto>>;

[RequirePermission(TimePermissions.RosterManage)]
public sealed record CreateRotationPatternCommand(string Code, string Name, IReadOnlyList<string?> Days) : ICommand<RotationPatternViewDto>;

[RequirePermission(TimePermissions.RosterManage)]
public sealed record UpdateRotationPatternCommand(Guid Id, byte[] RowVersion, string Name, IReadOnlyList<string?> Days, bool Active)
    : ICommand<RotationPatternViewDto>;

[RequirePermission(TimePermissions.RosterRead)]
public sealed record ListStaffingRequirementsQuery(Guid? DepartmentId) : IQuery<IReadOnlyList<StaffingRequirementDto>>;

[RequirePermission(TimePermissions.RosterManage)]
public sealed record CreateStaffingRequirementCommand(Guid DepartmentId, Guid WorkShiftId, Guid? PositionId, int MinCount, string DaysOfWeek)
    : ICommand<StaffingRequirementDto>;

[RequirePermission(TimePermissions.RosterManage)]
public sealed record UpdateStaffingRequirementCommand(Guid Id, byte[] RowVersion, Guid WorkShiftId, Guid? PositionId, int MinCount, string DaysOfWeek,
    bool Active) : ICommand<StaffingRequirementDto>;

[RequirePermission(TimePermissions.RosterRead)]
public sealed record ListRostersQuery(Guid? DepartmentId, DateOnly? From, DateOnly? To) : IQuery<IReadOnlyList<RosterDto>>;

[RequirePermission(TimePermissions.RosterRead)]
public sealed record GetRosterQuery(Guid Id) : IQuery<RosterViewDto>;

[RequirePermission(TimePermissions.RosterManage)]
public sealed record CreateRosterCommand(Guid DepartmentId, DateOnly StartDate, DateOnly EndDate) : ICommand<RosterViewDto>;

[RequirePermission(TimePermissions.RosterManage)]
public sealed record SetRosterCellsCommand(Guid Id, byte[] RowVersion, IReadOnlyList<RosterCellRequest> Cells) : ICommand<RosterViewDto>;

[RequirePermission(TimePermissions.RosterManage)]
public sealed record ApplyRotationPatternCommand(Guid Id, byte[] RowVersion, Guid RotationPatternId, IReadOnlyList<Guid> EmployeeIds, DateOnly? CycleStart,
    int Offset, bool StaggerEmployees, bool Overwrite) : ICommand<RosterViewDto>;

/// <summary>Xếp tự động theo định biên: giữ ô có sẵn, thêm ô "Auto"; thiếu người thì báo thiếu.</summary>
[RequirePermission(TimePermissions.RosterManage)]
public sealed record GenerateRosterCommand(Guid Id, byte[] RowVersion) : ICommand<RosterViewDto>;

[RequirePermission(TimePermissions.RosterSubmit)]
public sealed record SubmitRosterCommand(Guid Id) : ICommand<WorkflowInstanceDto>;

[RequirePermission(TimePermissions.RosterManage)]
public sealed record NewRosterVersionCommand(Guid Id, string Reason) : ICommand<RosterViewDto>;

[RequirePermission(TimePermissions.RosterManage)]
public sealed record CancelRosterCommand(Guid Id, byte[] RowVersion) : ICommand<RosterViewDto>;

internal sealed class PatternValidator : AbstractValidator<CreateRotationPatternCommand>
{
    public PatternValidator()
    {
        RuleFor(x => x.Code).RequiredText(30);
        RuleFor(x => x.Name).RequiredText(200);
        RuleFor(x => x.Days).NotNull();
    }
}

internal sealed class RequirementValidator : AbstractValidator<CreateStaffingRequirementCommand>
{
    public RequirementValidator()
    {
        RuleFor(x => x.DepartmentId).RequiredId();
        RuleFor(x => x.WorkShiftId).RequiredId();
        RuleFor(x => x.DaysOfWeek).RequiredText(20);
    }
}

internal sealed class NewVersionValidator : AbstractValidator<NewRosterVersionCommand>
{
    public NewVersionValidator() => RuleFor(x => x.Reason).RequiredText(1000);
}

internal sealed class ShiftSettingValidator : AbstractValidator<SaveShiftSettingCommand>
{
    public ShiftSettingValidator() => RuleFor(x => x.Kind).IsEnumName(typeof(WorkShiftSettingKind), caseSensitive: true);
}

/// <summary>Dữ liệu dùng chung cho kiểm/xếp ca: phạm vi khoa, ca + thuộc tính, nhân viên của khoa, ngày nghỉ phép đã duyệt, phân ca ngoài bảng.</summary>
public sealed class RosterSupport(ITimeDbContext db, IPermissionService permissions, IHumanResourceModuleApi humanResource, IOptions<TimeOptions> options)
{
    /// <summary>Khoa trong phạm vi quyền; null = mọi khoa (Company).</summary>
    public async Task<IReadOnlySet<Guid>?> DepartmentsAsync(string permission, CancellationToken cancellationToken)
    {
        var scopes = await permissions.GetScopesAsync(permission, cancellationToken);
        if (scopes.HasCompany()) return null;
        return scopes.DepartmentIds().ToHashSet();
    }

    public async Task<bool> CanAsync(string permission, Guid departmentId, CancellationToken cancellationToken) =>
        await DepartmentsAsync(permission, cancellationToken) is not { } set || set.Contains(departmentId);

    public async Task<IReadOnlyDictionary<Guid, PlannedShift>> ShiftsAsync(CancellationToken cancellationToken)
    {
        var shifts = await db.WorkShifts.AsNoTracking().ToListAsync(cancellationToken);
        var settings = await db.WorkShiftSettings.AsNoTracking().ToDictionaryAsync(s => s.WorkShiftId, cancellationToken);
        return shifts.ToDictionary(s => s.Id, s =>
        {
            var setting = settings.GetValueOrDefault(s.Id);
            return new PlannedShift(s.Id, s.Code, s, setting?.IsNight ?? s.CrossesMidnight, setting?.RestAfterMinutes ?? 0,
                setting?.Kind == WorkShiftSettingKind.Duty);
        });
    }

    /// <summary>Nhân viên có phân công chính tại khoa ở đầu hoặc cuối kỳ, kèm chức danh chính tại đầu kỳ.</summary>
    public async Task<List<PlanEmployee>> EmployeesAsync(Guid departmentId, DateOnly start, DateOnly end, IEnumerable<Guid> extra,
        CancellationToken cancellationToken)
    {
        var ids = (await humanResource.GetPrimaryEmployeeIdsAsync(departmentId, start, cancellationToken))
            .Union(await humanResource.GetPrimaryEmployeeIdsAsync(departmentId, end, cancellationToken)).Union(extra).Distinct().ToList();
        var contacts = (await humanResource.GetEmployeeContactsAsync(ids, start, cancellationToken)).ToDictionary(c => c.EmployeeId);
        // Phân công chính đầu kỳ, thiếu thì cuối kỳ – hai truy vấn cho cả khoa (trước đây 1–2 truy vấn mỗi nhân viên).
        var atStart = await humanResource.GetPrimaryPlacementsAsync(ids, start, cancellationToken);
        var missing = ids.Where(id => !atStart.ContainsKey(id)).ToList();
        var atEnd = missing.Count == 0 ? new Dictionary<Guid, EmployeePlacement>() : await humanResource.GetPrimaryPlacementsAsync(missing, end, cancellationToken);
        var result = new List<PlanEmployee>();
        foreach (var id in ids)
        {
            var placement = atStart.GetValueOrDefault(id) ?? atEnd.GetValueOrDefault(id);
            var contact = contacts.GetValueOrDefault(id);
            result.Add(new PlanEmployee(id, contact?.Code ?? id.ToString()[..8], contact?.Name ?? "", placement?.PositionId));
        }
        return result.OrderBy(e => e.Code, StringComparer.Ordinal).ToList();
    }

    /// <summary>Ngày (giờ Việt Nam) có đơn nghỉ đã duyệt.</summary>
    public async Task<Dictionary<Guid, IReadOnlySet<DateOnly>>> LeaveDaysAsync(IReadOnlyCollection<Guid> employeeIds, DateOnly start, DateOnly end,
        CancellationToken cancellationToken)
    {
        var from = EmsTime.StartOfLocalDayUtc(start.AddDays(-2));
        var to = EmsTime.StartOfLocalDayUtc(end.AddDays(3));
        var leaves = await db.LeaveRequests.AsNoTracking()
            .Where(l => employeeIds.Contains(l.EmployeeId) && l.Status == LeaveRequestStatus.Approved && l.StartAt < to && l.EndAt > from)
            .ToListAsync(cancellationToken);
        return leaves.GroupBy(l => l.EmployeeId).ToDictionary(g => g.Key, g =>
        {
            var days = new HashSet<DateOnly>();
            foreach (var l in g)
                for (var d = EmsTime.ToLocalDate(l.StartAt); d <= EmsTime.ToLocalDate(l.EndAt.AddTicks(-1)); d = d.AddDays(1)) days.Add(d);
            return (IReadOnlySet<DateOnly>)days;
        });
    }

    /// <summary>Phân ca đang hiệu lực ngoài bảng (kỳ ±2 ngày để kiểm nghỉ giữa ca ở biên), trừ các phân ca trong <paramref name="exclude"/>.</summary>
    public async Task<List<PlanCell>> ExternalAsync(IReadOnlyCollection<Guid> employeeIds, DateOnly start, DateOnly end, IReadOnlySet<Guid> exclude,
        CancellationToken cancellationToken)
    {
        var from = start.AddDays(-2);
        var to = end.AddDays(2);
        var items = await db.ShiftAssignments.AsNoTracking()
            .Where(a => employeeIds.Contains(a.EmployeeId) && a.Status == ShiftAssignmentStatus.Planned && a.WorkDate >= from && a.WorkDate <= to)
            .ToListAsync(cancellationToken);
        return items.Where(a => !exclude.Contains(a.Id)).Select(a => new PlanCell(a.EmployeeId, a.WorkDate, a.WorkShiftId, true)).ToList();
    }

    public RosterPlanner Planner(IReadOnlyDictionary<Guid, PlannedShift> shifts, IReadOnlyDictionary<Guid, IReadOnlySet<DateOnly>> leave) =>
        new(shifts, Math.Max(0, options.Value.Rostering.MinRestMinutes), options.Value.Rostering.Holidays.ToHashSet(), leave);
}

internal sealed class RosterHandlers(
    ITimeDbContext db,
    ICurrentUser currentUser,
    RosterSupport support,
    IWorkflowModuleApi workflow,
    IModuleTransaction transaction) :
    IQueryHandler<ListShiftSettingsQuery, IReadOnlyList<ShiftSettingViewDto>>,
    ICommandHandler<SaveShiftSettingCommand, ShiftSettingViewDto>,
    IQueryHandler<ListRotationPatternsQuery, IReadOnlyList<RotationPatternViewDto>>,
    ICommandHandler<CreateRotationPatternCommand, RotationPatternViewDto>,
    ICommandHandler<UpdateRotationPatternCommand, RotationPatternViewDto>,
    IQueryHandler<ListStaffingRequirementsQuery, IReadOnlyList<StaffingRequirementDto>>,
    ICommandHandler<CreateStaffingRequirementCommand, StaffingRequirementDto>,
    ICommandHandler<UpdateStaffingRequirementCommand, StaffingRequirementDto>,
    IQueryHandler<ListRostersQuery, IReadOnlyList<RosterDto>>,
    IQueryHandler<GetRosterQuery, RosterViewDto>,
    ICommandHandler<CreateRosterCommand, RosterViewDto>,
    ICommandHandler<SetRosterCellsCommand, RosterViewDto>,
    ICommandHandler<ApplyRotationPatternCommand, RosterViewDto>,
    ICommandHandler<GenerateRosterCommand, RosterViewDto>,
    ICommandHandler<SubmitRosterCommand, WorkflowInstanceDto>,
    ICommandHandler<NewRosterVersionCommand, RosterViewDto>,
    ICommandHandler<CancelRosterCommand, RosterViewDto>
{
    // ---- Thuộc tính ca ----

    public async Task<Result<IReadOnlyList<ShiftSettingViewDto>>> Handle(ListShiftSettingsQuery query, CancellationToken cancellationToken)
    {
        var shifts = await db.WorkShifts.AsNoTracking().OrderBy(s => s.Code).ToListAsync(cancellationToken);
        var settings = await db.WorkShiftSettings.AsNoTracking().ToDictionaryAsync(s => s.WorkShiftId, cancellationToken);
        return shifts.Select(s => SettingView(s, settings.GetValueOrDefault(s.Id))).ToList();
    }

    public async Task<Result<ShiftSettingViewDto>> Handle(SaveShiftSettingCommand command, CancellationToken cancellationToken)
    {
        var shift = await db.WorkShifts.AsNoTracking().FirstOrDefaultAsync(s => s.Id == command.WorkShiftId, cancellationToken);
        if (shift is null) return CommonErrors.ReferenceNotFound(nameof(WorkShift), "workShiftId");
        var kind = Enum.Parse<WorkShiftSettingKind>(command.Kind);
        var setting = await db.WorkShiftSettings.FirstOrDefaultAsync(s => s.WorkShiftId == shift.Id, cancellationToken);
        if (setting is null) db.WorkShiftSettings.Add(setting = WorkShiftSetting.Create(currentUser.CompanyId, shift.Id, kind, command.IsNight, command.RestAfterMinutes));
        else setting.Update(kind, command.IsNight, command.RestAfterMinutes);
        await db.SaveChangesAsync(cancellationToken);
        return SettingView(shift, setting);
    }

    private static ShiftSettingViewDto SettingView(WorkShift shift, WorkShiftSetting? setting) =>
        new(shift.ToDto(), (setting?.Kind ?? WorkShiftSettingKind.Work).ToString(), setting?.IsNight ?? shift.CrossesMidnight, setting?.RestAfterMinutes ?? 0,
            setting is not null, setting is null ? null : Convert.ToBase64String(setting.RowVersion));

    // ---- Mẫu xoay ca ----

    public async Task<Result<IReadOnlyList<RotationPatternViewDto>>> Handle(ListRotationPatternsQuery query, CancellationToken cancellationToken) =>
        (await db.RotationPatterns.AsNoTracking().OrderBy(p => p.Code).ToListAsync(cancellationToken)).Select(PatternView).ToList();

    public async Task<Result<RotationPatternViewDto>> Handle(CreateRotationPatternCommand command, CancellationToken cancellationToken)
    {
        var unknown = await UnknownShiftCodesAsync(command.Days, cancellationToken);
        if (unknown is not null) return unknown;
        if (await db.RotationPatterns.AnyAsync(p => p.Code == command.Code.Trim(), cancellationToken))
            return Error.Conflict("TIME_PATTERN_EXISTS", "Mã mẫu xoay ca đã tồn tại.");
        var pattern = RotationPattern.Create(currentUser.CompanyId, command.Code, command.Name, command.Days);
        db.RotationPatterns.Add(pattern);
        await db.SaveChangesAsync(cancellationToken);
        return PatternView(pattern);
    }

    public async Task<Result<RotationPatternViewDto>> Handle(UpdateRotationPatternCommand command, CancellationToken cancellationToken)
    {
        var pattern = await db.RotationPatterns.FirstOrDefaultAsync(p => p.Id == command.Id, cancellationToken);
        if (pattern is null) return CommonErrors.NotFound(nameof(RotationPattern));
        var version = db.CheckAndTrackVersion(pattern, command.RowVersion);
        if (version.IsFailure) return version.Error;
        var unknown = await UnknownShiftCodesAsync(command.Days, cancellationToken);
        if (unknown is not null) return unknown;
        pattern.Update(command.Name, command.Days);
        pattern.SetActive(command.Active);
        await db.SaveChangesAsync(cancellationToken);
        return PatternView(pattern);
    }

    private async Task<Error?> UnknownShiftCodesAsync(IReadOnlyList<string?> days, CancellationToken cancellationToken)
    {
        var codes = days.Where(d => !string.IsNullOrWhiteSpace(d)).Select(d => d!.Trim()).Distinct().ToList();
        var known = await db.WorkShifts.AsNoTracking().Where(s => codes.Contains(s.Code)).Select(s => s.Code).ToListAsync(cancellationToken);
        var missing = codes.Except(known).ToList();
        return missing.Count == 0 ? null : Error.Validation("days", Texts.F("Mã ca không có trong danh mục: {0}.", string.Join(", ", missing)));
    }

    private static RotationPatternViewDto PatternView(RotationPattern p) => new(p.ToDto(), p.Days);

    // ---- Định biên ----

    public async Task<Result<IReadOnlyList<StaffingRequirementDto>>> Handle(ListStaffingRequirementsQuery query, CancellationToken cancellationToken)
    {
        var scope = await support.DepartmentsAsync(TimePermissions.RosterRead, cancellationToken);
        return await db.StaffingRequirements.AsNoTracking()
            .Where(r => query.DepartmentId == null || r.DepartmentId == query.DepartmentId)
            .Where(r => scope == null || scope.Contains(r.DepartmentId))
            .Select(StaffingRequirementMappings.Projection).ToListAsync(cancellationToken);
    }

    public async Task<Result<StaffingRequirementDto>> Handle(CreateStaffingRequirementCommand command, CancellationToken cancellationToken)
    {
        if (!await support.CanAsync(TimePermissions.RosterManage, command.DepartmentId, cancellationToken))
            return CommonErrors.ReferenceNotFound("Department", "departmentId");
        if (!await db.WorkShifts.AnyAsync(s => s.Id == command.WorkShiftId, cancellationToken)) return CommonErrors.ReferenceNotFound(nameof(WorkShift), "workShiftId");
        var item = StaffingRequirement.Create(currentUser.CompanyId, command.DepartmentId, command.WorkShiftId, command.PositionId, command.MinCount,
            command.DaysOfWeek);
        db.StaffingRequirements.Add(item);
        await db.SaveChangesAsync(cancellationToken);
        return item.ToDto();
    }

    public async Task<Result<StaffingRequirementDto>> Handle(UpdateStaffingRequirementCommand command, CancellationToken cancellationToken)
    {
        var item = await db.StaffingRequirements.FirstOrDefaultAsync(r => r.Id == command.Id, cancellationToken);
        if (item is null || !await support.CanAsync(TimePermissions.RosterManage, item.DepartmentId, cancellationToken))
            return CommonErrors.NotFound(nameof(StaffingRequirement));
        var version = db.CheckAndTrackVersion(item, command.RowVersion);
        if (version.IsFailure) return version.Error;
        if (!await db.WorkShifts.AnyAsync(s => s.Id == command.WorkShiftId, cancellationToken)) return CommonErrors.ReferenceNotFound(nameof(WorkShift), "workShiftId");
        item.Update(command.WorkShiftId, command.PositionId, command.MinCount, command.DaysOfWeek);
        item.SetActive(command.Active);
        await db.SaveChangesAsync(cancellationToken);
        return item.ToDto();
    }

    // ---- Bảng phân ca ----

    public async Task<Result<IReadOnlyList<RosterDto>>> Handle(ListRostersQuery query, CancellationToken cancellationToken)
    {
        var scope = await support.DepartmentsAsync(TimePermissions.RosterRead, cancellationToken);
        return await db.Rosters.AsNoTracking()
            .Where(r => query.DepartmentId == null || r.DepartmentId == query.DepartmentId)
            .Where(r => scope == null || scope.Contains(r.DepartmentId))
            .Where(r => query.From == null || r.EndDate >= query.From)
            .Where(r => query.To == null || r.StartDate <= query.To)
            .OrderByDescending(r => r.StartDate).ThenBy(r => r.DepartmentId).ThenByDescending(r => r.VersionNumber).Take(500)
            .Select(RosterMappings.Projection).ToListAsync(cancellationToken);
    }

    public async Task<Result<RosterViewDto>> Handle(GetRosterQuery query, CancellationToken cancellationToken)
    {
        var roster = await FindAsync(query.Id, TimePermissions.RosterRead, track: false, cancellationToken);
        return roster is null ? CommonErrors.NotFound(nameof(Roster)) : await ViewAsync(roster, cancellationToken);
    }

    public async Task<Result<RosterViewDto>> Handle(CreateRosterCommand command, CancellationToken cancellationToken)
    {
        if (!await support.CanAsync(TimePermissions.RosterManage, command.DepartmentId, cancellationToken))
            return CommonErrors.ReferenceNotFound("Department", "departmentId");
        if (await db.Rosters.AnyAsync(r => r.DepartmentId == command.DepartmentId && r.StartDate <= command.EndDate && r.EndDate >= command.StartDate
                                          && (r.Status == RosterStatus.Draft || r.Status == RosterStatus.Pending_Approval || r.Status == RosterStatus.Published),
                cancellationToken))
            return RosterErrors.RosterExists;
        var roster = Roster.Create(currentUser.CompanyId, command.DepartmentId, command.StartDate, command.EndDate);
        db.Rosters.Add(roster);
        await db.SaveChangesAsync(cancellationToken);
        return await ViewAsync(roster, cancellationToken);
    }

    public async Task<Result<RosterViewDto>> Handle(SetRosterCellsCommand command, CancellationToken cancellationToken)
    {
        var loaded = await DraftAsync(command.Id, command.RowVersion, cancellationToken);
        if (loaded.IsFailure) return loaded.Error;
        var roster = loaded.Value;
        var entries = await db.RosterEntries.Where(e => e.RosterId == roster.Id && e.Status == RosterEntryStatus.Active).ToListAsync(cancellationToken);
        var employees = (await support.EmployeesAsync(roster.DepartmentId, roster.StartDate, roster.EndDate, entries.Select(e => e.EmployeeId), cancellationToken))
            .Select(e => e.EmployeeId).ToHashSet();
        var shiftIds = command.Cells.Where(c => c.WorkShiftId is not null).Select(c => c.WorkShiftId!.Value).Distinct().ToList();
        var known = await db.WorkShifts.AsNoTracking().Where(s => shiftIds.Contains(s.Id)).Select(s => s.Id).ToListAsync(cancellationToken);
        if (known.Count != shiftIds.Count) return CommonErrors.ReferenceNotFound(nameof(WorkShift), "workShiftId");
        foreach (var cell in command.Cells)
        {
            if (!roster.Contains(cell.WorkDate)) return RosterErrors.OutsideRoster;
            if (!employees.Contains(cell.EmployeeId)) return RosterErrors.NotInDepartment;
            var entry = entries.FirstOrDefault(e => e.EmployeeId == cell.EmployeeId && e.WorkDate == cell.WorkDate);
            if (cell.WorkShiftId is not { } shiftId)
            {
                if (entry is not null)
                {
                    entry.Remove();
                    entries.Remove(entry);
                }
            }
            else if (entry is null)
            {
                var created = RosterEntry.Create(roster.CompanyId, roster.Id, cell.EmployeeId, cell.WorkDate, shiftId, RosterEntrySource.Manual);
                db.RosterEntries.Add(created);
                entries.Add(created);
            }
            else entry.Change(shiftId, RosterEntrySource.Manual);
        }
        Touch(roster);
        await db.SaveChangesAsync(cancellationToken);
        return await ViewAsync(roster, cancellationToken);
    }

    public async Task<Result<RosterViewDto>> Handle(ApplyRotationPatternCommand command, CancellationToken cancellationToken)
    {
        var loaded = await DraftAsync(command.Id, command.RowVersion, cancellationToken);
        if (loaded.IsFailure) return loaded.Error;
        var roster = loaded.Value;
        var pattern = await db.RotationPatterns.AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == command.RotationPatternId && p.Status == RotationPatternStatus.Active, cancellationToken);
        if (pattern is null) return CommonErrors.ReferenceNotFound(nameof(RotationPattern), "rotationPatternId");
        var entries = await db.RosterEntries.Where(e => e.RosterId == roster.Id && e.Status == RosterEntryStatus.Active).ToListAsync(cancellationToken);
        var employees = (await support.EmployeesAsync(roster.DepartmentId, roster.StartDate, roster.EndDate, entries.Select(e => e.EmployeeId), cancellationToken))
            .Select(e => e.EmployeeId).ToHashSet();
        if (command.EmployeeIds.Count == 0 || command.EmployeeIds.Any(id => !employees.Contains(id))) return RosterErrors.NotInDepartment;
        var shiftsByCode = await db.WorkShifts.AsNoTracking().ToDictionaryAsync(s => s.Code, s => s.Id, cancellationToken);
        var cycleStart = command.CycleStart ?? roster.StartDate;
        for (var i = 0; i < command.EmployeeIds.Count; i++)
        {
            var employeeId = command.EmployeeIds[i];
            var offset = command.Offset + (command.StaggerEmployees ? i : 0);
            for (var date = roster.StartDate; date <= roster.EndDate; date = date.AddDays(1))
            {
                var code = pattern.ShiftOn(date, cycleStart, offset);
                var entry = entries.FirstOrDefault(e => e.EmployeeId == employeeId && e.WorkDate == date);
                if (entry is not null && !command.Overwrite) continue;
                if (code is null)
                {
                    if (entry is not null)
                    {
                        entry.Remove();
                        entries.Remove(entry);
                    }
                    continue;
                }
                if (!shiftsByCode.TryGetValue(code, out var shiftId)) return Error.Validation("rotationPatternId", Texts.F("Mã ca '{0}' của mẫu không còn trong danh mục.", code));
                if (entry is null)
                {
                    var created = RosterEntry.Create(roster.CompanyId, roster.Id, employeeId, date, shiftId, RosterEntrySource.Pattern);
                    db.RosterEntries.Add(created);
                    entries.Add(created);
                }
                else entry.Change(shiftId, RosterEntrySource.Pattern);
            }
        }
        Touch(roster);
        await db.SaveChangesAsync(cancellationToken);
        return await ViewAsync(roster, cancellationToken);
    }

    public async Task<Result<RosterViewDto>> Handle(GenerateRosterCommand command, CancellationToken cancellationToken)
    {
        var loaded = await DraftAsync(command.Id, command.RowVersion, cancellationToken);
        if (loaded.IsFailure) return loaded.Error;
        var roster = loaded.Value;
        var context = await ContextAsync(roster, cancellationToken);
        var requirements = await db.StaffingRequirements.AsNoTracking().Where(r => r.DepartmentId == roster.DepartmentId).ToListAsync(cancellationToken);
        var added = context.Planner.Generate(requirements, context.Cells, context.Employees, roster.StartDate, roster.EndDate);
        foreach (var cell in added)
            db.RosterEntries.Add(RosterEntry.Create(roster.CompanyId, roster.Id, cell.EmployeeId, cell.Date, cell.ShiftId, RosterEntrySource.Auto));
        db.RecordAccess("Roster", roster.Id, "Generate", new { added = added.Count });
        Touch(roster);
        await db.SaveChangesAsync(cancellationToken);
        return await ViewAsync(roster, cancellationToken);
    }

    public async Task<Result<WorkflowInstanceDto>> Handle(SubmitRosterCommand command, CancellationToken cancellationToken)
    {
        var roster = await FindAsync(command.Id, TimePermissions.RosterSubmit, track: true, cancellationToken);
        if (roster is null) return CommonErrors.NotFound(nameof(Roster));
        if (!roster.IsDraft) return RosterErrors.NotDraft;
        var context = await ContextAsync(roster, cancellationToken);
        var violations = context.Violations();
        if (violations.Count > 0) return RosterErrors.ConstraintsViolated(violations);
        roster.Submit();
        // Lưu lịch + trình duyệt trong một giao dịch (rà soát luồng B2): lỗi giữa chừng hoàn tác cả hai, không còn lịch "Chờ duyệt" thiếu quy trình.
        var submitted = await transaction.SaveAndRunAsync(db, () => workflow.SubmitAsync(RosterWorkflow.Type, roster.Id, cancellationToken), cancellationToken);
        if (submitted.IsFailure)
        {
            // Giao dịch đã hoàn tác; đưa bản đang theo dõi về Nháp cho khớp CSDL.
            roster.ReturnToDraft();
            await db.SaveChangesAsync(CancellationToken.None);
        }
        return submitted;
    }

    public async Task<Result<RosterViewDto>> Handle(NewRosterVersionCommand command, CancellationToken cancellationToken)
    {
        var current = await FindAsync(command.Id, TimePermissions.RosterManage, track: false, cancellationToken);
        if (current is null) return CommonErrors.NotFound(nameof(Roster));
        if (current.Status != RosterStatus.Published) return RosterErrors.NotPublished;
        if (await db.Rosters.AnyAsync(r => r.DepartmentId == current.DepartmentId && r.StartDate == current.StartDate && r.EndDate == current.EndDate
                                          && (r.Status == RosterStatus.Draft || r.Status == RosterStatus.Pending_Approval), cancellationToken))
            return RosterErrors.RosterExists;
        var next = Roster.Create(current.CompanyId, current.DepartmentId, current.StartDate, current.EndDate, current.VersionNumber + 1, command.Reason.Trim());
        db.Rosters.Add(next);
        foreach (var e in await db.RosterEntries.AsNoTracking().Where(e => e.RosterId == current.Id && e.Status == RosterEntryStatus.Active).ToListAsync(cancellationToken))
            db.RosterEntries.Add(RosterEntry.Create(next.CompanyId, next.Id, e.EmployeeId, e.WorkDate, e.WorkShiftId, e.Source));
        await db.SaveChangesAsync(cancellationToken);
        return await ViewAsync(next, cancellationToken);
    }

    public async Task<Result<RosterViewDto>> Handle(CancelRosterCommand command, CancellationToken cancellationToken)
    {
        var loaded = await DraftAsync(command.Id, command.RowVersion, cancellationToken);
        if (loaded.IsFailure) return loaded.Error;
        loaded.Value.Cancel();
        await db.SaveChangesAsync(cancellationToken);
        return await ViewAsync(loaded.Value, cancellationToken);
    }

    // ---- hỗ trợ ----

    private async Task<Roster?> FindAsync(Guid id, string permission, bool track, CancellationToken cancellationToken)
    {
        var roster = await (track ? db.Rosters : db.Rosters.AsNoTracking()).FirstOrDefaultAsync(r => r.Id == id, cancellationToken);
        return roster is not null && await support.CanAsync(permission, roster.DepartmentId, cancellationToken) ? roster : null;
    }

    private async Task<Result<Roster>> DraftAsync(Guid id, byte[] rowVersion, CancellationToken cancellationToken)
    {
        var roster = await FindAsync(id, TimePermissions.RosterManage, track: true, cancellationToken);
        if (roster is null) return CommonErrors.NotFound(nameof(Roster));
        var version = db.CheckAndTrackVersion(roster, rowVersion);
        if (version.IsFailure) return version.Error;
        return roster.IsDraft ? roster : RosterErrors.NotDraft;
    }

    /// <summary>Sửa ô làm đổi phiên bản bảng (If-Match lần sau) dù dòng bảng không đổi cột nào.</summary>
    private void Touch(Roster roster) => db.RecordAccess("Roster", roster.Id, "Edit");

    internal sealed record RosterContext(Roster Roster, List<PlanEmployee> Employees, List<RosterEntry> Entries, List<PlanCell> External,
        List<PlanCell> Cells, RosterPlanner Planner)
    {
        public IReadOnlyList<RosterViolation> Violations() =>
            Planner.Check(Cells).Where(v => Roster.Contains(v.Date) || Cells.Any(c => !c.Fixed && c.EmployeeId == v.EmployeeId && Math.Abs(c.Date.DayNumber - v.Date.DayNumber) <= 1))
                .ToList();
    }

    private async Task<RosterContext> ContextAsync(Roster roster, CancellationToken cancellationToken)
    {
        var entries = await db.RosterEntries.AsNoTracking().Where(e => e.RosterId == roster.Id && e.Status == RosterEntryStatus.Active).ToListAsync(cancellationToken);
        var employees = await support.EmployeesAsync(roster.DepartmentId, roster.StartDate, roster.EndDate, entries.Select(e => e.EmployeeId), cancellationToken);
        var ids = employees.Select(e => e.EmployeeId).ToList();
        // Phân ca do chính bảng này hoặc bản trước cùng kỳ ghi ra không tính là "ngoài bảng" (sẽ được thay khi công bố).
        var chain = await db.Rosters.AsNoTracking()
            .Where(r => r.DepartmentId == roster.DepartmentId && r.StartDate == roster.StartDate && r.EndDate == roster.EndDate).Select(r => r.Id)
            .ToListAsync(cancellationToken);
        var own = (await db.RosterEntries.AsNoTracking().Where(e => chain.Contains(e.RosterId) && e.ShiftAssignmentId != null)
            .Select(e => e.ShiftAssignmentId!.Value).ToListAsync(cancellationToken)).ToHashSet();
        var external = await support.ExternalAsync(ids, roster.StartDate, roster.EndDate, own, cancellationToken);
        var shifts = await support.ShiftsAsync(cancellationToken);
        var leave = await support.LeaveDaysAsync(ids, roster.StartDate, roster.EndDate, cancellationToken);
        var cells = entries.Select(e => new PlanCell(e.EmployeeId, e.WorkDate, e.WorkShiftId, false)).Concat(external).ToList();
        return new RosterContext(roster, employees, entries, external, cells, support.Planner(shifts, leave));
    }

    private async Task<RosterViewDto> ViewAsync(Roster roster, CancellationToken cancellationToken)
    {
        var context = await ContextAsync(roster, cancellationToken);
        var requirements = await db.StaffingRequirements.AsNoTracking().Where(r => r.DepartmentId == roster.DepartmentId).ToListAsync(cancellationToken);
        var inRange = context.Cells.Where(c => roster.Contains(c.Date)).ToList();
        var shortages = context.Planner.Shortages(requirements, inRange, context.Employees.ToDictionary(e => e.EmployeeId), roster.StartDate, roster.EndDate);
        var loads = context.Planner.Loads(context.Cells.Where(c => !c.Fixed).ToList(), context.Employees.Select(e => e.EmployeeId));
        // Bảng đã công bố: ô đã thành phân ca – không báo vi phạm với chính nó.
        var violations = roster.Status is RosterStatus.Draft or RosterStatus.Pending_Approval ? context.Violations() : [];
        return new RosterViewDto(roster.ToDto(),
            context.Employees.Select(e => new RosterEmployeeDto(e.EmployeeId, e.Code, e.Name, e.PositionId)).ToList(),
            context.Entries.Select(e => e.ToDto()).ToList(),
            context.External.Where(c => roster.Contains(c.Date)).Select(c => new RosterCellRequest(c.EmployeeId, c.Date, c.ShiftId)).ToList(),
            violations.Select(v => new RosterViolationDto(v.EmployeeId, v.Date, v.Kind, v.Message)).ToList(),
            shortages.Select(s => new RosterShortageDto(s.Date, s.ShiftId, s.PositionId, s.Required, s.Assigned)).ToList(),
            loads.Select(l => new RosterLoadDto(l.EmployeeId, l.Shifts, l.Nights, l.Holidays, l.Duties, l.Minutes)).ToList());
    }
}

/// <summary>
/// Bảng phân ca là hồ sơ nguồn SYS (Resource_Type "Roster"): duyệt → Published: bản trước cùng kỳ Superseded và phân ca của nó được hủy, ghi phân ca
/// cho từng ô (ngày đã có phân ca khác thì bỏ qua và ghi chú), báo nhân viên; từ chối/trả → Nháp. Phiên bản = mã băm các ô.
/// </summary>
internal sealed class RosterWorkflow(ITimeDbContext db, ISecurityModuleApi security, INotificationPublisher notifications, ILogger<RosterWorkflow> logger,
    Shifts.ShiftPlanner planner)
    : IWorkflowResourceProvider, IWorkflowOutcomeHandler
{
    public const string Type = "Roster";

    public string ResourceType => Type;

    private async Task<string> VersionAsync(Guid rosterId, CancellationToken cancellationToken)
    {
        var cells = await db.RosterEntries.AsNoTracking().Where(e => e.RosterId == rosterId && e.Status == RosterEntryStatus.Active)
            .OrderBy(e => e.EmployeeId).ThenBy(e => e.WorkDate).Select(e => $"{e.EmployeeId:N}|{e.WorkDate:yyyyMMdd}|{e.WorkShiftId:N}").ToListAsync(cancellationToken);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{rosterId:N};{string.Join(';', cells)}")));
    }

    public async Task<Result<WorkflowResourceSnapshot>> GetSnapshotAsync(Guid resourceId, CancellationToken cancellationToken = default)
    {
        var roster = await db.Rosters.AsNoTracking().FirstOrDefaultAsync(r => r.Id == resourceId, cancellationToken);
        if (roster is null) return CommonErrors.NotFound(nameof(Roster));
        if (roster.Status != RosterStatus.Pending_Approval) return RosterErrors.NotDraft;
        return new WorkflowResourceSnapshot(await VersionAsync(roster.Id, cancellationToken), roster.UpdatedByUserId ?? roster.CreatedByUserId, null);
    }

    public async Task ApplyAsync(WorkflowCompletion completion, CancellationToken cancellationToken = default)
    {
        var roster = await db.Rosters.FirstOrDefaultAsync(r => r.Id == completion.ResourceId, cancellationToken);
        if (roster is null || roster.Status != RosterStatus.Pending_Approval) return;
        if (completion.Outcome != WorkflowOutcome.Approved || await VersionAsync(roster.Id, cancellationToken) != completion.ResourceVersion)
        {
            roster.ReturnToDraft();
            await db.SaveChangesAsync(cancellationToken);
            return;
        }

        var previous = await db.Rosters.Where(r => r.DepartmentId == roster.DepartmentId && r.StartDate == roster.StartDate && r.EndDate == roster.EndDate
                                                  && r.Status == RosterStatus.Published && r.Id != roster.Id).ToListAsync(cancellationToken);
        var replaced = new HashSet<Guid>();
        foreach (var old in previous)
        {
            old.Supersede();
            var ids = await db.RosterEntries.Where(e => e.RosterId == old.Id && e.ShiftAssignmentId != null).Select(e => e.ShiftAssignmentId!.Value)
                .ToListAsync(cancellationToken);
            foreach (var a in await db.ShiftAssignments.Where(a => ids.Contains(a.Id) && a.Status == ShiftAssignmentStatus.Planned).ToListAsync(cancellationToken))
            {
                a.Cancel();
                replaced.Add(a.Id);
            }
        }

        var entries = await db.RosterEntries.Where(e => e.RosterId == roster.Id && e.Status == RosterEntryStatus.Active).ToListAsync(cancellationToken);
        var employeeIds = entries.Select(e => e.EmployeeId).Distinct().ToList();
        // Chốt 2026-12-11: ô trực/làm thêm vẫn công bố cạnh ca chính đã có (lịch cố định); chỉ bỏ ô trùng ca chính hoặc chồng giờ.
        await planner.LoadAsync(employeeIds, roster.StartDate, roster.EndDate, replaced, cancellationToken);
        await planner.LoadShiftsAsync(entries.Select(e => e.WorkShiftId), cancellationToken);
        var skipped = 0;
        foreach (var entry in entries.OrderBy(e => e.WorkDate))
        {
            if (planner.Check(entry.EmployeeId, entry.WorkShiftId, entry.WorkDate) is not null)
            {
                skipped++;
                continue;
            }
            var assignment = ShiftAssignment.Create(roster.CompanyId, entry.EmployeeId, entry.WorkShiftId, entry.WorkDate);
            db.ShiftAssignments.Add(assignment);
            entry.LinkAssignment(assignment.Id);
            planner.Accept(entry.EmployeeId, entry.WorkShiftId, entry.WorkDate);
        }
        if (skipped > 0)
        {
            roster.AppendNote($"Bỏ qua {skipped} ô vì nhân viên đã có ca chính cùng ngày hoặc ca chồng giờ khi công bố.");
            logger.LogWarning("Bảng phân ca {RosterId}: bỏ qua {Count} ô trùng phân ca khác khi công bố.", roster.Id, skipped);
        }
        roster.Publish();
        await db.SaveChangesAsync(cancellationToken);

        var users = (await security.GetActiveUserIdsByEmployeesAsync(employeeIds.ToList(), cancellationToken)).Values.ToList();
        if (users.Count > 0)
            await notifications.PublishAsync(NotificationRequest.Localized(users, RosterWorkflow.Type, roster.Id,
                () => Texts.F("Đã công bố bảng phân ca {0:dd/MM}–{1:dd/MM/yyyy} (phiên bản {2})", roster.StartDate, roster.EndDate, roster.VersionNumber),
                $"Roster_Published:{roster.Id:N}"), cancellationToken);
    }
}

/// <summary>Bảng phân ca làm nguồn liên kết (SYS Workflow_Instance): xem được khi có quyền xem bảng phân ca của khoa.</summary>
internal sealed class RosterResourceAccess(ITimeDbContext db, RosterSupport support) : IResourceAccessProvider
{
    public string ResourceType => RosterWorkflow.Type;

    public Task<bool> ExistsAsync(Guid resourceId, CancellationToken cancellationToken = default) => db.Rosters.AnyAsync(r => r.Id == resourceId, cancellationToken);

    public async Task<bool> CanReadAsync(Guid resourceId, CancellationToken cancellationToken = default)
    {
        var roster = await db.Rosters.AsNoTracking().FirstOrDefaultAsync(r => r.Id == resourceId, cancellationToken);
        return roster is not null && await support.CanAsync(TimePermissions.RosterRead, roster.DepartmentId, cancellationToken);
    }
}
