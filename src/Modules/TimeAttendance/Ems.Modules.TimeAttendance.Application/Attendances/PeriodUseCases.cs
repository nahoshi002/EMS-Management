using Ems.BuildingBlocks.Application.Errors;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Paging;
using Ems.BuildingBlocks.Application.Persistence;
using Ems.BuildingBlocks.Application.Security;
using Ems.BuildingBlocks.Application.Validation;
using Ems.Modules.TimeAttendance.Contracts;
using Ems.Modules.TimeAttendance.Domain;
using Ems.SharedKernel.Results;
using Ems.SharedKernel.Time;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace Ems.Modules.TimeAttendance.Application.Attendances;

// FR-TIME-007 (tổng hợp, xác nhận, khóa; sửa kỳ đã khóa cần mở khóa có quyền và lịch sử phiên bản), API-TIME-07, CL03 Attendance_Period_Lock.

[RequirePermission(TimePermissions.PeriodRead)]
public sealed record ListAttendancePeriodsQuery(string? Code) : IQuery<IReadOnlyList<AttendancePeriodDto>>;

[RequirePermission(TimePermissions.PeriodManage)]
public sealed record CreateAttendancePeriodCommand(string Code, DateOnly StartDate, DateOnly EndDate) : ICommand<AttendancePeriodDto>;

/// <summary>CL03 Attendance_Recalculate(): tính/tính lại công kỳ đang mở (một nhân viên hoặc tất cả trong phạm vi).</summary>
[RequirePermission(TimePermissions.PeriodManage)]
public sealed record CalculateAttendancePeriodCommand(Guid PeriodId, Guid? EmployeeId) : ICommand<CalculationResultDto>;

/// <summary>API-TIME-07: khóa kỳ khi không còn giải trình, đơn nghỉ, công nhập tay chưa xử lý.</summary>
[RequirePermission(TimePermissions.PeriodClose)]
public sealed record CloseAttendancePeriodCommand(Guid PeriodId, byte[] RowVersion) : ICommand<AttendancePeriodDto>;

/// <summary>FR-TIME-007: mở khóa có quyền + lý do → phiên bản mới cùng mã (sao chép công), phiên bản cũ Superseded.</summary>
[RequirePermission(TimePermissions.PeriodUnlock)]
public sealed record UnlockAttendancePeriodCommand(Guid PeriodId, byte[] RowVersion, string Reason) : ICommand<AttendancePeriodDto>;

internal sealed class CreateAttendancePeriodValidator : AbstractValidator<CreateAttendancePeriodCommand>
{
    public CreateAttendancePeriodValidator()
    {
        RuleFor(x => x.Code).RequiredText(30);
        RuleFor(x => x.EndDate).GreaterThanOrEqualTo(x => x.StartDate).WithMessage(_ => Texts.T("Ngày kết thúc kỳ không được trước ngày bắt đầu."));
    }
}

internal sealed class UnlockAttendancePeriodValidator : AbstractValidator<UnlockAttendancePeriodCommand>
{
    public UnlockAttendancePeriodValidator() => RuleFor(x => x.Reason).Reason();
}

