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

namespace Ems.Modules.TimeAttendance.Application.Rosters;

// Đổi ca / nhờ làm thay (chốt 2026-11-14): người đề nghị chọn ca của mình (từ hôm nay), đồng nghiệp đồng ý, trưởng khoa duyệt qua SYS
// (Resource_Type "Shift_Swap_Request"); hệ thống kiểm ràng buộc khi tạo, khi đồng ý và khi áp kết quả; có lịch sử, không xóa.

/// <summary>Đề nghị của tôi (người đề nghị hoặc đồng nghiệp được đề nghị).</summary>
[RequirePermission(TimePermissions.SwapCreate)]
public sealed record ListMySwapsQuery : IQuery<IReadOnlyList<ShiftSwapViewDto>>;

/// <summary>Đề nghị đổi ca trong phạm vi khoa (theo khoa chính của người đề nghị).</summary>
[RequirePermission(TimePermissions.SwapRead)]
public sealed record ListSwapsQuery(ShiftSwapRequestStatus? Status) : IQuery<IReadOnlyList<ShiftSwapViewDto>>;

/// <summary>Đồng nghiệp cùng khoa và ca của họ quanh ngày ca cần đổi (±7 ngày).</summary>
[RequirePermission(TimePermissions.SwapCreate)]
public sealed record ListSwapCandidatesQuery(Guid ShiftAssignmentId) : IQuery<IReadOnlyList<SwapCandidateDto>>;

[RequirePermission(TimePermissions.SwapCreate)]
public sealed record CreateShiftSwapCommand(string Type, Guid ShiftAssignmentId, Guid CounterpartEmployeeId, Guid? CounterpartAssignmentId, string Reason)
    : ICommand<ShiftSwapViewDto>;

/// <summary>Đồng nghiệp trả lời; đồng ý → trình SYS (202 khi trình được, kèm đề nghị cập nhật).</summary>
[RequirePermission(TimePermissions.SwapCreate)]
public sealed record RespondShiftSwapCommand(Guid Id, byte[] RowVersion, bool Accept) : ICommand<ShiftSwapViewDto>;

[RequirePermission(TimePermissions.SwapCreate)]
public sealed record CancelShiftSwapCommand(Guid Id, byte[] RowVersion) : ICommand<ShiftSwapViewDto>;

internal sealed class CreateSwapValidator : AbstractValidator<CreateShiftSwapCommand>
{
    public CreateSwapValidator()
    {
        RuleFor(x => x.Type).IsEnumName(typeof(ShiftSwapRequestType), caseSensitive: true);
        RuleFor(x => x.ShiftAssignmentId).RequiredId();
        RuleFor(x => x.CounterpartEmployeeId).RequiredId();
        RuleFor(x => x.Reason).RequiredText(1000);
    }
}

