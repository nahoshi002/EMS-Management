using Ems.BuildingBlocks.Application.Errors;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Paging;
using Ems.BuildingBlocks.Application.Persistence;
using Ems.BuildingBlocks.Application.Security;
using Ems.BuildingBlocks.Application.Validation;
using Ems.Modules.HumanResource.Contracts;
using Ems.Modules.TimeAttendance.Contracts;
using Ems.Modules.TimeAttendance.Domain;
using Ems.SharedKernel.Results;
using Ems.SharedKernel.Time;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Ems.Modules.TimeAttendance.Application.Shifts;

// Lịch làm việc cố định (chốt 2026-12-11): ca làm thường ngày theo mẫu ca 7 ngày (hoặc chu kỳ khác) tính từ thứ Hai, gán đồng loạt cho nhiều người
// hoặc cả khoa, có hiệu lực từ – đến; hệ thống sinh phân ca theo lịch (nút "Sinh phân ca" và tự sinh trước khi tính công), không ghi đè ca đã có.

/// <summary>Mẫu ca đang dùng để chọn khi gán lịch – người phân ca không cần quyền xem bảng phân ca (mẫu không chứa dữ liệu cá nhân).</summary>
[RequirePermission(TimePermissions.ShiftAssignmentRead)]
public sealed record ListSchedulePatternsQuery : IQuery<IReadOnlyList<RotationPatternViewDto>>;

[RequirePermission(TimePermissions.ShiftAssignmentRead)]
public sealed record ListWorkSchedulesQuery(Guid? EmployeeId = null, Guid? DepartmentId = null, bool IncludeEnded = false)
    : IQuery<IReadOnlyList<WorkScheduleViewDto>>;

/// <summary>Gán lịch cho các nhân viên được chọn và/hoặc mọi nhân viên có đơn vị chính là <paramref name="DepartmentId"/> vào ngày bắt đầu.</summary>
[RequirePermission(TimePermissions.ShiftAssignmentManage)]
public sealed record AssignWorkScheduleCommand(IReadOnlyList<Guid>? EmployeeIds, Guid? DepartmentId, Guid RotationPatternId, DateOnly From, DateOnly? To)
    : ICommand<WorkScheduleBatchDto>;

/// <summary>Kết thúc lịch: áp dụng đến hết <paramref name="LastDay"/>. Phân ca đã sinh giữ nguyên (hủy từng ca ở màn Phân ca nếu cần).</summary>
[RequirePermission(TimePermissions.ShiftAssignmentManage)]
public sealed record EndWorkScheduleCommand(Guid Id, byte[] RowVersion, DateOnly LastDay) : ICommand<WorkScheduleDto>;

[RequirePermission(TimePermissions.ShiftAssignmentManage)]
public sealed record GenerateScheduledShiftsCommand(DateOnly From, DateOnly To, IReadOnlyList<Guid>? EmployeeIds = null, Guid? DepartmentId = null)
    : ICommand<ScheduleGenerationDto>;

public static class WorkScheduleLimits
{
    /// <summary>Số ngày tối đa mỗi lần sinh phân ca; gán lịch tự sinh luôn tối đa từng ấy ngày kể từ ngày bắt đầu.</summary>
    public const int MaxGenerateDays = 92;

    public const int MaxEmployees = 500;
}

internal sealed class AssignWorkScheduleValidator : AbstractValidator<AssignWorkScheduleCommand>
{
    public AssignWorkScheduleValidator()
    {
        RuleFor(x => x).Must(x => x.EmployeeIds is { Count: > 0 } || x.DepartmentId is not null).WithName("employeeIds")
            .WithMessage(_ => Texts.T("Chọn nhân viên hoặc khoa/phòng."));
        RuleFor(x => x.EmployeeIds).Must(x => x is null || x.Count <= WorkScheduleLimits.MaxEmployees)
            .WithMessage(_ => Texts.T("Tối đa 500 nhân viên mỗi lần."));
        RuleFor(x => x.RotationPatternId).RequiredId();
        RuleFor(x => x.To).Must((x, to) => to is null || to >= x.From).WithMessage(_ => Texts.T("Đến ngày không được trước từ ngày."));
    }
}

