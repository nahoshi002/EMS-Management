using Ems.BuildingBlocks.Application.Errors;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Paging;
using Ems.BuildingBlocks.Application.Persistence;
using Ems.BuildingBlocks.Application.Security;
using Ems.BuildingBlocks.Application.Validation;
using Ems.Modules.Organization.Contracts;
using Ems.Modules.Projects.Contracts;
using Ems.Modules.Projects.Domain;
using Ems.Modules.Security.Contracts;
using Ems.SharedKernel.Results;
using Ems.SharedKernel.Time;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace Ems.Modules.Projects.Application.Timesheets;

// FR-PRJ-004 (ghi thời gian phục vụ phân bổ chi phí, nguồn lực; không cộng tự động vào giờ hiện diện tính lương – UAT-096, BR-TIME-02),
// FR-PRJ-006 (đơn giá nhân công theo chức danh – chốt 2026-11-12).

/// <summary>Timesheet trong tầm nhìn: của chính mình, của công việc/dự án mình phụ trách, và của dự án trong phạm vi quyền xem.</summary>
[RequirePermission(ProjectPermissions.TimesheetRead)]
public sealed record ListTimesheetsQuery(Guid? ProjectId, Guid? EmployeeId, DateOnly? From, DateOnly? To, TimesheetStatus? Status)
    : IQuery<IReadOnlyList<TimesheetDto>>;

/// <summary>Nhân viên ghi thời gian của chính mình (nháp).</summary>
[RequirePermission(ProjectPermissions.TimesheetRecord)]
public sealed record CreateTimesheetCommand(Guid ProjectTaskId, DateOnly WorkDate, int Minutes) : ICommand<TimesheetDto>;

[RequirePermission(ProjectPermissions.TimesheetRecord)]
public sealed record UpdateTimesheetCommand(Guid Id, byte[] RowVersion, DateOnly WorkDate, int Minutes) : ICommand<TimesheetDto>;

[RequirePermission(ProjectPermissions.TimesheetRecord)]
public sealed record SubmitTimesheetCommand(Guid Id, byte[] RowVersion) : ICommand<TimesheetDto>;

[RequirePermission(ProjectPermissions.TimesheetRecord)]
public sealed record CancelTimesheetCommand(Guid Id, byte[] RowVersion) : ICommand<TimesheetDto>;

/// <summary>Người phụ trách công việc hoặc chủ dự án duyệt; không tự duyệt của mình.</summary>
[RequirePermission(ProjectPermissions.TimesheetApprove)]
public sealed record ApproveTimesheetCommand(Guid Id, byte[] RowVersion) : ICommand<TimesheetDto>;

[RequirePermission(ProjectPermissions.TimesheetApprove)]
public sealed record ReturnTimesheetCommand(Guid Id, byte[] RowVersion, string Reason) : ICommand<TimesheetDto>;

[RequirePermission(ProjectPermissions.LaborRateManage)]
public sealed record ListLaborRatesQuery(Guid? PositionId) : IQuery<IReadOnlyList<ProjectLaborRateDto>>;

[RequirePermission(ProjectPermissions.LaborRateManage)]
public sealed record CreateLaborRateCommand(Guid PositionId, decimal HourlyRate, string CurrencyCode, DateOnly EffectiveFrom) : ICommand<ProjectLaborRateDto>;

[RequirePermission(ProjectPermissions.LaborRateManage)]
public sealed record EndLaborRateCommand(Guid Id, byte[] RowVersion, DateOnly LastDay) : ICommand<ProjectLaborRateDto>;

internal sealed class CreateTimesheetValidator : AbstractValidator<CreateTimesheetCommand>
{
    public CreateTimesheetValidator()
    {
        RuleFor(x => x.ProjectTaskId).RequiredId();
        RuleFor(x => x.Minutes).InclusiveBetween(1, Timesheet.MinutesPerDay);
    }
}

internal sealed class UpdateTimesheetValidator : AbstractValidator<UpdateTimesheetCommand>
{
    public UpdateTimesheetValidator() => RuleFor(x => x.Minutes).InclusiveBetween(1, Timesheet.MinutesPerDay);
}

internal sealed class ReturnTimesheetValidator : AbstractValidator<ReturnTimesheetCommand>
{
    public ReturnTimesheetValidator() => RuleFor(x => x.Reason).RequiredText(1000);
}

internal sealed class CreateLaborRateValidator : AbstractValidator<CreateLaborRateCommand>
{
    public CreateLaborRateValidator()
    {
        RuleFor(x => x.PositionId).RequiredId();
        RuleFor(x => x.HourlyRate).GreaterThan(0);
        RuleFor(x => x.CurrencyCode).RequiredText(3);
    }
}