/// <summary>Mô phỏng lịch sau khi đổi và kiểm ràng buộc; áp đổi ca vào phân ca.</summary>
public sealed class SwapPlanner(ITimeDbContext db, RosterSupport support)
{
    /// <summary>Vi phạm ràng buộc nếu thực hiện đề nghị (ca liên quan phải còn hiệu lực).</summary>
    public async Task<Result<IReadOnlyList<RosterViolation>>> CheckAsync(ShiftSwapRequestType type, Guid requester, Guid assignmentId, Guid counterpart,
        Guid? counterpartAssignmentId, CancellationToken cancellationToken)
    {
        var mine = await db.ShiftAssignments.AsNoTracking().FirstOrDefaultAsync(a => a.Id == assignmentId, cancellationToken);
        var theirs = counterpartAssignmentId is { } cid ? await db.ShiftAssignments.AsNoTracking().FirstOrDefaultAsync(a => a.Id == cid, cancellationToken) : null;
        if (mine is null || !mine.IsPlanned || mine.EmployeeId != requester) return RosterErrors.SwapShiftChanged;
        if (type == ShiftSwapRequestType.Swap && (theirs is null || !theirs.IsPlanned || theirs.EmployeeId != counterpart)) return RosterErrors.SwapShiftChanged;

        var dates = new[] { mine.WorkDate, theirs?.WorkDate ?? mine.WorkDate };
        var start = dates.Min();
        var end = dates.Max();
        var people = new[] { requester, counterpart };
        var current = await support.ExternalAsync(people, start, end, new HashSet<Guid>(), cancellationToken);
        // Bỏ các ca được đổi, thêm ca sau khi đổi (đánh dấu không cố định để được kiểm).
        var cells = current.Where(c => !(c.EmployeeId == requester && c.Date == mine.WorkDate && c.ShiftId == mine.WorkShiftId)
                                       && !(theirs is not null && c.EmployeeId == counterpart && c.Date == theirs.WorkDate && c.ShiftId == theirs.WorkShiftId))
            .ToList();
        cells.Add(new PlanCell(counterpart, mine.WorkDate, mine.WorkShiftId, false));
        if (theirs is not null) cells.Add(new PlanCell(requester, theirs.WorkDate, theirs.WorkShiftId, false));
        var leave = await support.LeaveDaysAsync(people, start, end, cancellationToken);
        var planner = support.Planner(await support.ShiftsAsync(cancellationToken), leave);
        var changed = cells.Where(c => !c.Fixed).ToList();
        return Result.Success<IReadOnlyList<RosterViolation>>(planner.Check(cells)
            .Where(v => changed.Any(c => c.EmployeeId == v.EmployeeId && Math.Abs(c.Date.DayNumber - v.Date.DayNumber) <= 1)).ToList());
    }

    /// <summary>Áp đề nghị đã duyệt: hủy ca cũ, tạo ca mới (ghi chú lịch sử ở Audit_Log của tầng gọi).</summary>
    public async Task<bool> ApplyAsync(ShiftSwapRequest request, CancellationToken cancellationToken)
    {
        var mine = await db.ShiftAssignments.FirstOrDefaultAsync(a => a.Id == request.ShiftAssignmentId, cancellationToken);
        var theirs = request.CounterpartAssignmentId is { } cid ? await db.ShiftAssignments.FirstOrDefaultAsync(a => a.Id == cid, cancellationToken) : null;
        if (mine is null || !mine.IsPlanned || (request.Type == ShiftSwapRequestType.Swap && (theirs is null || !theirs.IsPlanned))) return false;
        mine.Cancel();
        theirs?.Cancel();
        db.ShiftAssignments.Add(ShiftAssignment.Create(request.CompanyId, request.CounterpartEmployeeId, mine.WorkShiftId, mine.WorkDate));
        if (theirs is not null) db.ShiftAssignments.Add(ShiftAssignment.Create(request.CompanyId, request.RequesterEmployeeId, theirs.WorkShiftId, theirs.WorkDate));
        return true;
    }
}

