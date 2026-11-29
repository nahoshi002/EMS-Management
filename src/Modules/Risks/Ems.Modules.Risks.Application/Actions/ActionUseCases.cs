using System.Security.Cryptography;
using System.Text;
using Ems.BuildingBlocks.Application.Errors;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Paging;
using Ems.BuildingBlocks.Application.Persistence;
using Ems.BuildingBlocks.Application.Security;
using Ems.BuildingBlocks.Application.Validation;
using Ems.BuildingBlocks.Application.Workflow;
using Ems.Modules.Documents.Contracts;
using Ems.Modules.Platform.Contracts;
using Ems.Modules.Projects.Contracts;
using Ems.Modules.Risks.Contracts;
using Ems.Modules.Risks.Domain;
using Ems.SharedKernel.Results;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Ems.Modules.Risks.Application.Actions;

// FR-RSK-003 (UAT-103), FR-RSK-006 (UAT-106), BR-RSK-01, AC15, AC07 – chốt 2026-11-12.

[RequirePermission(RiskPermissions.ActionRead)]
/// <summary>Search: theo tên hành động (Corrective_Action_Detail.Title).</summary>
public sealed record ListCorrectiveActionsQuery(PageRequest Page, CorrectiveActionStatus? Status, Guid? RiskId, Guid? IncidentId, bool Mine, bool Overdue,
    string? Search = null)
    : IQuery<PagedResult<CorrectiveActionSummary>>;

[RequirePermission(RiskPermissions.ActionRead)]
public sealed record GetCorrectiveActionQuery(Guid Id) : IQuery<CorrectiveActionDetailViewDto>;

[RequirePermission(RiskPermissions.ActionManage)]
public sealed record CreateCorrectiveActionCommand(Guid? RiskId, Guid? IncidentId, Guid? ProjectTaskId, Guid OwnerUserId, DateOnly DueDate, string Title,
    string Description, decimal? EstimatedCost, string? CurrencyCode) : ICommand<CorrectiveActionDetailViewDto>;

[RequirePermission(RiskPermissions.ActionManage)]
public sealed record UpdateCorrectiveActionCommand(Guid Id, byte[] RowVersion, Guid? ProjectTaskId, Guid OwnerUserId, DateOnly DueDate, string Title,
    string Description, decimal? EstimatedCost, string? CurrencyCode) : ICommand<CorrectiveActionDetailViewDto>;

/// <summary>Hành động của sự cố không gắn rủi ro: trình SYS riêng (202). Hành động gắn rủi ro duyệt cùng quyết định xử lý của rủi ro.</summary>
[RequirePermission(RiskPermissions.ActionSubmit)]
public sealed record SubmitCorrectiveActionCommand(Guid Id) : ICommand<WorkflowInstanceDto>;

[RequirePermission(RiskPermissions.ActionRead)]
public sealed record StartCorrectiveActionCommand(Guid Id, byte[] RowVersion) : ICommand<CorrectiveActionDetailViewDto>;

/// <summary>FR-RSK-006: chủ trì báo hoàn thành kèm bằng chứng (văn bản DOC liên kết nguồn Corrective_Action).</summary>
[RequirePermission(RiskPermissions.ActionRead)]
public sealed record CompleteCorrectiveActionCommand(Guid Id, byte[] RowVersion, string Note, decimal? ActualCost, string? CurrencyCode)
    : ICommand<CorrectiveActionDetailViewDto>;

/// <summary>FR-RSK-006, BR-RSK-01: kiểm tra hiệu quả – người có quyền, khác chủ trì.</summary>
[RequirePermission(RiskPermissions.ActionVerify)]
public sealed record VerifyCorrectiveActionCommand(Guid Id, byte[] RowVersion, bool Effective, string Result, DateOnly? NewDueDate)
    : ICommand<CorrectiveActionDetailViewDto>;

[RequirePermission(RiskPermissions.ActionManage)]
public sealed record RescheduleCorrectiveActionCommand(Guid Id, byte[] RowVersion, DateOnly DueDate, string Reason) : ICommand<CorrectiveActionDetailViewDto>;