internal sealed class GenerateScheduledShiftsValidator : AbstractValidator<GenerateScheduledShiftsCommand>
{
    public GenerateScheduledShiftsValidator()
    {
        RuleFor(x => x.To).GreaterThanOrEqualTo(x => x.From).WithMessage(_ => Texts.T("Đến ngày không được trước từ ngày."));
        RuleFor(x => x).Must(x => x.To.DayNumber - x.From.DayNumber < WorkScheduleLimits.MaxGenerateDays).WithName("to")
            .WithMessage(_ => Texts.T("Sinh phân ca tối đa 92 ngày mỗi lần."));
        RuleFor(x => x.EmployeeIds).Must(x => x is null || x.Count <= WorkScheduleLimits.MaxEmployees)
            .WithMessage(_ => Texts.T("Tối đa 500 nhân viên mỗi lần."));
    }
}

/// <summary>
/// Sinh phân ca theo lịch cố định. Bỏ qua: ngày nghỉ của mẫu, ngày lễ trong cấu hình phân ca, ngày thuộc kỳ công đã khóa, ngày đã có (hoặc đã từng có
/// rồi bị hủy) phân ca cùng ca – hủy tay một ca sinh ra thì lần sinh sau không tạo lại – và ngày đã có ca chính khác hoặc ca chồng giờ.
/// </summary>
internal sealed class WorkScheduleGenerator(ITimeDbContext db, ICurrentUser currentUser, ShiftPlanner planner, IOptions<TimeOptions> options)
{
    public Task<ScheduleGenerationDto> GenerateAsync(DateOnly from, DateOnly to, IReadOnlyCollection<Guid>? employees, CancellationToken cancellationToken) =>
        planner.ExclusiveAsync(() => GenerateLockedAsync(from, to, employees, cancellationToken), cancellationToken);

    private async Task<ScheduleGenerationDto> GenerateLockedAsync(DateOnly from, DateOnly to, IReadOnlyCollection<Guid>? employees,
        CancellationToken cancellationToken)
    {
        var schedules = await db.WorkSchedules.AsNoTracking()
            .Where(s => s.EffectiveFrom <= to && (s.EffectiveTo == null || s.EffectiveTo >= from))
            .WhereIf(employees is not null, s => employees!.Contains(s.EmployeeId)).ToListAsync(cancellationToken);
        if (schedules.Count == 0) return new ScheduleGenerationDto(0, 0, 0, 0);

        var patternIds = schedules.Select(s => s.RotationPatternId).Distinct().ToList();
        var patterns = await db.RotationPatterns.AsNoTracking().Where(p => patternIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id, cancellationToken);
        var codes = patterns.Values.SelectMany(p => p.Days).OfType<string>().Distinct().ToList();
        var shiftOf = await db.WorkShifts.AsNoTracking().Where(s => codes.Contains(s.Code)).ToDictionaryAsync(s => s.Code, s => s.Id, cancellationToken);
        var locked = await db.AttendancePeriods.AsNoTracking()
            .Where(p => p.Status == AttendancePeriodStatus.Locked && p.StartDate <= to && p.EndDate >= from)
            .Select(p => new { p.StartDate, p.EndDate }).ToListAsync(cancellationToken);
        var holidays = options.Value.Rostering.Holidays.ToHashSet();
        var people = schedules.Select(s => s.EmployeeId).Distinct().ToList();
        var everAssigned = (await db.ShiftAssignments.AsNoTracking()
                .Where(a => people.Contains(a.EmployeeId) && a.WorkDate >= from && a.WorkDate <= to)
                .Select(a => new { a.EmployeeId, a.WorkDate, a.WorkShiftId }).ToListAsync(cancellationToken))
            .Select(a => (a.EmployeeId, a.WorkDate, a.WorkShiftId)).ToHashSet();
        await planner.LoadAsync(people, from, to, null, cancellationToken);
        await planner.LoadShiftsAsync(shiftOf.Values, cancellationToken);

        int created = 0, existing = 0, holiday = 0, lockedDays = 0;
        foreach (var schedule in schedules.OrderBy(s => s.EmployeeId).ThenBy(s => s.EffectiveFrom))
        {
            if (!patterns.TryGetValue(schedule.RotationPatternId, out var pattern) || pattern.Status != RotationPatternStatus.Active) continue;
            var first = schedule.EffectiveFrom > from ? schedule.EffectiveFrom : from;
            var last = schedule.EffectiveTo is { } end && end < to ? end : to;
            for (var day = first; day <= last; day = day.AddDays(1))
            {
                var code = pattern.ShiftOn(day, schedule.CycleStart, 0);
                if (code is null || !shiftOf.TryGetValue(code, out var shiftId)) continue; // ngày nghỉ của mẫu / mã ca không còn
                if (holidays.Contains(day)) { holiday++; continue; }
                if (locked.Any(p => p.StartDate <= day && p.EndDate >= day)) { lockedDays++; continue; }
                if (everAssigned.Contains((schedule.EmployeeId, day, shiftId)) || planner.Check(schedule.EmployeeId, shiftId, day) is not null)
                {
                    existing++;
                    continue;
                }
                planner.Accept(schedule.EmployeeId, shiftId, day);
                db.ShiftAssignments.Add(ShiftAssignment.Create(currentUser.CompanyId, schedule.EmployeeId, shiftId, day));
                created++;
            }
        }
        await db.SaveChangesAsync(cancellationToken);
        return new ScheduleGenerationDto(created, existing, holiday, lockedDays);
    }
}

