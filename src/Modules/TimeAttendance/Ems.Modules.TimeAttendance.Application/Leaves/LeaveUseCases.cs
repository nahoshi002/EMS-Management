using Ems.BuildingBlocks.Application.Errors;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Paging;
using Ems.BuildingBlocks.Application.Persistence;
using Ems.BuildingBlocks.Application.Security;
using Ems.BuildingBlocks.Application.Workflow;
using Ems.Modules.HumanResource.Contracts;
using Ems.Modules.Platform.Contracts;
using Ems.Modules.TimeAttendance.Application.Attendances;
using Ems.Modules.TimeAttendance.Contracts;
using Ems.Modules.TimeAttendance.Domain;
using Ems.SharedKernel.Results;
using Ems.SharedKernel.Time;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Ems.Modules.TimeAttendance.Application.Leaves;

// API-TIME-08 · FR-TIME-004 (gửi, duyệt, hủy, quỹ phép; chặn trùng; hoàn quỹ theo quy trình hủy được duyệt). Chốt 2026-11-11: loại nghỉ và định mức
// năm trong cấu hình; số ngày = phần giao với ca đã phân / thời lượng ca; duyệt và hủy đơn đã duyệt qua SYS.

[RequirePermission(TimePermissions.LeaveRead)]
/// <param name="PendingApproval">true = chỉ đơn đang chờ duyệt (Nháp đã trình, quy trình chưa kết thúc); false = bỏ các đơn đó.</param>
/// <summary>Search: theo mã/họ tên nhân viên, mã loại nghỉ hoặc lý do.</summary>
/// <param name="OnDate">Đơn đã duyệt có nghỉ trong ngày này (giờ Việt Nam) – thẻ trang chủ TIME.Leave_Today.</param>
/// <param name="Id">Một đơn (GET /Leave_Request/{id}, tối ưu 2026-12-06 – thay cho tải 200 đơn rồi tìm); cùng kiểm phạm vi như danh sách.</param>
public sealed record ListLeaveRequestsQuery(PageRequest Page, Guid? EmployeeId, LeaveRequestStatus? Status, bool? PendingApproval = null, string? Search = null,
    DateOnly? OnDate = null, Guid? Id = null)
    : IQuery<PagedResult<LeaveRequestListItemDto>>;

[RequirePermission(TimePermissions.LeaveRead)]
public sealed record GetLeaveBalanceQuery(Guid EmployeeId, int? Year) : IQuery<IReadOnlyList<LeaveBalanceDto>>;

/// <summary>API-TIME-08: tạo đơn nghỉ nháp (cho bản thân hoặc người trong phạm vi).</summary>
[RequirePermission(TimePermissions.LeaveCreate)]
public sealed record CreateLeaveRequestCommand(Guid EmployeeId, string Type, DateTimeOffset StartAt, DateTimeOffset EndAt, string? Reason)
    : ICommand<LeaveRequestDto>;

[RequirePermission(TimePermissions.LeaveCreate)]
public sealed record UpdateLeaveRequestCommand(Guid Id, byte[] RowVersion, string Type, DateTimeOffset StartAt, DateTimeOffset EndAt, string? Reason)
    : ICommand<LeaveRequestDto>;

[RequirePermission(TimePermissions.LeaveSubmit)]
public sealed record SubmitLeaveRequestCommand(Guid Id) : ICommand<WorkflowInstanceDto>;

/// <summary>Hủy: đơn nháp hủy ngay (trả đơn); đơn đã duyệt → trình quy trình hủy (trả quy trình, 202).</summary>
[RequirePermission(TimePermissions.LeaveCancel)]
public sealed record CancelLeaveRequestCommand(Guid Id, byte[] RowVersion) : ICommand<LeaveCancellationResultDto>;

public sealed record LeaveCancellationResultDto(LeaveRequestDto Request, WorkflowInstanceDto? Workflow);

/// <summary>Quy tắc dùng chung: loại nghỉ, chặn trùng, số ngày và quỹ (FR-TIME-004).</summary>
internal sealed class LeavePolicy(ITimeDbContext db, IOptions<TimeOptions> options)
{
    public LeaveTypeOptions? Type(string code) =>
        options.Value.EffectiveLeaveTypes.FirstOrDefault(t => string.Equals(t.Code, code.Trim(), StringComparison.OrdinalIgnoreCase));

    public Task<bool> OverlapsAsync(Guid employeeId, DateTimeOffset from, DateTimeOffset to, Guid? exceptId, CancellationToken cancellationToken) =>
        db.LeaveRequests.AnyAsync(l => l.EmployeeId == employeeId && l.Id != exceptId
                                       && (l.Status == LeaveRequestStatus.Draft || l.Status == LeaveRequestStatus.Approved)
                                       && l.StartAt < to && from < l.EndAt, cancellationToken);