[RequirePermission(RiskPermissions.ActionManage)]
public sealed record CancelCorrectiveActionCommand(Guid Id, byte[] RowVersion, string Reason) : ICommand<CorrectiveActionDetailViewDto>;

internal sealed class CreateActionValidator : AbstractValidator<CreateCorrectiveActionCommand>
{
    public CreateActionValidator()
    {
        RuleFor(x => x.OwnerUserId).RequiredId();
        RuleFor(x => x.Title).RequiredText(300);
        RuleFor(x => x.Description).Must(d => !string.IsNullOrWhiteSpace(d)).WithMessage(_ => Texts.T("Nhập nội dung biện pháp."));
    }
}

internal sealed class UpdateActionValidator : AbstractValidator<UpdateCorrectiveActionCommand>
{
    public UpdateActionValidator()
    {
        RuleFor(x => x.OwnerUserId).RequiredId();
        RuleFor(x => x.Title).RequiredText(300);
        RuleFor(x => x.Description).Must(d => !string.IsNullOrWhiteSpace(d)).WithMessage(_ => Texts.T("Nhập nội dung biện pháp."));
    }
}

internal sealed class CompleteActionValidator : AbstractValidator<CompleteCorrectiveActionCommand>
{
    public CompleteActionValidator() => RuleFor(x => x.Note).RequiredText(2000);
}

internal sealed class VerifyActionValidator : AbstractValidator<VerifyCorrectiveActionCommand>
{
    public VerifyActionValidator() => RuleFor(x => x.Result).Must(r => !string.IsNullOrWhiteSpace(r)).WithMessage(_ => Texts.T("Ghi kết quả kiểm tra hiệu quả."));
}

internal sealed class RescheduleActionValidator : AbstractValidator<RescheduleCorrectiveActionCommand>
{
    public RescheduleActionValidator() => RuleFor(x => x.Reason).RequiredText(1000);
}

internal sealed class CancelActionValidator : AbstractValidator<CancelCorrectiveActionCommand>
{
    public CancelActionValidator() => RuleFor(x => x.Reason).RequiredText(1000);
}

/// <summary>Bản rút gọn hành động kèm tên (bảng chi tiết) và cờ quá hạn.</summary>
internal static class ActionSummaries
{
    public static async Task<List<CorrectiveActionSummary>> ForAsync(IRisksDbContext db, IQueryable<CorrectiveAction> actions, DateOnly today,
        CancellationToken cancellationToken)
    {
        var rows = await (from a in actions.AsNoTracking()
                          join d in db.CorrectiveActionDetails.AsNoTracking() on a.Id equals d.CorrectiveActionId into details
                          from d in details.DefaultIfEmpty()
                          orderby a.DueDate, a.CreatedAt
                          select new { Action = a, Title = d == null ? "" : d.Title }).ToListAsync(cancellationToken);
        return rows.Select(r => Summary(r.Action, r.Title, today)).ToList();
    }

    public static CorrectiveActionSummary Summary(CorrectiveAction a, string title, DateOnly today) =>
        new(a.Id, title, a.Status.ToString(), a.DueDate, a.OwnerUserId, a.IsOverdue(today), a.RiskId, a.IncidentId, a.ProjectTaskId);
}