internal sealed class WorkScheduleHandlers(ITimeDbContext db, ICurrentUser currentUser, TimeAccess access, IHumanResourceModuleApi humanResource,
    WorkScheduleGenerator generator, TimeProvider timeProvider) :
    IQueryHandler<ListWorkSchedulesQuery, IReadOnlyList<WorkScheduleViewDto>>,
    IQueryHandler<ListSchedulePatternsQuery, IReadOnlyList<RotationPatternViewDto>>,
    ICommandHandler<AssignWorkScheduleCommand, WorkScheduleBatchDto>,
    ICommandHandler<EndWorkScheduleCommand, WorkScheduleDto>,
    ICommandHandler<GenerateScheduledShiftsCommand, ScheduleGenerationDto>
{
    public async Task<Result<IReadOnlyList<RotationPatternViewDto>>> Handle(ListSchedulePatternsQuery query, CancellationToken cancellationToken) =>
        (await db.RotationPatterns.AsNoTracking().Where(p => p.Status == RotationPatternStatus.Active).OrderBy(p => p.Code).ToListAsync(cancellationToken))
        .Select(p => new RotationPatternViewDto(p.ToDto(), p.Days)).ToList();

    public async Task<Result<IReadOnlyList<WorkScheduleViewDto>>> Handle(ListWorkSchedulesQuery query, CancellationToken cancellationToken)
    {
        var allowed = await access.EmployeesAsync(TimePermissions.ShiftAssignmentRead, cancellationToken);
        var today = EmsTime.ToLocalDate(timeProvider.GetUtcNow());
        var members = query.DepartmentId is { } department ? await humanResource.GetPrimaryEmployeeIdsAsync(department, today, cancellationToken) : null;
        var rows = await (from s in db.WorkSchedules.AsNoTracking()
                          join p in db.RotationPatterns.AsNoTracking() on s.RotationPatternId equals p.Id
                          select new { s, p.Code, p.Name })
            .WhereIf(!query.IncludeEnded, x => x.s.Status == WorkScheduleStatus.Active)
            .WhereIf(query.EmployeeId.HasValue, x => x.s.EmployeeId == query.EmployeeId)
            .WhereIf(members is not null, x => members!.Contains(x.s.EmployeeId))
            .WhereIf(allowed is not null, x => allowed!.Contains(x.s.EmployeeId))
            .OrderBy(x => x.s.EffectiveFrom).Take(2000).ToListAsync(cancellationToken);
        var contacts = (await humanResource.GetEmployeeContactsAsync(rows.Select(r => r.s.EmployeeId).Distinct().ToList(), today, cancellationToken))
            .ToDictionary(c => c.EmployeeId);
        return rows.Select(r => new WorkScheduleViewDto(r.s.ToDto(), r.Code, r.Name, contacts.GetValueOrDefault(r.s.EmployeeId)?.Code,
                contacts.GetValueOrDefault(r.s.EmployeeId)?.Name))
            .OrderBy(v => v.EmployeeCode).ThenBy(v => v.Schedule.EffectiveFrom).ToList();
    }

    public async Task<Result<WorkScheduleBatchDto>> Handle(AssignWorkScheduleCommand command, CancellationToken cancellationToken)
    {
        var pattern = await db.RotationPatterns.AsNoTracking().FirstOrDefaultAsync(p => p.Id == command.RotationPatternId, cancellationToken);
        if (pattern is null || pattern.Status != RotationPatternStatus.Active) return CommonErrors.ReferenceNotFound(nameof(RotationPattern), "rotationPatternId");

        var employees = (command.EmployeeIds ?? []).ToList();
        if (command.DepartmentId is { } department)
            employees.AddRange(await humanResource.GetPrimaryEmployeeIdsAsync(department, command.From, cancellationToken));
        employees = employees.Distinct().ToList();
        if (employees.Count == 0) return Error.Validation("TIME_WORK_SCHEDULE_NO_EMPLOYEE", "Khoa/phòng không có nhân viên vào ngày bắt đầu.", null);
        if (employees.Count > WorkScheduleLimits.MaxEmployees) return Error.Validation("TIME_WORK_SCHEDULE_TOO_MANY", "Tối đa 500 nhân viên mỗi lần.", null);

        var existing = await humanResource.GetExistingEmployeeIdsAsync(employees, cancellationToken);
        var scope = await access.EmployeesAsync(TimePermissions.ShiftAssignmentManage, cancellationToken);
        foreach (var employee in employees)
        {
            if (!existing.Contains(employee)) return CommonErrors.ReferenceNotFound("Employee", "employeeIds");
            if (scope is not null && !scope.Contains(employee)) return CommonErrors.NotFound("Employee");
        }

        var current = await db.WorkSchedules.AsNoTracking().Where(s => employees.Contains(s.EmployeeId))
            .Select(s => new { s.EffectiveFrom, s.EffectiveTo }).ToListAsync(cancellationToken);
        if (current.Any(s => WorkSchedule.Overlaps(s.EffectiveFrom, s.EffectiveTo, command.From, command.To))) return TimeErrors.WorkScheduleOverlap;

        var created = employees.Select(e => WorkSchedule.Create(currentUser.CompanyId, e, pattern.Id, command.From, command.To)).ToList();
        db.WorkSchedules.AddRange(created);
        await db.SaveChangesAsync(cancellationToken);

        var horizon = command.From.AddDays(WorkScheduleLimits.MaxGenerateDays - 1);
        var generated = await generator.GenerateAsync(command.From, command.To is { } to && to < horizon ? to : horizon, employees, cancellationToken);
        return new WorkScheduleBatchDto(created.Select(s => s.ToDto()).ToList(), generated);
    }

    public async Task<Result<WorkScheduleDto>> Handle(EndWorkScheduleCommand command, CancellationToken cancellationToken)
    {
        var schedule = await db.WorkSchedules.FirstOrDefaultAsync(s => s.Id == command.Id, cancellationToken);
        if (schedule is null || !await access.CanAccessAsync(TimePermissions.ShiftAssignmentManage, schedule.EmployeeId, cancellationToken))
            return CommonErrors.NotFound(nameof(WorkSchedule));
        var version = db.CheckAndTrackVersion(schedule, command.RowVersion);
        if (version.IsFailure) return version.Error;
        schedule.End(command.LastDay);
        await db.SaveChangesAsync(cancellationToken);
        return schedule.ToDto();
    }

    public async Task<Result<ScheduleGenerationDto>> Handle(GenerateScheduledShiftsCommand command, CancellationToken cancellationToken)
    {
        IEnumerable<Guid>? chosen = command.EmployeeIds;
        if (command.DepartmentId is { } department)
            chosen = (chosen ?? []).Concat(await humanResource.GetPrimaryEmployeeIdsAsync(department, command.From, cancellationToken))
                .Concat(await humanResource.GetPrimaryEmployeeIdsAsync(department, command.To, cancellationToken));
        var scope = await access.EmployeesAsync(TimePermissions.ShiftAssignmentManage, cancellationToken);
        IReadOnlyCollection<Guid>? employees = chosen?.Distinct().Where(e => scope is null || scope.Contains(e)).ToList()
                                               ?? (IReadOnlyCollection<Guid>?)scope;
        return await generator.GenerateAsync(command.From, command.To, employees, cancellationToken);
    }
}