internal sealed class SwapHandlers(
    ITimeDbContext db,
    ICurrentUser currentUser,
    ISecurityModuleApi security,
    IHumanResourceModuleApi humanResource,
    RosterSupport support,
    SwapPlanner planner,
    IWorkflowModuleApi workflow,
    IModuleTransaction transaction,
    INotificationPublisher notifications,
    TimeProvider clock) :
    IQueryHandler<ListMySwapsQuery, IReadOnlyList<ShiftSwapViewDto>>,
    IQueryHandler<ListSwapsQuery, IReadOnlyList<ShiftSwapViewDto>>,
    IQueryHandler<ListSwapCandidatesQuery, IReadOnlyList<SwapCandidateDto>>,
    ICommandHandler<CreateShiftSwapCommand, ShiftSwapViewDto>,
    ICommandHandler<RespondShiftSwapCommand, ShiftSwapViewDto>,
    ICommandHandler<CancelShiftSwapCommand, ShiftSwapViewDto>
{
    private async Task<Guid?> MeAsync(CancellationToken cancellationToken) => await security.GetLinkedEmployeeIdAsync(currentUser.UserId, cancellationToken);

    public async Task<Result<IReadOnlyList<ShiftSwapViewDto>>> Handle(ListMySwapsQuery query, CancellationToken cancellationToken)
    {
        if (await MeAsync(cancellationToken) is not { } me) return Result.Success<IReadOnlyList<ShiftSwapViewDto>>([]);
        var items = await db.ShiftSwapRequests.AsNoTracking().Where(r => r.RequesterEmployeeId == me || r.CounterpartEmployeeId == me)
            .OrderByDescending(r => r.CreatedAt).Take(200).ToListAsync(cancellationToken);
        return Result.Success(await ViewsAsync(items, me, cancellationToken));
    }

    public async Task<Result<IReadOnlyList<ShiftSwapViewDto>>> Handle(ListSwapsQuery query, CancellationToken cancellationToken)
    {
        var items = await db.ShiftSwapRequests.AsNoTracking().Where(r => query.Status == null || r.Status == query.Status)
            .OrderByDescending(r => r.CreatedAt).Take(500).ToListAsync(cancellationToken);
        if (await support.DepartmentsAsync(TimePermissions.SwapRead, cancellationToken) is { } departments)
        {
            var today = clock.GetLocalToday();
            var keep = new List<ShiftSwapRequest>();
            foreach (var r in items)
                if ((await humanResource.GetPrimaryPlacementAsync(r.RequesterEmployeeId, today, cancellationToken))?.DepartmentId is { } d && departments.Contains(d))
                    keep.Add(r);
            items = keep;
        }
        return Result.Success(await ViewsAsync(items, await MeAsync(cancellationToken), cancellationToken));
    }

    public async Task<Result<IReadOnlyList<SwapCandidateDto>>> Handle(ListSwapCandidatesQuery query, CancellationToken cancellationToken)
    {
        if (await MeAsync(cancellationToken) is not { } me) return RosterErrors.SwapNotOwnShift;
        var mine = await db.ShiftAssignments.AsNoTracking().FirstOrDefaultAsync(a => a.Id == query.ShiftAssignmentId, cancellationToken);
        if (mine is null || mine.EmployeeId != me) return RosterErrors.SwapNotOwnShift;
        var department = (await humanResource.GetPrimaryPlacementAsync(me, mine.WorkDate, cancellationToken))?.DepartmentId;
        if (department is null) return Result.Success<IReadOnlyList<SwapCandidateDto>>([]);
        var colleagues = (await humanResource.GetPrimaryEmployeeIdsAsync(department.Value, mine.WorkDate, cancellationToken)).Where(id => id != me).ToList();
        var today = clock.GetLocalToday();
        var from = new[] { mine.WorkDate.AddDays(-7), today }.Max();
        var to = mine.WorkDate.AddDays(7);
        var assignments = await db.ShiftAssignments.AsNoTracking()
            .Where(a => colleagues.Contains(a.EmployeeId) && a.Status == ShiftAssignmentStatus.Planned && a.WorkDate >= from && a.WorkDate <= to)
            .OrderBy(a => a.WorkDate).ToListAsync(cancellationToken);
        var shifts = await db.WorkShifts.AsNoTracking().ToDictionaryAsync(s => s.Id, cancellationToken);
        var contacts = await humanResource.GetEmployeeContactsAsync(colleagues, today, cancellationToken);
        return contacts.OrderBy(c => c.Code, StringComparer.Ordinal).Select(c => new SwapCandidateDto(c.EmployeeId, c.Code, c.Name,
            assignments.Where(a => a.EmployeeId == c.EmployeeId).Select(a => Info(a, shifts)).ToList())).ToList();
    }

    public async Task<Result<ShiftSwapViewDto>> Handle(CreateShiftSwapCommand command, CancellationToken cancellationToken)
    {
        if (await MeAsync(cancellationToken) is not { } me) return RosterErrors.SwapNotOwnShift;
        var mine = await db.ShiftAssignments.AsNoTracking().FirstOrDefaultAsync(a => a.Id == command.ShiftAssignmentId, cancellationToken);
        if (mine is null || mine.EmployeeId != me || !mine.IsPlanned) return RosterErrors.SwapNotOwnShift;
        if (mine.WorkDate < clock.GetLocalToday()) return RosterErrors.SwapPastShift;
        if (!await humanResource.EmployeeExistsAsync(command.CounterpartEmployeeId, cancellationToken))
            return CommonErrors.ReferenceNotFound("Employee", "counterpartEmployeeId");
        var type = Enum.Parse<ShiftSwapRequestType>(command.Type);
        if (await db.ShiftSwapRequests.AnyAsync(r => r.ShiftAssignmentId == mine.Id
                                                    && (r.Status == ShiftSwapRequestStatus.Pending_Counterpart || r.Status == ShiftSwapRequestStatus.Pending_Approval),
                cancellationToken))
            return Error.Conflict("TIME_SWAP_EXISTS", "Ca này đang có đề nghị đổi chưa xử lý.");
        var request = ShiftSwapRequest.Create(currentUser.CompanyId, type, me, mine.Id, command.CounterpartEmployeeId, command.CounterpartAssignmentId,
            command.Reason);
        if (command.CounterpartAssignmentId is { } theirs
            && await db.ShiftAssignments.AsNoTracking().FirstOrDefaultAsync(a => a.Id == theirs, cancellationToken) is { } other
            && other.WorkDate < clock.GetLocalToday())
            return RosterErrors.SwapPastShift;
        var check = await planner.CheckAsync(type, me, mine.Id, command.CounterpartEmployeeId, command.CounterpartAssignmentId, cancellationToken);
        if (check.IsFailure) return check.Error;
        if (check.Value.Count > 0) return RosterErrors.ConstraintsViolated(check.Value);
        db.ShiftSwapRequests.Add(request);
        await db.SaveChangesAsync(cancellationToken);
        await NotifyAsync(request.CounterpartEmployeeId, request, () => type == ShiftSwapRequestType.Swap
                ? Texts.T("Đồng nghiệp đề nghị đổi ca – chờ bạn trả lời") : Texts.T("Đồng nghiệp đề nghị làm thay – chờ bạn trả lời"),
            cancellationToken);
        return (await ViewsAsync([request], me, cancellationToken))[0];
    }

    public async Task<Result<ShiftSwapViewDto>> Handle(RespondShiftSwapCommand command, CancellationToken cancellationToken)
    {
        var me = await MeAsync(cancellationToken);
        var request = await db.ShiftSwapRequests.FirstOrDefaultAsync(r => r.Id == command.Id, cancellationToken);
        if (request is null || me is null || (request.CounterpartEmployeeId != me && request.RequesterEmployeeId != me)) return CommonErrors.NotFound(nameof(ShiftSwapRequest));
        if (request.CounterpartEmployeeId != me) return RosterErrors.SwapNotCounterpart;
        var version = db.CheckAndTrackVersion(request, command.RowVersion);
        if (version.IsFailure) return version.Error;
        var now = clock.GetUtcNow();
        if (!command.Accept)
        {
            request.Decline(now);
            await db.SaveChangesAsync(cancellationToken);
            await NotifyAsync(request.RequesterEmployeeId, request, () => Texts.T("Đồng nghiệp từ chối đề nghị đổi ca"), cancellationToken);
            return (await ViewsAsync([request], me, cancellationToken))[0];
        }
        var check = await planner.CheckAsync(request.Type, request.RequesterEmployeeId, request.ShiftAssignmentId, request.CounterpartEmployeeId,
            request.CounterpartAssignmentId, cancellationToken);
        if (check.IsFailure) return check.Error;
        if (check.Value.Count > 0) return RosterErrors.ConstraintsViolated(check.Value);
        request.Accept(now);
        // Đồng ý + trình duyệt trong một giao dịch (rà soát luồng B2): trình không được thì hoàn tác, đề nghị vẫn chờ đồng nghiệp để thử lại.
        var submitted = await transaction.SaveAndRunAsync(db, () => workflow.SubmitAsync(SwapWorkflow.Type, request.Id, cancellationToken), cancellationToken);
        if (submitted.IsFailure)
        {
            // Giao dịch đã hoàn tác; đưa bản đang theo dõi về đúng trạng thái chờ đồng nghiệp (CSDL không giao dịch như kiểm thử InMemory cũng đúng).
            request.SubmissionFailed();
            await db.SaveChangesAsync(CancellationToken.None);
            return submitted.Error;
        }
        await NotifyAsync(request.RequesterEmployeeId, request, () => Texts.T("Đồng nghiệp đồng ý đổi ca – đã trình trưởng khoa duyệt"), cancellationToken);
        return (await ViewsAsync([request], me, cancellationToken))[0];
    }

    public async Task<Result<ShiftSwapViewDto>> Handle(CancelShiftSwapCommand command, CancellationToken cancellationToken)
    {
        var me = await MeAsync(cancellationToken);
        var request = await db.ShiftSwapRequests.FirstOrDefaultAsync(r => r.Id == command.Id, cancellationToken);
        if (request is null || me is null || (request.CounterpartEmployeeId != me && request.RequesterEmployeeId != me)) return CommonErrors.NotFound(nameof(ShiftSwapRequest));
        if (request.RequesterEmployeeId != me) return RosterErrors.SwapNotRequester;
        var version = db.CheckAndTrackVersion(request, command.RowVersion);
        if (version.IsFailure) return version.Error;
        if (request.Status == ShiftSwapRequestStatus.Pending_Approval)
            return Error.Conflict("TIME_SWAP_PENDING_APPROVAL", "Đề nghị đang chờ duyệt: hủy ở quy trình duyệt (rút hồ sơ trình).");
        request.Cancel();
        await db.SaveChangesAsync(cancellationToken);
        return (await ViewsAsync([request], me, cancellationToken))[0];
    }

    private async Task NotifyAsync(Guid employeeId, ShiftSwapRequest request, Func<string> title, CancellationToken cancellationToken)
    {
        if (await security.FindActiveUserIdByEmployeeAsync(employeeId, cancellationToken) is not { } user) return;
        await notifications.PublishAsync(NotificationRequest.Localized([user], SwapWorkflow.Type, request.Id, title,
            $"Swap:{request.Id:N}:{request.Status}"), cancellationToken);
    }

    private static SwapShiftInfoDto Info(ShiftAssignment a, IReadOnlyDictionary<Guid, WorkShift> shifts) =>
        new(a.Id, a.WorkDate, shifts.GetValueOrDefault(a.WorkShiftId)?.Code ?? "", shifts.GetValueOrDefault(a.WorkShiftId)?.Name ?? "");

    private async Task<IReadOnlyList<ShiftSwapViewDto>> ViewsAsync(IReadOnlyList<ShiftSwapRequest> items, Guid? me, CancellationToken cancellationToken)
    {
        var assignmentIds = items.Select(r => r.ShiftAssignmentId).Concat(items.Where(r => r.CounterpartAssignmentId != null).Select(r => r.CounterpartAssignmentId!.Value))
            .Distinct().ToList();
        var assignments = await db.ShiftAssignments.AsNoTracking().Where(a => assignmentIds.Contains(a.Id)).ToDictionaryAsync(a => a.Id, cancellationToken);
        var shifts = await db.WorkShifts.AsNoTracking().ToDictionaryAsync(s => s.Id, cancellationToken);
        var people = (await humanResource.GetEmployeeContactsAsync(items.SelectMany(r => new[] { r.RequesterEmployeeId, r.CounterpartEmployeeId }).Distinct().ToList(),
            clock.GetLocalToday(), cancellationToken)).ToDictionary(c => c.EmployeeId);
        string Name(Guid id) => people.TryGetValue(id, out var c) ? $"{c.Code} – {c.Name}" : id.ToString()[..8];
        return items.Select(r => new ShiftSwapViewDto(r.ToDto(), Name(r.RequesterEmployeeId), Name(r.CounterpartEmployeeId),
            assignments.TryGetValue(r.ShiftAssignmentId, out var a) ? Info(a, shifts) : null,
            r.CounterpartAssignmentId is { } cid && assignments.TryGetValue(cid, out var b) ? Info(b, shifts) : null,
            me == r.RequesterEmployeeId, me == r.CounterpartEmployeeId)).ToList();
    }
}