internal sealed class PeriodHandlers(ITimeDbContext db, ICurrentUser currentUser, TimeAccess access, AttendanceEngine engine,
    Shifts.WorkScheduleGenerator generator) :
    IQueryHandler<ListAttendancePeriodsQuery, IReadOnlyList<AttendancePeriodDto>>,
    ICommandHandler<CreateAttendancePeriodCommand, AttendancePeriodDto>,
    ICommandHandler<CalculateAttendancePeriodCommand, CalculationResultDto>,
    ICommandHandler<CloseAttendancePeriodCommand, AttendancePeriodDto>,
    ICommandHandler<UnlockAttendancePeriodCommand, AttendancePeriodDto>
{
    public async Task<Result<IReadOnlyList<AttendancePeriodDto>>> Handle(ListAttendancePeriodsQuery query, CancellationToken cancellationToken)
    {
        var code = query.Code?.Trim();
        var items = await db.AttendancePeriods.AsNoTracking().WhereIf(!string.IsNullOrEmpty(code), p => p.Code == code)
            .OrderByDescending(p => p.StartDate).ThenByDescending(p => p.VersionNumber).Select(AttendancePeriodMappings.Projection)
            .ToListAsync(cancellationToken);
        return Result.Success<IReadOnlyList<AttendancePeriodDto>>(items);
    }

    public async Task<Result<AttendancePeriodDto>> Handle(CreateAttendancePeriodCommand command, CancellationToken cancellationToken)
    {
        var code = command.Code.Trim();
        if (await db.AttendancePeriods.AnyAsync(p => p.Code == code, cancellationToken)) return CommonErrors.DuplicateCode(nameof(AttendancePeriod), code);
        if (await db.AttendancePeriods.AnyAsync(p => p.Status != AttendancePeriodStatus.Superseded && p.StartDate <= command.EndDate
                                                     && p.EndDate >= command.StartDate, cancellationToken))
            return TimeErrors.PeriodOverlap;
        var period = AttendancePeriod.Create(currentUser.CompanyId, code, command.StartDate, command.EndDate);
        db.AttendancePeriods.Add(period);
        await db.SaveChangesAsync(cancellationToken);
        return period.ToDto();
    }

    public async Task<Result<CalculationResultDto>> Handle(CalculateAttendancePeriodCommand command, CancellationToken cancellationToken)
    {
        var period = await db.AttendancePeriods.FirstOrDefaultAsync(p => p.Id == command.PeriodId, cancellationToken);
        if (period is null) return CommonErrors.NotFound(nameof(AttendancePeriod));
        var allowed = await access.EmployeesAsync(TimePermissions.PeriodManage, cancellationToken);
        IReadOnlyCollection<Guid>? employees = command.EmployeeId is { } one
            ? allowed is null || allowed.Contains(one) ? [one] : []
            : allowed;

        // Lịch cố định (chốt 2026-12-11): sinh phân ca còn thiếu của kỳ trước khi tính.
        if (period.Status == AttendancePeriodStatus.Open) await generator.GenerateAsync(period.StartDate, period.EndDate, employees, cancellationToken);
        var (created, recalculated, skipped) = await engine.CalculateAsync(period, employees, null, cancellationToken);
        db.LockForUpdate(period); // tính song song hai lần → một bên 412 (không tạo công trùng)
        await db.SaveChangesAsync(cancellationToken);
        return new CalculationResultDto(period.Id, created, recalculated, skipped);
    }

    public async Task<Result<AttendancePeriodDto>> Handle(CloseAttendancePeriodCommand command, CancellationToken cancellationToken)
    {
        var period = await db.AttendancePeriods.FirstOrDefaultAsync(p => p.Id == command.PeriodId, cancellationToken);
        if (period is null) return CommonErrors.NotFound(nameof(AttendancePeriod));
        var version = db.CheckAndTrackVersion(period, command.RowVersion);
        if (version.IsFailure) return version.Error;
        period.EnsureOpen();

        var rows = db.Attendances.Where(a => a.PeriodId == period.Id);
        var manualDrafts = await rows.CountAsync(a => a.Status == AttendanceStatus.Draft, cancellationToken);
        var adjustments = await db.AttendanceAdjustments.CountAsync(j => j.Status == AttendanceAdjustmentStatus.Draft
                                                                         && rows.Select(a => a.Id).Contains(j.AttendanceId), cancellationToken);
        var (from, to) = (EmsTime.StartOfLocalDayUtc(period.StartDate), EmsTime.StartOfLocalDayUtc(period.EndDate.AddDays(1)));
        var leaves = await db.LeaveRequests.CountAsync(l => l.Status == LeaveRequestStatus.Draft && l.StartAt < to && l.EndAt > from, cancellationToken);
        var pending = new Dictionary<string, string[]>();
        if (manualDrafts > 0) pending["manualAttendance"] = [Texts.F("{0} công nhập tay chưa xác nhận", manualDrafts)];
        if (adjustments > 0) pending["adjustments"] = [Texts.F("{0} giải trình chưa xử lý", adjustments)];
        if (leaves > 0) pending["leaveRequests"] = [Texts.F("{0} đơn nghỉ chưa xử lý", leaves)];
        if (pending.Count > 0) return TimeErrors.PeriodNotReady(pending);

        period.Lock();
        db.RecordAccess("Attendance_Period", period.Id, "Lock", new { period.Code, period.VersionNumber, rows = await rows.CountAsync(cancellationToken) });
        await db.SaveChangesAsync(cancellationToken);
        return period.ToDto();
    }

    public async Task<Result<AttendancePeriodDto>> Handle(UnlockAttendancePeriodCommand command, CancellationToken cancellationToken)
    {
        var period = await db.AttendancePeriods.FirstOrDefaultAsync(p => p.Id == command.PeriodId, cancellationToken);
        if (period is null) return CommonErrors.NotFound(nameof(AttendancePeriod));
        var version = db.CheckAndTrackVersion(period, command.RowVersion);
        if (version.IsFailure) return version.Error;

        var next = period.NextVersion();
        db.AttendancePeriods.Add(next);
        var rows = await db.Attendances.AsNoTracking().Where(a => a.PeriodId == period.Id).ToListAsync(cancellationToken);
        db.Attendances.AddRange(rows.Select(r => r.CopyTo(next.Id)));
        db.RecordAccess("Attendance_Period", period.Id, "Unlock",
            new { period.Code, from = period.VersionNumber, to = next.VersionNumber, reason = command.Reason.Trim() });
        await db.SaveChangesAsync(cancellationToken); // unique (mã, số phiên bản) chặn hai lần mở khóa song song
        return next.ToDto();
    }
}