    public async Task<decimal> DaysAsync(Guid employeeId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
    {
        var dates = AttendanceEngine.DatesTouched(from, to);
        var (first, last) = (dates[0], dates[^1]);
        // Ca làm thêm (chốt 2026-12-11) không tính vào số ngày nghỉ.
        var overtimeShifts = db.WorkShiftSettings.Where(k => k.Kind == WorkShiftSettingKind.Overtime).Select(k => k.WorkShiftId);
        var shifts = await (from a in db.ShiftAssignments.AsNoTracking()
                            join s in db.WorkShifts.AsNoTracking() on a.WorkShiftId equals s.Id
                            where a.EmployeeId == employeeId && a.Status == ShiftAssignmentStatus.Planned && a.WorkDate >= first && a.WorkDate <= last
                                  && !overtimeShifts.Contains(s.Id)
                            select new { a.WorkDate, s }).ToListAsync(cancellationToken);
        return AttendanceCalculator.LeaveDays(from, to, shifts.Select(x => x.s.WindowOn(x.WorkDate)));
    }

    public async Task<IReadOnlyList<LeaveBalanceDto>> BalanceAsync(Guid employeeId, int year, CancellationToken cancellationToken)
    {
        var (from, to) = (EmsTime.StartOfLocalDayUtc(new DateOnly(year, 1, 1)), EmsTime.StartOfLocalDayUtc(new DateOnly(year + 1, 1, 1)));
        var requests = await db.LeaveRequests.AsNoTracking()
            .Where(l => l.EmployeeId == employeeId && l.StartAt >= from && l.StartAt < to
                        && (l.Status == LeaveRequestStatus.Approved || l.Status == LeaveRequestStatus.Draft))
            .ToListAsync(cancellationToken);
        var output = new List<LeaveBalanceDto>();
        foreach (var type in options.Value.EffectiveLeaveTypes.Where(t => t.AnnualDays is not null))
        {
            decimal used = 0, pending = 0;
            foreach (var r in requests.Where(r => string.Equals(r.Type, type.Code, StringComparison.OrdinalIgnoreCase)))
            {
                var days = await DaysAsync(employeeId, r.StartAt, r.EndAt, cancellationToken);
                if (r.Status == LeaveRequestStatus.Approved) used += days;
                else pending += days;
            }
            output.Add(new LeaveBalanceDto(employeeId, year, type.Code, type.AnnualDays!.Value, used, pending, type.AnnualDays.Value - used));
        }
        return output;
    }
}

internal sealed class LeaveHandlers(
    ITimeDbContext db,
    ICurrentUser currentUser,
    TimeAccess access,
    LeavePolicy policy,
    IHumanResourceModuleApi humanResource,
    IWorkflowModuleApi workflow,
    TimeProvider clock) :
    IQueryHandler<ListLeaveRequestsQuery, PagedResult<LeaveRequestListItemDto>>,
    IQueryHandler<GetLeaveBalanceQuery, IReadOnlyList<LeaveBalanceDto>>,
    ICommandHandler<CreateLeaveRequestCommand, LeaveRequestDto>,
    ICommandHandler<UpdateLeaveRequestCommand, LeaveRequestDto>,
    ICommandHandler<SubmitLeaveRequestCommand, WorkflowInstanceDto>,
    ICommandHandler<CancelLeaveRequestCommand, LeaveCancellationResultDto>
{
    private static readonly SortMap<LeaveRequest> Sort = new SortMap<LeaveRequest>()
        .Add("startAt", l => l.StartAt).Add("status", l => l.Status).Add("type", l => l.Type).Default("-startAt");

    public async Task<Result<PagedResult<LeaveRequestListItemDto>>> Handle(ListLeaveRequestsQuery query, CancellationToken cancellationToken)
    {
        var allowed = await access.EmployeesAsync(TimePermissions.LeaveRead, cancellationToken);
        var pendingIds = query.PendingApproval.HasValue
            ? (await workflow.GetPendingResourceIdsAsync(LeaveWorkflow.Type, null, cancellationToken)).ToList()
            : null;
        var search = query.Search?.Trim();
        var people = string.IsNullOrEmpty(search) ? null : await humanResource.FindEmployeeIdsAsync(search, 500, cancellationToken);
        var dayStart = query.OnDate is { } d ? EmsTime.StartOfLocalDayUtc(d) : (DateTimeOffset?)null;
        var dayEnd = query.OnDate is { } d2 ? EmsTime.StartOfLocalDayUtc(d2.AddDays(1)) : (DateTimeOffset?)null;
        var page = await db.LeaveRequests.AsNoTracking()
            .WhereIf(allowed is not null, l => allowed!.Contains(l.EmployeeId))
            .WhereIf(dayStart is not null, l => l.Status == LeaveRequestStatus.Approved && l.StartAt < dayEnd && l.EndAt > dayStart)
            .WhereIf(people is not null, l => people!.Contains(l.EmployeeId) || l.Type.Contains(search!) || (l.Reason != null && l.Reason.Contains(search!)))
            .WhereIf(query.EmployeeId.HasValue, l => l.EmployeeId == query.EmployeeId)
            .WhereIf(query.Id.HasValue, l => l.Id == query.Id)
            .WhereIf(query.Status.HasValue, l => l.Status == query.Status)
            .WhereIf(query.PendingApproval == true, l => pendingIds!.Contains(l.Id) && l.Status == LeaveRequestStatus.Draft)
            .WhereIf(query.PendingApproval == false, l => !pendingIds!.Contains(l.Id) || l.Status != LeaveRequestStatus.Draft)
            .ToPageAsync(query.Page, Sort, LeaveRequestMappings.Projection, cancellationToken);
        if (page.IsFailure) return page.Error;
        var ids = page.Value.Items.Select(l => l.Id).ToList();
        var pending = await workflow.GetPendingResourceIdsAsync(LeaveWorkflow.Type, ids, cancellationToken);
        var cancelling = await workflow.GetPendingResourceIdsAsync(LeaveCancellationWorkflow.Type, ids, cancellationToken);
        return new PagedResult<LeaveRequestListItemDto>(
            page.Value.Items.Select(l => LeaveRequestListItemDto.From(l, pending.Contains(l.Id), cancelling.Contains(l.Id))).ToList(),
            page.Value.PageNumber, page.Value.PageSize, page.Value.TotalCount) { Fields = page.Value.Fields };
    }

    public async Task<Result<IReadOnlyList<LeaveBalanceDto>>> Handle(GetLeaveBalanceQuery query, CancellationToken cancellationToken)
    {
        if (!await access.CanAccessAsync(TimePermissions.LeaveRead, query.EmployeeId, cancellationToken)) return CommonErrors.NotFound("Employee");
        return Result.Success(await policy.BalanceAsync(query.EmployeeId, query.Year ?? clock.GetLocalToday().Year, cancellationToken));
    }

    public async Task<Result<LeaveRequestDto>> Handle(CreateLeaveRequestCommand command, CancellationToken cancellationToken)
    {
        if (!await humanResource.EmployeeExistsAsync(command.EmployeeId, cancellationToken)) return CommonErrors.ReferenceNotFound("Employee", "employeeId");
        if (!await access.CanAccessAsync(TimePermissions.LeaveCreate, command.EmployeeId, cancellationToken)) return CommonErrors.NotFound("Employee");
        var check = await CheckAsync(command.EmployeeId, command.Type, command.StartAt, command.EndAt, null, cancellationToken);
        if (check.IsFailure) return check.Error;

        var request = LeaveRequest.Create(currentUser.CompanyId, command.EmployeeId, policy.Type(command.Type)!.Code, command.StartAt, command.EndAt, command.Reason);
        db.LeaveRequests.Add(request);
        await db.SaveChangesAsync(cancellationToken);
        return request.ToDto();
    }

    public async Task<Result<LeaveRequestDto>> Handle(UpdateLeaveRequestCommand command, CancellationToken cancellationToken)
    {
        var request = await FindAsync(TimePermissions.LeaveCreate, command.Id, cancellationToken);
        if (request is null) return CommonErrors.NotFound(nameof(LeaveRequest));
        var version = db.CheckAndTrackVersion(request, command.RowVersion);
        if (version.IsFailure) return version.Error;
        var check = await CheckAsync(request.EmployeeId, command.Type, command.StartAt, command.EndAt, request.Id, cancellationToken);
        if (check.IsFailure) return check.Error;

        request.Update(policy.Type(command.Type)!.Code, command.StartAt, command.EndAt, command.Reason);
        await db.SaveChangesAsync(cancellationToken);
        return request.ToDto();
    }

    public async Task<Result<WorkflowInstanceDto>> Handle(SubmitLeaveRequestCommand command, CancellationToken cancellationToken) =>
        await FindAsync(TimePermissions.LeaveSubmit, command.Id, cancellationToken) is null
            ? CommonErrors.NotFound(nameof(LeaveRequest))
            : await workflow.SubmitAsync(LeaveWorkflow.Type, command.Id, cancellationToken);

    public async Task<Result<LeaveCancellationResultDto>> Handle(CancelLeaveRequestCommand command, CancellationToken cancellationToken)
    {
        var request = await FindAsync(TimePermissions.LeaveCancel, command.Id, cancellationToken);
        if (request is null) return CommonErrors.NotFound(nameof(LeaveRequest));
        var version = db.CheckAndTrackVersion(request, command.RowVersion);
        if (version.IsFailure) return version.Error;

        if (request.IsDraft)
        {
            request.Cancel();
            await db.SaveChangesAsync(cancellationToken);
            return new LeaveCancellationResultDto(request.ToDto(), null);
        }
        if (request.Status != LeaveRequestStatus.Approved) return TimeErrors.LeaveNotApproved;
        var instance = await workflow.SubmitAsync(LeaveCancellationWorkflow.Type, request.Id, cancellationToken);
        if (instance.IsFailure) return instance.Error;
        return new LeaveCancellationResultDto(request.ToDto(), instance.Value);
    }

    private async Task<Result> CheckAsync(Guid employeeId, string type, DateTimeOffset from, DateTimeOffset to, Guid? exceptId, CancellationToken cancellationToken)
    {
        if (policy.Type(type) is null) return TimeErrors.LeaveTypeUnknown(type);
        if (to <= from) return TimeErrors.LeaveRangeInvalid;
        if (await policy.OverlapsAsync(employeeId, from, to, exceptId, cancellationToken)) return TimeErrors.LeaveOverlap;
        return Result.Success();
    }

    private async Task<LeaveRequest?> FindAsync(string permission, Guid id, CancellationToken cancellationToken)
    {
        var request = await db.LeaveRequests.FirstOrDefaultAsync(l => l.Id == id, cancellationToken);
        return request is not null && await access.CanAccessAsync(permission, request.EmployeeId, cancellationToken) ? request : null;
    }
}

/// <summary>
/// Đơn nghỉ là hồ sơ nguồn quy trình duyệt (Resource_Type = "Leave_Request"). Trình được khi nháp, loại nghỉ còn cấu hình, không trùng đơn khác,
/// có ca bị nghỉ và đủ quỹ (loại có định mức). Duyệt xong: Approved và tính lại công các ngày bị ảnh hưởng ở kỳ đang mở.
/// </summary>
internal sealed class LeaveWorkflow(ITimeDbContext db, LeavePolicy policy, AttendanceEngine engine, ILogger<LeaveWorkflow> logger)
    : IWorkflowResourceProvider, IWorkflowOutcomeHandler
{
    public const string Type = "Leave_Request";

    public string ResourceType => Type;

    public async Task<Result<WorkflowResourceSnapshot>> GetSnapshotAsync(Guid resourceId, CancellationToken cancellationToken = default)
    {
        var request = await db.LeaveRequests.AsNoTracking().FirstOrDefaultAsync(l => l.Id == resourceId, cancellationToken);
        if (request is null) return CommonErrors.NotFound(nameof(LeaveRequest));
        if (!request.IsDraft) return TimeErrors.LeaveNotDraft;
        var type = policy.Type(request.Type);
        if (type is null) return TimeErrors.LeaveTypeUnknown(request.Type);
        if (await policy.OverlapsAsync(request.EmployeeId, request.StartAt, request.EndAt, request.Id, cancellationToken)) return TimeErrors.LeaveOverlap;

        var days = await policy.DaysAsync(request.EmployeeId, request.StartAt, request.EndAt, cancellationToken);
        if (days <= 0) return TimeErrors.LeaveNoShift;
        if (type.AnnualDays is not null)
        {
            var balance = (await policy.BalanceAsync(request.EmployeeId, EmsTime.ToLocalDate(request.StartAt).Year, cancellationToken))
                .First(b => b.Type == type.Code);
            if (days > balance.Remaining) return TimeErrors.LeaveQuotaExceeded(days, balance.Remaining);
        }
        return new WorkflowResourceSnapshot(RecordVersion.Of(request, request.RowVersion, request.UpdatedAt, request.CreatedAt), request.CreatedByUserId, null);
    }

    public async Task ApplyAsync(WorkflowCompletion completion, CancellationToken cancellationToken = default)
    {
        var request = await db.LeaveRequests.FirstOrDefaultAsync(l => l.Id == completion.ResourceId, cancellationToken);
        if (request is null) return;
        if (!request.IsDraft)
        {
            // Xử lý lại sau khi bước tính công trước đó lỗi (Outbox thử lại): đơn đã duyệt → tính lại công (idempotent).
            if (completion.Outcome == WorkflowOutcome.Approved && request.Status == LeaveRequestStatus.Approved)
            {
                await engine.RecalculateDatesAsync(request.EmployeeId, AttendanceEngine.DatesTouched(request.StartAt, request.EndAt), cancellationToken);
                await db.SaveChangesAsync(cancellationToken);
            }
            return;
        }
        if (completion.Outcome == WorkflowOutcome.Rejected) request.Reject();
        else if (completion.Outcome == WorkflowOutcome.Approved)
        {
            if (RecordVersion.Of(request, request.RowVersion, request.UpdatedAt, request.CreatedAt) != completion.ResourceVersion)
            {
                logger.LogWarning("Đơn nghỉ {LeaveId} đã đổi sau khi trình (quy trình {InstanceId}).", request.Id, completion.InstanceId);
                return;
            }
            // FR-TIME-004: kiểm quỹ lại lúc áp kết quả (đơn khác cùng nhân viên có thể đã được duyệt sau khi đơn này trình).
            if (policy.Type(request.Type) is { AnnualDays: not null } type)
            {
                var days = await policy.DaysAsync(request.EmployeeId, request.StartAt, request.EndAt, cancellationToken);
                var balance = (await policy.BalanceAsync(request.EmployeeId, EmsTime.ToLocalDate(request.StartAt).Year, cancellationToken))
                    .First(b => b.Type == type.Code);
                if (days > balance.Remaining)
                {
                    logger.LogWarning("Đơn nghỉ {LeaveId} vượt quỹ còn lại {Remaining} lúc duyệt: giữ nháp.", request.Id, balance.Remaining);
                    return;
                }
            }
            request.Approve();
        }
        else return;
        await db.SaveChangesAsync(cancellationToken);
        if (request.Status == LeaveRequestStatus.Approved)
        {
            await engine.RecalculateDatesAsync(request.EmployeeId, AttendanceEngine.DatesTouched(request.StartAt, request.EndAt), cancellationToken);
            await db.SaveChangesAsync(cancellationToken);
        }
    }
}

/// <summary>
/// Hủy đơn đã duyệt (Resource_Type = "Leave_Request_Cancellation", Resource_ID = đơn nghỉ): duyệt xong đơn Cancelled → quỹ được hoàn
/// (quỹ tính từ đơn đã duyệt) và công các ngày ở kỳ đang mở được tính lại. Ngày thuộc kỳ đã khóa cần mở khóa kỳ.
/// </summary>
internal sealed class LeaveCancellationWorkflow(ITimeDbContext db, AttendanceEngine engine)
    : IWorkflowResourceProvider, IWorkflowOutcomeHandler
{
    public const string Type = "Leave_Request_Cancellation";

    public string ResourceType => Type;

    public async Task<Result<WorkflowResourceSnapshot>> GetSnapshotAsync(Guid resourceId, CancellationToken cancellationToken = default)
    {
        var request = await db.LeaveRequests.AsNoTracking().FirstOrDefaultAsync(l => l.Id == resourceId, cancellationToken);
        if (request is null) return CommonErrors.NotFound(nameof(LeaveRequest));
        if (request.Status != LeaveRequestStatus.Approved) return TimeErrors.LeaveNotApproved;
        // Người lập đề nghị hủy là người trình (SYS chặn tự duyệt cuối qua người tạo quy trình); không trả người gọi vì SYS gọi lại lúc duyệt.
        return new WorkflowResourceSnapshot(RecordVersion.Of(request, request.RowVersion, request.UpdatedAt, request.CreatedAt), null, null);
    }

    public async Task ApplyAsync(WorkflowCompletion completion, CancellationToken cancellationToken = default)
    {
        if (completion.Outcome != WorkflowOutcome.Approved) return;
        var request = await db.LeaveRequests.FirstOrDefaultAsync(l => l.Id == completion.ResourceId, cancellationToken);
        if (request is null || request.Status is not (LeaveRequestStatus.Approved or LeaveRequestStatus.Cancelled)) return;
        if (request.Status == LeaveRequestStatus.Approved)
        {
            request.Cancel();
            await db.SaveChangesAsync(cancellationToken);
        }
        // Đã hủy (xử lý lại sau lỗi tính công): chỉ tính lại – idempotent.
        await engine.RecalculateDatesAsync(request.EmployeeId, AttendanceEngine.DatesTouched(request.StartAt, request.EndAt), cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
    }
}