internal sealed class TimesheetHandlers(
    IProjectsDbContext db,
    ICurrentUser currentUser,
    ProjectAccess access,
    ISecurityModuleApi security,
    IOrganizationModuleApi organization,
    TimeProvider clock) :
    IQueryHandler<ListTimesheetsQuery, IReadOnlyList<TimesheetDto>>,
    ICommandHandler<CreateTimesheetCommand, TimesheetDto>,
    ICommandHandler<UpdateTimesheetCommand, TimesheetDto>,
    ICommandHandler<SubmitTimesheetCommand, TimesheetDto>,
    ICommandHandler<CancelTimesheetCommand, TimesheetDto>,
    ICommandHandler<ApproveTimesheetCommand, TimesheetDto>,
    ICommandHandler<ReturnTimesheetCommand, TimesheetDto>,
    IQueryHandler<ListLaborRatesQuery, IReadOnlyList<ProjectLaborRateDto>>,
    ICommandHandler<CreateLaborRateCommand, ProjectLaborRateDto>,
    ICommandHandler<EndLaborRateCommand, ProjectLaborRateDto>
{
    public async Task<Result<IReadOnlyList<TimesheetDto>>> Handle(ListTimesheetsQuery query, CancellationToken cancellationToken)
    {
        var projects = (await access.ProjectIdsAsync(db, ProjectPermissions.TimesheetRead, cancellationToken))?.ToList();
        var me = currentUser.UserId;
        var myEmployee = await security.GetLinkedEmployeeIdAsync(me, cancellationToken);
        var tasks = db.ProjectTasks.AsNoTracking();
        var owned = db.Projects.AsNoTracking().Where(p => p.OwnerUserId == me).Select(p => p.Id);
        var visible = from t in db.Timesheets.AsNoTracking()
                      join task in tasks on t.ProjectTaskId equals task.Id
                      select new { t, task.ProjectId, TaskOwner = task.OwnerUserId };
        return await visible
            .WhereIf(projects is not null, x => projects!.Contains(x.ProjectId!.Value) || x.t.EmployeeId == myEmployee || x.TaskOwner == me
                                                || owned.Contains(x.ProjectId!.Value))
            .WhereIf(query.ProjectId is not null, x => x.ProjectId == query.ProjectId)
            .WhereIf(query.EmployeeId is not null, x => x.t.EmployeeId == query.EmployeeId)
            .WhereIf(query.From is not null, x => x.t.WorkDate >= query.From)
            .WhereIf(query.To is not null, x => x.t.WorkDate <= query.To)
            .WhereIf(query.Status is not null, x => x.t.Status == query.Status)
            .OrderByDescending(x => x.t.WorkDate).Take(2000).Select(x => x.t).Select(TimesheetMappings.Projection).ToListAsync(cancellationToken);
    }

    public async Task<Result<TimesheetDto>> Handle(CreateTimesheetCommand command, CancellationToken cancellationToken)
    {
        if (await security.GetLinkedEmployeeIdAsync(currentUser.UserId, cancellationToken) is not { } employeeId) return ProjectErrors.NoLinkedEmployee;
        var task = await db.ProjectTasks.AsNoTracking().FirstOrDefaultAsync(t => t.Id == command.ProjectTaskId, cancellationToken);
        if (task?.ProjectId is not { } projectId) return CommonErrors.ReferenceNotFound(nameof(ProjectTask), "projectTaskId");
        // Ghi cho công việc mình được giao (hoặc công việc con của nó) hoặc dự án trong phạm vi quyền xem.
        if (!await access.CanAccessAsync(db, ProjectPermissions.ProjectRead, projectId, cancellationToken) && !await access.CanCollaborateAsync(db, task, cancellationToken))
            return CommonErrors.ReferenceNotFound(nameof(ProjectTask), "projectTaskId");
        var checks = await CheckEntryAsync(task, employeeId, command.WorkDate, command.Minutes, null, cancellationToken);
        if (checks.IsFailure) return checks.Error;

        var timesheet = Timesheet.Create(currentUser.CompanyId, task.Id, employeeId, command.WorkDate, command.Minutes);
        db.Timesheets.Add(timesheet);
        await db.SaveChangesAsync(cancellationToken);
        return timesheet.ToDto();
    }

    public async Task<Result<TimesheetDto>> Handle(UpdateTimesheetCommand command, CancellationToken cancellationToken)
    {
        var timesheet = await OwnAsync(command.Id, cancellationToken);
        if (timesheet is null) return CommonErrors.NotFound(nameof(Timesheet));
        var version = db.CheckAndTrackVersion(timesheet, command.RowVersion);
        if (version.IsFailure) return version.Error;
        if (!timesheet.IsDraft) return ProjectErrors.TimesheetNotDraft;
        var task = await db.ProjectTasks.AsNoTracking().FirstAsync(t => t.Id == timesheet.ProjectTaskId, cancellationToken);
        var checks = await CheckEntryAsync(task, timesheet.EmployeeId, command.WorkDate, command.Minutes, timesheet.Id, cancellationToken);
        if (checks.IsFailure) return checks.Error;
        timesheet.Set(command.WorkDate, command.Minutes);
        await db.SaveChangesAsync(cancellationToken);
        return timesheet.ToDto();
    }

    public async Task<Result<TimesheetDto>> Handle(SubmitTimesheetCommand command, CancellationToken cancellationToken)
    {
        var timesheet = await OwnAsync(command.Id, cancellationToken);
        if (timesheet is null) return CommonErrors.NotFound(nameof(Timesheet));
        var version = db.CheckAndTrackVersion(timesheet, command.RowVersion);
        if (version.IsFailure) return version.Error;
        if (!timesheet.IsDraft) return ProjectErrors.TimesheetNotDraft;
        var task = await db.ProjectTasks.AsNoTracking().FirstAsync(t => t.Id == timesheet.ProjectTaskId, cancellationToken);
        var checks = await CheckEntryAsync(task, timesheet.EmployeeId, timesheet.WorkDate, timesheet.Minutes, timesheet.Id, cancellationToken);
        if (checks.IsFailure) return checks.Error;
        timesheet.Submit();
        await db.SaveChangesAsync(cancellationToken);
        return timesheet.ToDto();
    }

    public async Task<Result<TimesheetDto>> Handle(CancelTimesheetCommand command, CancellationToken cancellationToken)
    {
        var timesheet = await OwnAsync(command.Id, cancellationToken);
        if (timesheet is null) return CommonErrors.NotFound(nameof(Timesheet));
        var version = db.CheckAndTrackVersion(timesheet, command.RowVersion);
        if (version.IsFailure) return version.Error;
        timesheet.Cancel();
        await db.SaveChangesAsync(cancellationToken);
        return timesheet.ToDto();
    }

    public async Task<Result<TimesheetDto>> Handle(ApproveTimesheetCommand command, CancellationToken cancellationToken)
    {
        var (timesheet, error) = await ForApproverAsync(command.Id, command.RowVersion, cancellationToken);
        if (timesheet is null) return error!;
        var task = await db.ProjectTasks.AsNoTracking().FirstAsync(t => t.Id == timesheet.ProjectTaskId, cancellationToken);
        var total = await DayMinutesAsync(timesheet.EmployeeId, timesheet.WorkDate, timesheet.Id, cancellationToken);
        if (total + timesheet.Minutes > Timesheet.MinutesPerDay) return ProjectErrors.DayMinutesExceeded;
        timesheet.Approve();
        db.RecordAccess("Timesheet", timesheet.Id, "Approve", new { task = task.Id });
        await db.SaveChangesAsync(cancellationToken);
        return timesheet.ToDto();
    }

    public async Task<Result<TimesheetDto>> Handle(ReturnTimesheetCommand command, CancellationToken cancellationToken)
    {
        var (timesheet, error) = await ForApproverAsync(command.Id, command.RowVersion, cancellationToken);
        if (timesheet is null) return error!;
        timesheet.Return();
        db.RecordAccess("Timesheet", timesheet.Id, "Return", new { reason = command.Reason.Trim() });
        await db.SaveChangesAsync(cancellationToken);
        return timesheet.ToDto();
    }

    public async Task<Result<IReadOnlyList<ProjectLaborRateDto>>> Handle(ListLaborRatesQuery query, CancellationToken cancellationToken) =>
        await db.ProjectLaborRates.AsNoTracking().WhereIf(query.PositionId is not null, r => r.PositionId == query.PositionId)
            .OrderBy(r => r.PositionId).ThenByDescending(r => r.EffectiveFrom).Select(ProjectLaborRateMappings.Projection).ToListAsync(cancellationToken);

    public async Task<Result<ProjectLaborRateDto>> Handle(CreateLaborRateCommand command, CancellationToken cancellationToken)
    {
        if (!await organization.PositionExistsAsync(command.PositionId, cancellationToken)) return CommonErrors.ReferenceNotFound("Position", "positionId");
        // Một đơn giá mỗi chức danh tại mỗi ngày: không trùng khoảng hiệu lực.
        if (await db.ProjectLaborRates.AnyAsync(r => r.PositionId == command.PositionId && (r.EffectiveTo == null || r.EffectiveTo >= command.EffectiveFrom),
                cancellationToken))
            return ProjectErrors.RateOverlap;
        var rate = ProjectLaborRate.Create(currentUser.CompanyId, command.PositionId, command.HourlyRate, command.CurrencyCode, command.EffectiveFrom);
        db.ProjectLaborRates.Add(rate);
        db.RecordAccess("Project_Labor_Rate", rate.Id, "Create", new { position = rate.PositionId, rate.HourlyRate, rate.CurrencyCode, rate.EffectiveFrom });
        await db.SaveChangesAsync(cancellationToken);
        return rate.ToDto();
    }

    public async Task<Result<ProjectLaborRateDto>> Handle(EndLaborRateCommand command, CancellationToken cancellationToken)
    {
        var rate = await db.ProjectLaborRates.FirstOrDefaultAsync(r => r.Id == command.Id, cancellationToken);
        if (rate is null) return CommonErrors.NotFound(nameof(ProjectLaborRate));
        var version = db.CheckAndTrackVersion(rate, command.RowVersion);
        if (version.IsFailure) return version.Error;
        rate.End(command.LastDay);
        await db.SaveChangesAsync(cancellationToken);
        return rate.ToDto();
    }

    /// <summary>Timesheet của chính người gọi (nhân viên gắn với tài khoản).</summary>
    private async Task<Timesheet?> OwnAsync(Guid id, CancellationToken cancellationToken)
    {
        var employeeId = await security.GetLinkedEmployeeIdAsync(currentUser.UserId, cancellationToken);
        return employeeId is null ? null : await db.Timesheets.FirstOrDefaultAsync(t => t.Id == id && t.EmployeeId == employeeId, cancellationToken);
    }

    /// <summary>Chốt 2026-11-12: chỉ người phụ trách công việc hoặc chủ dự án; không tự duyệt.</summary>
    private async Task<(Timesheet? Timesheet, Error? Error)> ForApproverAsync(Guid id, byte[] rowVersion, CancellationToken cancellationToken)
    {
        var timesheet = await db.Timesheets.FirstOrDefaultAsync(t => t.Id == id, cancellationToken);
        if (timesheet is null) return (null, CommonErrors.NotFound(nameof(Timesheet)));
        var task = await db.ProjectTasks.AsNoTracking().FirstAsync(t => t.Id == timesheet.ProjectTaskId, cancellationToken);
        var project = await db.Projects.AsNoTracking().FirstAsync(p => p.Id == task.ProjectId, cancellationToken);
        var me = currentUser.UserId;
        if (task.OwnerUserId != me && project.OwnerUserId != me) return (null, ProjectErrors.NotTimesheetApprover);
        if (await security.GetLinkedEmployeeIdAsync(me, cancellationToken) == timesheet.EmployeeId) return (null, ProjectErrors.SelfApproval);
        var version = db.CheckAndTrackVersion(timesheet, rowVersion);
        if (version.IsFailure) return (null, version.Error);
        if (timesheet.Status != TimesheetStatus.Submitted) return (null, ProjectErrors.TimesheetNotSubmitted);
        return (timesheet, null);
    }

    private async Task<Result> CheckEntryAsync(ProjectTask task, Guid employeeId, DateOnly workDate, int minutes, Guid? excludeId,
        CancellationToken cancellationToken)
    {
        var project = await db.Projects.AsNoTracking().FirstAsync(p => p.Id == task.ProjectId, cancellationToken);
        if (!project.IsActive || task.IsClosed) return ProjectErrors.TimesheetTaskClosed;
        if (workDate > clock.GetLocalToday()) return ProjectErrors.WorkDateInFuture;
        if (await DayMinutesAsync(employeeId, workDate, excludeId, cancellationToken) + minutes > Timesheet.MinutesPerDay)
            return ProjectErrors.DayMinutesExceeded;
        return Result.Success();
    }

    /// <summary>Tổng phút đã ghi (chưa hủy) của nhân viên trong ngày, mọi dự án – đại lượng riêng của PRJ (BR-TIME-02).</summary>
    private Task<int> DayMinutesAsync(Guid employeeId, DateOnly workDate, Guid? excludeId, CancellationToken cancellationToken) =>
        db.Timesheets.Where(t => t.EmployeeId == employeeId && t.WorkDate == workDate && t.Status != TimesheetStatus.Cancelled && t.Id != excludeId)
            .SumAsync(t => t.Minutes, cancellationToken);
}