internal sealed class ActionHandlers(
    IRisksDbContext db,
    RiskAccess access,
    IProjectModuleApi projects,
    IDocumentsModuleApi documents,
    IWorkflowModuleApi workflow) :
    IQueryHandler<ListCorrectiveActionsQuery, PagedResult<CorrectiveActionSummary>>,
    IQueryHandler<GetCorrectiveActionQuery, CorrectiveActionDetailViewDto>,
    ICommandHandler<CreateCorrectiveActionCommand, CorrectiveActionDetailViewDto>,
    ICommandHandler<UpdateCorrectiveActionCommand, CorrectiveActionDetailViewDto>,
    ICommandHandler<SubmitCorrectiveActionCommand, WorkflowInstanceDto>,
    ICommandHandler<StartCorrectiveActionCommand, CorrectiveActionDetailViewDto>,
    ICommandHandler<CompleteCorrectiveActionCommand, CorrectiveActionDetailViewDto>,
    ICommandHandler<VerifyCorrectiveActionCommand, CorrectiveActionDetailViewDto>,
    ICommandHandler<RescheduleCorrectiveActionCommand, CorrectiveActionDetailViewDto>,
    ICommandHandler<CancelCorrectiveActionCommand, CorrectiveActionDetailViewDto>
{
    public async Task<Result<PagedResult<CorrectiveActionSummary>>> Handle(ListCorrectiveActionsQuery query, CancellationToken cancellationToken)
    {
        var today = access.Today;
        var me = access.Me;
        var visible = (await access.ActionsAsync(db, RiskPermissions.ActionRead, cancellationToken))
            .WhereIf(query.Status is not null, a => a.Status == query.Status)
            .WhereIf(query.RiskId is not null, a => a.RiskId == query.RiskId)
            .WhereIf(query.IncidentId is not null, a => a.IncidentId == query.IncidentId)
            .WhereIf(query.Mine, a => a.OwnerUserId == me)
            .WhereIf(query.Overdue, a => (a.Status == CorrectiveActionStatus.Open || a.Status == CorrectiveActionStatus.In_Progress) && a.DueDate < today)
            .WhereIf(!string.IsNullOrWhiteSpace(query.Search),
                a => db.CorrectiveActionDetails.Any(d => d.CorrectiveActionId == a.Id && d.Title.Contains(query.Search!.Trim())));
        var columns = new SortMap<CorrectiveAction>().Add("status", a => a.Status).Add("dueDate", a => a.DueDate).Add("createdAt", a => a.CreatedAt);
        var filtered = visible.ApplyFilters(query.Page.Filters, columns);
        if (filtered.IsFailure) return filtered.Error;
        visible = filtered.Value;
        var page = query.Page;
        var total = await visible.CountAsync(cancellationToken);
        var items = await ActionSummaries.ForAsync(db, visible.OrderBy(a => a.DueDate).ThenBy(a => a.CreatedAt)
            .Skip(page.Skip).Take(page.PageSize), today, cancellationToken);
        return new PagedResult<CorrectiveActionSummary>(items, page.PageNumber, page.PageSize, total) { Fields = columns.Describe() };
    }

    public async Task<Result<CorrectiveActionDetailViewDto>> Handle(GetCorrectiveActionQuery query, CancellationToken cancellationToken)
    {
        var action = await access.FindActionAsync(db, RiskPermissions.ActionRead, query.Id, false, cancellationToken);
        return action is null ? CommonErrors.NotFound(nameof(CorrectiveAction)) : await DetailAsync(action, cancellationToken);
    }

    public async Task<Result<CorrectiveActionDetailViewDto>> Handle(CreateCorrectiveActionCommand command, CancellationToken cancellationToken)
    {
        if (command.RiskId is null && command.IncidentId is null) return RiskErrors.ActionSourceRequired;
        // Nguồn phải nằm trong phạm vi xem của người lập.
        if (command.RiskId is { } riskId)
        {
            var risk = await access.FindRiskAsync(db, RiskPermissions.RiskRead, riskId, false, cancellationToken);
            if (risk is null) return CommonErrors.ReferenceNotFound(nameof(Risk), "riskId");
            if (risk.IsClosed) return RiskErrors.RiskLocked;
        }
        if (command.IncidentId is { } incidentId)
        {
            var incident = await access.FindIncidentAsync(db, RiskPermissions.IncidentRead, incidentId, false, cancellationToken);
            if (incident is null) return CommonErrors.ReferenceNotFound(nameof(Incident), "incidentId");
            if (incident.Status == IncidentStatus.Cancelled) return RiskErrors.WrongStatus;
        }
        var plan = await CheckPlanAsync(command.ProjectTaskId, command.OwnerUserId, command.DueDate, cancellationToken);
        if (plan.IsFailure) return plan.Error;
        var action = CorrectiveAction.Create(access.CompanyId, command.RiskId, command.IncidentId, command.ProjectTaskId, command.OwnerUserId,
            command.DueDate);
        db.CorrectiveActions.Add(action);
        db.CorrectiveActionDetails.Add(CorrectiveActionDetail.Create(action.CompanyId, action.Id, command.Title, command.Description, command.EstimatedCost,
            command.CurrencyCode));
        await db.SaveChangesAsync(cancellationToken);
        return await DetailAsync(action, cancellationToken);
    }

    public async Task<Result<CorrectiveActionDetailViewDto>> Handle(UpdateCorrectiveActionCommand command, CancellationToken cancellationToken)
    {
        var loaded = await LoadAsync(command.Id, command.RowVersion, RiskPermissions.ActionManage, cancellationToken);
        if (loaded.IsFailure) return loaded.Error;
        var action = loaded.Value;
        if (!action.IsDraft) return RiskErrors.ActionNotDraft;
        var plan = await CheckPlanAsync(command.ProjectTaskId, command.OwnerUserId, command.DueDate, cancellationToken);
        if (plan.IsFailure) return plan.Error;
        action.Plan(command.ProjectTaskId, command.OwnerUserId, command.DueDate);
        var detail = await db.CorrectiveActionDetails.FirstAsync(d => d.CorrectiveActionId == action.Id, cancellationToken);
        detail.Set(command.Title, command.Description, command.EstimatedCost, command.CurrencyCode);
        db.LockForUpdate(action);
        await db.SaveChangesAsync(cancellationToken);
        return await DetailAsync(action, cancellationToken);
    }

    public async Task<Result<WorkflowInstanceDto>> Handle(SubmitCorrectiveActionCommand command, CancellationToken cancellationToken)
    {
        var action = await access.FindActionAsync(db, RiskPermissions.ActionSubmit, command.Id, true, cancellationToken);
        if (action is null) return CommonErrors.NotFound(nameof(CorrectiveAction));
        if (action.RiskId is not null) return RiskErrors.ActionViaRiskDecision;
        if (!action.IsDraft) return RiskErrors.ActionNotDraft;
        action.Submit();
        await db.SaveChangesAsync(cancellationToken);
        Result<WorkflowInstanceDto> submitted;
        try
        {
            submitted = await workflow.SubmitAsync(CorrectiveActionWorkflow.Type, action.Id, cancellationToken);
        }
        catch
        {
            await RevertAsync(action);
            throw;
        }
        if (submitted.IsFailure) await RevertAsync(action);
        return submitted;
    }

    public async Task<Result<CorrectiveActionDetailViewDto>> Handle(StartCorrectiveActionCommand command, CancellationToken cancellationToken)
    {
        var loaded = await OwnedAsync(command.Id, command.RowVersion, cancellationToken);
        if (loaded.IsFailure) return loaded.Error;
        var action = loaded.Value;
        if (action.Status != CorrectiveActionStatus.Open) return RiskErrors.WrongStatus;
        action.Start();
        await db.SaveChangesAsync(cancellationToken);
        return await DetailAsync(action, cancellationToken);
    }

    public async Task<Result<CorrectiveActionDetailViewDto>> Handle(CompleteCorrectiveActionCommand command, CancellationToken cancellationToken)
    {
        var loaded = await OwnedAsync(command.Id, command.RowVersion, cancellationToken);
        if (loaded.IsFailure) return loaded.Error;
        var action = loaded.Value;
        if (action.Status is not (CorrectiveActionStatus.Open or CorrectiveActionStatus.In_Progress)) return RiskErrors.WrongStatus;
        // BR-RSK-01, FR-RSK-006: không chỉ đánh dấu xong – cần bằng chứng.
        if ((await documents.GetLinkedDocumentsAsync(RiskSources.CorrectiveAction, action.Id, access.Today, cancellationToken)).Count == 0)
            return RiskErrors.EvidenceRequired;
        var detail = await db.CorrectiveActionDetails.FirstAsync(d => d.CorrectiveActionId == action.Id, cancellationToken);
        detail.Completed(command.Note, command.ActualCost, command.CurrencyCode);
        action.Complete();
        await db.SaveChangesAsync(cancellationToken);
        return await DetailAsync(action, cancellationToken);
    }

    public async Task<Result<CorrectiveActionDetailViewDto>> Handle(VerifyCorrectiveActionCommand command, CancellationToken cancellationToken)
    {
        var loaded = await LoadAsync(command.Id, command.RowVersion, RiskPermissions.ActionVerify, cancellationToken);
        if (loaded.IsFailure) return loaded.Error;
        var action = loaded.Value;
        if (action.OwnerUserId == access.Me) return RiskErrors.SelfVerify;
        if (!command.Effective && command.NewDueDate is { } due && due < access.Today) return RiskErrors.DueInPast;
        action.Verify(command.Effective, command.Result, command.NewDueDate);
        db.RecordAccess(RiskSources.CorrectiveAction, action.Id, "Verify_Effectiveness", new { effective = command.Effective, result = command.Result.Trim(),
            newDueDate = command.NewDueDate });
        await db.SaveChangesAsync(cancellationToken);
        return await DetailAsync(action, cancellationToken);
    }

    public async Task<Result<CorrectiveActionDetailViewDto>> Handle(RescheduleCorrectiveActionCommand command, CancellationToken cancellationToken)
    {
        var loaded = await LoadAsync(command.Id, command.RowVersion, RiskPermissions.ActionManage, cancellationToken);
        if (loaded.IsFailure) return loaded.Error;
        var action = loaded.Value;
        if (command.DueDate < access.Today) return RiskErrors.DueInPast;
        var before = action.DueDate;
        action.Reschedule(command.DueDate);
        db.RecordAccess(RiskSources.CorrectiveAction, action.Id, "Reschedule", new { from = before, to = command.DueDate, reason = command.Reason.Trim() });
        await db.SaveChangesAsync(cancellationToken);
        return await DetailAsync(action, cancellationToken);
    }

    public async Task<Result<CorrectiveActionDetailViewDto>> Handle(CancelCorrectiveActionCommand command, CancellationToken cancellationToken)
    {
        var loaded = await LoadAsync(command.Id, command.RowVersion, RiskPermissions.ActionManage, cancellationToken);
        if (loaded.IsFailure) return loaded.Error;
        var action = loaded.Value;
        if (action.Status is not (CorrectiveActionStatus.Draft or CorrectiveActionStatus.Open or CorrectiveActionStatus.In_Progress))
            return RiskErrors.WrongStatus;
        action.Cancel();
        db.RecordAccess(RiskSources.CorrectiveAction, action.Id, "Cancel", new { reason = command.Reason.Trim() });
        await db.SaveChangesAsync(cancellationToken);
        return await DetailAsync(action, cancellationToken);
    }

    /// <summary>Chủ trì đang hoạt động; hạn từ hôm nay; công việc dự án tồn tại, dự án đang thực hiện, công việc chưa đóng (PRJ qua Contracts).</summary>
    private async Task<Result> CheckPlanAsync(Guid? projectTaskId, Guid ownerUserId, DateOnly dueDate, CancellationToken cancellationToken)
    {
        if (dueDate < access.Today) return RiskErrors.DueInPast;
        if (!await access.IsActiveUserAsync(ownerUserId, cancellationToken)) return RiskErrors.UserNotActive;
        if (projectTaskId is { } taskId)
        {
            var task = await projects.GetTaskAsync(taskId, cancellationToken);
            if (task is null) return CommonErrors.ReferenceNotFound("Project_Task", "projectTaskId");
            if (task.Project is not { IsActive: true } || !task.IsOpen) return RiskErrors.ProjectNotActive;
        }
        return Result.Success();
    }

    private async Task<Result<CorrectiveAction>> LoadAsync(Guid id, byte[] rowVersion, string permission, CancellationToken cancellationToken)
    {
        var action = await access.FindActionAsync(db, permission, id, true, cancellationToken);
        if (action is null) return CommonErrors.NotFound(nameof(CorrectiveAction));
        var version = db.CheckAndTrackVersion(action, rowVersion);
        return version.IsFailure ? version.Error : action;
    }

    private async Task<Result<CorrectiveAction>> OwnedAsync(Guid id, byte[] rowVersion, CancellationToken cancellationToken)
    {
        var loaded = await LoadAsync(id, rowVersion, RiskPermissions.ActionRead, cancellationToken);
        if (loaded.IsFailure) return loaded.Error;
        return loaded.Value.OwnerUserId == access.Me ? loaded.Value : RiskErrors.NotActionOwner;
    }

    private async Task RevertAsync(CorrectiveAction action)
    {
        action.ReturnToDraft();
        await db.SaveChangesAsync(CancellationToken.None);
    }

    private async Task<CorrectiveActionDetailViewDto> DetailAsync(CorrectiveAction action, CancellationToken cancellationToken)
    {
        var detail = await db.CorrectiveActionDetails.AsNoTracking().FirstAsync(d => d.CorrectiveActionId == action.Id, cancellationToken);
        return new CorrectiveActionDetailViewDto(action.ToDto(), detail.ToDto(), action.IsOverdue(access.Today));
    }
}