/// <summary>
/// Đề nghị đổi ca là hồ sơ nguồn SYS (Resource_Type "Shift_Swap_Request", người lập = người đề nghị): duyệt → kiểm lại ràng buộc và đổi phân ca
/// (ca liên quan đã đổi/hủy hoặc vi phạm → Rejected, ghi nhật ký); từ chối/trả → Rejected.
/// </summary>
internal sealed class SwapWorkflow(ITimeDbContext db, SwapPlanner planner, ISecurityModuleApi security, INotificationPublisher notifications,
    ILogger<SwapWorkflow> logger) : IWorkflowResourceProvider, IWorkflowOutcomeHandler
{
    public const string Type = "Shift_Swap_Request";

    public string ResourceType => Type;

    public async Task<Result<WorkflowResourceSnapshot>> GetSnapshotAsync(Guid resourceId, CancellationToken cancellationToken = default)
    {
        var request = await db.ShiftSwapRequests.AsNoTracking().FirstOrDefaultAsync(r => r.Id == resourceId, cancellationToken);
        if (request is null) return CommonErrors.NotFound(nameof(ShiftSwapRequest));
        if (request.Status != ShiftSwapRequestStatus.Pending_Approval) return RosterErrors.SwapShiftChanged;
        var preparedBy = await security.FindActiveUserIdByEmployeeAsync(request.RequesterEmployeeId, cancellationToken);
        return new WorkflowResourceSnapshot($"{request.Id:N}|{request.ShiftAssignmentId:N}|{request.CounterpartAssignmentId:N}|{request.Type}", preparedBy, null);
    }

    public async Task ApplyAsync(WorkflowCompletion completion, CancellationToken cancellationToken = default)
    {
        var request = await db.ShiftSwapRequests.FirstOrDefaultAsync(r => r.Id == completion.ResourceId, cancellationToken);
        if (request is null || request.Status != ShiftSwapRequestStatus.Pending_Approval) return;
        var ok = false;
        if (completion.Outcome == WorkflowOutcome.Approved)
        {
            var check = await planner.CheckAsync(request.Type, request.RequesterEmployeeId, request.ShiftAssignmentId, request.CounterpartEmployeeId,
                request.CounterpartAssignmentId, cancellationToken);
            ok = check.IsSuccess && check.Value.Count == 0 && await planner.ApplyAsync(request, cancellationToken);
            if (!ok) logger.LogWarning("Đề nghị đổi ca {RequestId} được duyệt nhưng ca đã đổi hoặc vi phạm ràng buộc – từ chối.", request.Id);
        }
        if (ok) request.Approve();
        else request.Reject();
        db.RecordAccess(Type, request.Id, ok ? "Apply" : "Reject", new { outcome = completion.Outcome.ToString() });
        await db.SaveChangesAsync(cancellationToken);

        var users = (await security.GetActiveUserIdsByEmployeesAsync([request.RequesterEmployeeId, request.CounterpartEmployeeId], cancellationToken))
            .Values.ToList();
        if (users.Count > 0)
            await notifications.PublishAsync(NotificationRequest.Localized(users, Type, request.Id,
                () => ok ? Texts.T("Đề nghị đổi ca đã được duyệt – lịch làm việc đã cập nhật") : Texts.T("Đề nghị đổi ca không được chấp thuận"), $"Swap_Result:{request.Id:N}"), cancellationToken);
    }
}

/// <summary>Đề nghị đổi ca làm nguồn liên kết: người đề nghị, đồng nghiệp hoặc người có quyền xem đổi ca.</summary>
internal sealed class SwapResourceAccess(ITimeDbContext db, ICurrentUser currentUser, ISecurityModuleApi security, IPermissionService permissions)
    : IResourceAccessProvider
{
    public string ResourceType => SwapWorkflow.Type;

    public Task<bool> ExistsAsync(Guid resourceId, CancellationToken cancellationToken = default) =>
        db.ShiftSwapRequests.AnyAsync(r => r.Id == resourceId, cancellationToken);

    public async Task<bool> CanReadAsync(Guid resourceId, CancellationToken cancellationToken = default)
    {
        var request = await db.ShiftSwapRequests.AsNoTracking().FirstOrDefaultAsync(r => r.Id == resourceId, cancellationToken);
        if (request is null) return false;
        if (await permissions.HasPermissionAsync(TimePermissions.SwapRead, cancellationToken)) return true;
        var me = await security.GetLinkedEmployeeIdAsync(currentUser.UserId, cancellationToken);
        return me == request.RequesterEmployeeId || me == request.CounterpartEmployeeId;
    }
}