/// <summary>
/// Hành động của sự cố không gắn rủi ro là hồ sơ nguồn quy trình duyệt (Resource_Type = "Corrective_Action" – chốt 2026-11-12): duyệt → Open;
/// từ chối/trả/hủy → Draft. Phiên bản = mã băm kế hoạch; người lập = người lập hành động.
/// </summary>
internal sealed class CorrectiveActionWorkflow(IRisksDbContext db, ILogger<CorrectiveActionWorkflow> logger) : IWorkflowResourceProvider, IWorkflowOutcomeHandler
{
    public const string Type = RiskSources.CorrectiveAction;

    public string ResourceType => Type;

    private async Task<string> VersionAsync(CorrectiveAction action, CancellationToken cancellationToken)
    {
        var d = await db.CorrectiveActionDetails.AsNoTracking().FirstAsync(x => x.CorrectiveActionId == action.Id, cancellationToken);
        var text = string.Join("|", action.Id, action.IncidentId, action.OwnerUserId, action.DueDate.ToString("yyyy-MM-dd"), action.ProjectTaskId, d.Title,
            d.Description, d.EstimatedCost, d.CurrencyCode);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
    }

    public async Task<Result<WorkflowResourceSnapshot>> GetSnapshotAsync(Guid resourceId, CancellationToken cancellationToken = default)
    {
        var action = await db.CorrectiveActions.AsNoTracking().FirstOrDefaultAsync(a => a.Id == resourceId, cancellationToken);
        if (action is null) return CommonErrors.NotFound(nameof(CorrectiveAction));
        if (action.Status != CorrectiveActionStatus.Pending_Approval || action.RiskId is not null) return RiskErrors.WrongStatus;
        var cost = await db.CorrectiveActionDetails.AsNoTracking().Where(d => d.CorrectiveActionId == action.Id).Select(d => d.EstimatedCost)
            .FirstOrDefaultAsync(cancellationToken);
        return new WorkflowResourceSnapshot(await VersionAsync(action, cancellationToken), action.CreatedByUserId, cost);
    }

    public async Task ApplyAsync(WorkflowCompletion completion, CancellationToken cancellationToken = default)
    {
        var action = await db.CorrectiveActions.FirstOrDefaultAsync(a => a.Id == completion.ResourceId, cancellationToken);
        if (action is null || action.Status != CorrectiveActionStatus.Pending_Approval) return; // đã xử lý
        if (completion.Outcome == WorkflowOutcome.Approved && await VersionAsync(action, cancellationToken) == completion.ResourceVersion) action.Approve();
        else
        {
            if (completion.Outcome == WorkflowOutcome.Approved)
                logger.LogWarning("Hành động {ActionId} đổi sau khi trình (quy trình {InstanceId}): không áp.", action.Id, completion.InstanceId);
            action.ReturnToDraft();
        }
        await db.SaveChangesAsync(cancellationToken);
    }
}
