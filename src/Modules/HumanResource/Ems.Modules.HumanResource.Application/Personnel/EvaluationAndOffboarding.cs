using System.Security.Cryptography;
using System.Text;
using Ems.BuildingBlocks.Application.Errors;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Persistence;
using Ems.BuildingBlocks.Application.Security;
using Ems.BuildingBlocks.Application.Validation;
using Ems.BuildingBlocks.Application.Workflow;
using Ems.Modules.Asset.Contracts;
using Ems.Modules.Finance.Contracts;
using Ems.Modules.HumanResource.Contracts;
using Ems.Modules.HumanResource.Domain;
using Ems.Modules.Platform.Contracts;
using Ems.SharedKernel.Results;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Ems.Modules.HumanResource.Application.Personnel;

// FR-HR-005 (UAT-021), FR-HR-007 (UAT-023), SQ02, AC01 – chốt 2026-11-12.

[RequirePermission(HumanResourcePermissions.Evaluation.Read)]
public sealed record ListEvaluationsQuery(Guid? EmployeeId, bool Mine) : IQuery<IReadOnlyList<EmployeeEvaluationViewDto>>;

[RequirePermission(HumanResourcePermissions.Evaluation.Read)]
public sealed record GetEvaluationQuery(Guid Id) : IQuery<EmployeeEvaluationViewDto>;

/// <summary>Mở kỳ đánh giá và giao người đánh giá.</summary>
[RequirePermission(HumanResourcePermissions.Evaluation.Manage)]
public sealed record OpenEvaluationCommand(Guid EmployeeId, string Period, Guid EvaluatorEmployeeId) : ICommand<EmployeeEvaluationViewDto>;

/// <summary>Chỉ người được giao đánh giá ghi mục tiêu và kết quả.</summary>
[RequirePermission(HumanResourcePermissions.Evaluation.Read)]
public sealed record RecordEvaluationCommand(Guid Id, byte[] RowVersion, string Goals, string Result) : ICommand<EmployeeEvaluationViewDto>;

[RequirePermission(HumanResourcePermissions.Evaluation.Read)]
public sealed record SubmitEvaluationCommand(Guid Id) : ICommand<WorkflowInstanceDto>;

[RequirePermission(HumanResourcePermissions.Evaluation.Manage)]
public sealed record CancelEvaluationCommand(Guid Id, byte[] RowVersion, string Reason) : ICommand<EmployeeEvaluationViewDto>;

internal sealed class OpenEvaluationValidator : AbstractValidator<OpenEvaluationCommand>
{
    public OpenEvaluationValidator()
    {
        RuleFor(x => x.EmployeeId).RequiredId();
        RuleFor(x => x.Period).RequiredText(50);
        RuleFor(x => x.EvaluatorEmployeeId).RequiredId();
    }
}

internal sealed class CancelEvaluationValidator : AbstractValidator<CancelEvaluationCommand>
{
    public CancelEvaluationValidator() => RuleFor(x => x.Reason).RequiredText(1000);
}

internal sealed class EvaluationHandlers(IHumanResourceDbContext db, PersonnelAccess access, PeopleDirectory people, IWorkflowModuleApi workflow) :
    IQueryHandler<ListEvaluationsQuery, IReadOnlyList<EmployeeEvaluationViewDto>>,
    IQueryHandler<GetEvaluationQuery, EmployeeEvaluationViewDto>,
    ICommandHandler<OpenEvaluationCommand, EmployeeEvaluationViewDto>,
    ICommandHandler<RecordEvaluationCommand, EmployeeEvaluationViewDto>,
    ICommandHandler<SubmitEvaluationCommand, WorkflowInstanceDto>,
    ICommandHandler<CancelEvaluationCommand, EmployeeEvaluationViewDto>
{
    private async Task<IReadOnlyList<EmployeeEvaluationViewDto>> ViewsAsync(IReadOnlyList<EmployeeEvaluation> items, CancellationToken cancellationToken)
    {
        var names = await people.NamesAsync(items.Select(e => e.EvaluatorUserId), cancellationToken);
        return items.Select(e => new EmployeeEvaluationViewDto(e.ToDto(), e.Content?.Goals, e.Content?.Result, names.GetValueOrDefault(e.EvaluatorUserId)))
            .ToList();
    }

    private async Task<EmployeeEvaluationViewDto> ViewAsync(EmployeeEvaluation e, CancellationToken cancellationToken) =>
        (await ViewsAsync([e], cancellationToken))[0];

    /// <summary>Người đánh giá luôn thấy việc được giao; người khác theo phạm vi nhân viên.</summary>
    private async Task<IQueryable<EmployeeEvaluation>> VisibleAsync(string permission, CancellationToken cancellationToken)
    {
        var employees = await access.EmployeeIdsAsync(permission, cancellationToken);
        var me = access.Me;
        return db.EmployeeEvaluations.Where(e => e.EvaluatorUserId == me || employees.Contains(e.EmployeeId));
    }

    public async Task<Result<IReadOnlyList<EmployeeEvaluationViewDto>>> Handle(ListEvaluationsQuery query, CancellationToken cancellationToken)
    {
        var me = access.Me;
        var items = await (await VisibleAsync(HumanResourcePermissions.Evaluation.Read, cancellationToken)).AsNoTracking()
            .Where(e => query.EmployeeId == null || e.EmployeeId == query.EmployeeId)
            .Where(e => !query.Mine || e.EvaluatorUserId == me)
            .OrderBy(e => e.Period).ThenBy(e => e.CreatedAt).ToListAsync(cancellationToken);
        return Result.Success(await ViewsAsync(items, cancellationToken));
    }

    public async Task<Result<EmployeeEvaluationViewDto>> Handle(GetEvaluationQuery query, CancellationToken cancellationToken)
    {
        var item = await (await VisibleAsync(HumanResourcePermissions.Evaluation.Read, cancellationToken)).AsNoTracking()
            .FirstOrDefaultAsync(e => e.Id == query.Id, cancellationToken);
        return item is null ? CommonErrors.NotFound(nameof(EmployeeEvaluation)) : await ViewAsync(item, cancellationToken);
    }

    public async Task<Result<EmployeeEvaluationViewDto>> Handle(OpenEvaluationCommand command, CancellationToken cancellationToken)
    {
        if (!await access.CanSeeEmployeeAsync(HumanResourcePermissions.Evaluation.Manage, command.EmployeeId, cancellationToken))
            return CommonErrors.ReferenceNotFound(nameof(Employee), "employeeId");
        if (command.EvaluatorEmployeeId == command.EmployeeId) return PersonnelErrors.EvaluatorIsEmployee;
        var evaluator = await people.UserOfAsync(command.EvaluatorEmployeeId, "evaluatorEmployeeId", cancellationToken);
        if (evaluator.IsFailure) return evaluator.Error;
        var period = command.Period.Trim();
        if (await db.EmployeeEvaluations.AnyAsync(e => e.EmployeeId == command.EmployeeId && e.Period == period
                                                       && e.Status != EmployeeEvaluationStatus.Cancelled, cancellationToken))
            return PersonnelErrors.EvaluationDuplicate;
        var evaluation = EmployeeEvaluation.Create(access.CompanyId, command.EmployeeId, period, evaluator.Value);
        db.EmployeeEvaluations.Add(evaluation);
        await db.SaveChangesAsync(cancellationToken);
        return await ViewAsync(evaluation, cancellationToken);
    }

    public async Task<Result<EmployeeEvaluationViewDto>> Handle(RecordEvaluationCommand command, CancellationToken cancellationToken)
    {
        var loaded = await LoadAsync(command.Id, command.RowVersion, cancellationToken);
        if (loaded.IsFailure) return loaded.Error;
        var evaluation = loaded.Value;
        if (evaluation.EvaluatorUserId != access.Me) return PersonnelErrors.NotEvaluator; // FR-HR-005
        if (evaluation.Status != EmployeeEvaluationStatus.Assigned) return PersonnelErrors.EvaluationLocked;
        evaluation.Record(new EvaluationContent(command.Goals?.Trim() ?? "", command.Result?.Trim() ?? ""));
        await db.SaveChangesAsync(cancellationToken);
        return await ViewAsync(evaluation, cancellationToken);
    }

    public async Task<Result<WorkflowInstanceDto>> Handle(SubmitEvaluationCommand command, CancellationToken cancellationToken)
    {
        var evaluation = await (await VisibleAsync(HumanResourcePermissions.Evaluation.Read, cancellationToken))
            .FirstOrDefaultAsync(e => e.Id == command.Id, cancellationToken);
        if (evaluation is null) return CommonErrors.NotFound(nameof(EmployeeEvaluation));
        if (evaluation.EvaluatorUserId != access.Me) return PersonnelErrors.NotEvaluator;
        if (evaluation.Status != EmployeeEvaluationStatus.Assigned) return PersonnelErrors.EvaluationLocked;
        evaluation.Submit();
        await db.SaveChangesAsync(cancellationToken);
        Result<WorkflowInstanceDto> submitted;
        try
        {
            submitted = await workflow.SubmitAsync(EvaluationWorkflow.Type, evaluation.Id, cancellationToken);
        }
        catch
        {
            evaluation.ReturnToEvaluator();
            await db.SaveChangesAsync(CancellationToken.None);
            throw;
        }
        if (submitted.IsFailure)
        {
            evaluation.ReturnToEvaluator();
            await db.SaveChangesAsync(CancellationToken.None);
        }
        return submitted;
    }

    public async Task<Result<EmployeeEvaluationViewDto>> Handle(CancelEvaluationCommand command, CancellationToken cancellationToken)
    {
        var employees = await access.EmployeeIdsAsync(HumanResourcePermissions.Evaluation.Manage, cancellationToken);
        var evaluation = await db.EmployeeEvaluations.FirstOrDefaultAsync(e => e.Id == command.Id && employees.Contains(e.EmployeeId), cancellationToken);
        if (evaluation is null) return CommonErrors.NotFound(nameof(EmployeeEvaluation));
        var version = db.CheckAndTrackVersion(evaluation, command.RowVersion);
        if (version.IsFailure) return version.Error;
        if (evaluation.Status != EmployeeEvaluationStatus.Assigned) return PersonnelErrors.EvaluationLocked;
        evaluation.Cancel();
        db.RecordAccess(EvaluationWorkflow.Type, evaluation.Id, "Cancel", new { reason = command.Reason.Trim() });
        await db.SaveChangesAsync(cancellationToken);
        return await ViewAsync(evaluation, cancellationToken);
    }

    private async Task<Result<EmployeeEvaluation>> LoadAsync(Guid id, byte[] rowVersion, CancellationToken cancellationToken)
    {
        var evaluation = await (await VisibleAsync(HumanResourcePermissions.Evaluation.Read, cancellationToken))
            .FirstOrDefaultAsync(e => e.Id == id, cancellationToken);
        if (evaluation is null) return CommonErrors.NotFound(nameof(EmployeeEvaluation));
        var version = db.CheckAndTrackVersion(evaluation, rowVersion);
        return version.IsFailure ? version.Error : evaluation;
    }
}

/// <summary>Đánh giá là hồ sơ nguồn SYS (Resource_Type "Employee_Evaluation"): duyệt → Approved (khóa); khác → trả người đánh giá. Người lập = người đánh giá.</summary>
internal sealed class EvaluationWorkflow(IHumanResourceDbContext db, ILogger<EvaluationWorkflow> logger) : IWorkflowResourceProvider, IWorkflowOutcomeHandler
{
    public const string Type = "Employee_Evaluation";

    public string ResourceType => Type;

    private static string VersionOf(EmployeeEvaluation e) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join("|", e.Id, e.EmployeeId, e.Period, e.EvaluatorUserId, e.Result))));

    public async Task<Result<WorkflowResourceSnapshot>> GetSnapshotAsync(Guid resourceId, CancellationToken cancellationToken = default)
    {
        var evaluation = await db.EmployeeEvaluations.AsNoTracking().FirstOrDefaultAsync(e => e.Id == resourceId, cancellationToken);
        if (evaluation is null) return CommonErrors.NotFound(nameof(EmployeeEvaluation));
        if (evaluation.Status != EmployeeEvaluationStatus.Pending_Approval) return PersonnelErrors.EvaluationLocked;
        return new WorkflowResourceSnapshot(VersionOf(evaluation), evaluation.EvaluatorUserId, null);
    }

    public async Task ApplyAsync(WorkflowCompletion completion, CancellationToken cancellationToken = default)
    {
        var evaluation = await db.EmployeeEvaluations.FirstOrDefaultAsync(e => e.Id == completion.ResourceId, cancellationToken);
        if (evaluation is null || evaluation.Status != EmployeeEvaluationStatus.Pending_Approval) return;
        if (completion.Outcome == WorkflowOutcome.Approved && VersionOf(evaluation) == completion.ResourceVersion) evaluation.Approve();
        else
        {
            if (completion.Outcome == WorkflowOutcome.Approved)
                logger.LogWarning("Đánh giá {EvaluationId} đổi sau khi trình (quy trình {InstanceId}).", evaluation.Id, completion.InstanceId);
            evaluation.ReturnToEvaluator();
        }
        await db.SaveChangesAsync(cancellationToken);
    }
}

// ---- Bàn giao nghỉ việc (FR-HR-007) ----

[RequirePermission(HumanResourcePermissions.Offboarding.Read)]
public sealed record GetOffboardingQuery(Guid EmployeeId) : IQuery<OffboardingViewDto>;

[RequirePermission(HumanResourcePermissions.Offboarding.Manage)]
public sealed record CreateOffboardingTaskCommand(Guid EmployeeId, string Type, Guid OwnerEmployeeId, DateOnly? DueDate) : ICommand<OffboardingTaskDto>;

/// <summary>Người phụ trách (hoặc nhân sự có quyền quản lý) đánh dấu xong kèm văn bản bằng chứng.</summary>
[RequirePermission(HumanResourcePermissions.Offboarding.Read)]
public sealed record CompleteOffboardingTaskCommand(Guid Id, byte[] RowVersion, Guid EvidenceDocumentId) : ICommand<OffboardingTaskDto>;

[RequirePermission(HumanResourcePermissions.Offboarding.Manage)]
public sealed record WaiveOffboardingTaskCommand(Guid Id, byte[] RowVersion, string Reason) : ICommand<OffboardingTaskDto>;

/// <summary>C3: đóng hồ sơ bàn giao nghỉ việc (bước có ghi nhật ký, tự khóa tài khoản qua Outbox).</summary>
[RequirePermission(HumanResourcePermissions.Offboarding.Manage)]
public sealed record CloseOffboardingCommand(Guid EmployeeId, string? Note) : ICommand<OffboardingViewDto>;

internal sealed class CloseOffboardingValidator : AbstractValidator<CloseOffboardingCommand>
{
    public CloseOffboardingValidator()
    {
        RuleFor(x => x.EmployeeId).RequiredId();
        RuleFor(x => x.Note).MaximumLength(1000);
    }
}

internal sealed class CreateOffboardingTaskValidator : AbstractValidator<CreateOffboardingTaskCommand>
{
    public CreateOffboardingTaskValidator()
    {
        RuleFor(x => x.EmployeeId).RequiredId();
        RuleFor(x => x.Type).RequiredText(50);
        RuleFor(x => x.OwnerEmployeeId).RequiredId();
    }
}

internal sealed class WaiveOffboardingTaskValidator : AbstractValidator<WaiveOffboardingTaskCommand>
{
    public WaiveOffboardingTaskValidator() => RuleFor(x => x.Reason).RequiredText(1000);
}

internal sealed class OffboardingHandlers(IHumanResourceDbContext db, PersonnelAccess access, PeopleDirectory people, IOptions<PersonnelOptions> options,
    IAssetModuleApi assets, IFinanceModuleApi finance) :
    IQueryHandler<GetOffboardingQuery, OffboardingViewDto>,
    ICommandHandler<CreateOffboardingTaskCommand, OffboardingTaskDto>,
    ICommandHandler<CompleteOffboardingTaskCommand, OffboardingTaskDto>,
    ICommandHandler<WaiveOffboardingTaskCommand, OffboardingTaskDto>,
    ICommandHandler<CloseOffboardingCommand, OffboardingViewDto>
{
    public async Task<Result<OffboardingViewDto>> Handle(GetOffboardingQuery query, CancellationToken cancellationToken)
    {
        if (!await access.CanSeeEmployeeAsync(HumanResourcePermissions.Offboarding.Read, query.EmployeeId, cancellationToken))
            return CommonErrors.NotFound(nameof(Employee));
        var tasks = await db.OffboardingTasks.AsNoTracking().Where(t => t.EmployeeId == query.EmployeeId).OrderBy(t => t.DueDate).ThenBy(t => t.CreatedAt)
            .Select(OffboardingTaskMappings.Projection).ToListAsync(cancellationToken);
        // SQ02 "Danh sách còn thiếu": đọc trực tiếp từ phân hệ nguồn; không tự đánh dấu việc xong.
        var equipment = (await assets.GetHeldEquipmentAsync(query.EmployeeId, cancellationToken))
            .Select(e => new OutstandingEquipmentDto(e.EquipmentId, e.Code, e.Name, e.StartAt)).ToList();
        var advances = (await finance.GetEmployeeAdvanceBalancesAsync(query.EmployeeId, cancellationToken)).Where(b => b.Balance != 0)
            .Select(b => new OutstandingAdvanceDto(b.CurrencyCode, b.Balance)).ToList();
        var account = await access.UserOfEmployeeAsync(query.EmployeeId, cancellationToken) is not null;
        var open = tasks.Where(t => t.Status == nameof(OffboardingTaskStatus.Open)).ToList();
        var decision = await TerminationDecisionAsync(query.EmployeeId, cancellationToken);
        var closure = decision is null
            ? null
            : await db.OffboardingClosures.AsNoTracking().Where(c => c.EmployeeDecisionId == decision.Id).Select(OffboardingClosureMappings.Projection)
                .FirstOrDefaultAsync(cancellationToken);
        var canClose = decision is not null && closure is null && open.Count == 0 && equipment.Count == 0 && advances.Count == 0;
        return new OffboardingViewDto(query.EmployeeId, tasks, open, equipment, advances, account, tasks.Count > 0 && open.Count == 0, access.Now,
            await people.NamesAsync(tasks.Select(t => t.OwnerUserId), cancellationToken), closure, canClose);
    }

    /// <summary>
    /// C3 (chốt 2026-12-12, SQ02 "alt Đủ điều kiện đóng checklist → Đóng hồ sơ bàn giao / else Còn việc chưa xong → Giữ đầu việc và người phụ trách"):
    /// đóng hồ sơ của quyết định nghỉ việc đã duyệt gần nhất khi mọi việc đã xong/miễn, không còn thiết bị chưa thu (AST) và tạm ứng chưa quyết toán (FIN).
    /// Ghi Offboarding_Closure (Audit_Log) + sự kiện Outbox khóa tài khoản cùng một lần lưu.
    /// </summary>
    public async Task<Result<OffboardingViewDto>> Handle(CloseOffboardingCommand command, CancellationToken cancellationToken)
    {
        if (!await access.CanSeeEmployeeAsync(HumanResourcePermissions.Offboarding.Manage, command.EmployeeId, cancellationToken))
            return CommonErrors.NotFound(nameof(Employee));
        var decision = await TerminationDecisionAsync(command.EmployeeId, cancellationToken);
        if (decision is null) return HiringAndClosureErrors.ClosureNoDecision;
        if (await db.OffboardingClosures.AnyAsync(c => c.EmployeeDecisionId == decision.Id, cancellationToken))
            return HiringAndClosureErrors.ClosureAlreadyClosed;
        if (await db.OffboardingTasks.AnyAsync(t => t.EmployeeId == command.EmployeeId && t.Status == OffboardingTaskStatus.Open, cancellationToken))
            return HiringAndClosureErrors.ClosureOpenTasks;
        var equipment = await assets.GetHeldEquipmentAsync(command.EmployeeId, cancellationToken);
        if (equipment.Count > 0) return HiringAndClosureErrors.ClosureEquipmentHeld;
        var advances = await finance.GetEmployeeAdvanceBalancesAsync(command.EmployeeId, cancellationToken);
        if (advances.Any(b => b.Balance != 0)) return HiringAndClosureErrors.ClosureAdvanceOutstanding;

        var closure = OffboardingClosure.Close(access.CompanyId, command.EmployeeId, decision.Id, decision.Number, access.Now, command.Note);
        db.OffboardingClosures.Add(closure);
        db.RecordAccess("Offboarding_Closure", closure.Id, "Close",
            new { employeeId = command.EmployeeId, decision = decision.Number, note = closure.Note });
        await db.SaveChangesAsync(cancellationToken);
        return await Handle(new GetOffboardingQuery(command.EmployeeId), cancellationToken);
    }

    private async Task<EmployeeDecision?> TerminationDecisionAsync(Guid employeeId, CancellationToken cancellationToken)
    {
        var terminationTypes = options.Value.DecisionTypes.Where(t => t.Termination).Select(t => t.Code).ToList();
        return await db.EmployeeDecisions.AsNoTracking()
            .Where(d => d.EmployeeId == employeeId && d.Status == EmployeeDecisionStatus.Approved && terminationTypes.Contains(d.Type))
            .OrderByDescending(d => d.EffectiveDate).ThenByDescending(d => d.CreatedAt).FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<Result<OffboardingTaskDto>> Handle(CreateOffboardingTaskCommand command, CancellationToken cancellationToken)
    {
        if (!await access.CanSeeEmployeeAsync(HumanResourcePermissions.Offboarding.Manage, command.EmployeeId, cancellationToken))
            return CommonErrors.ReferenceNotFound(nameof(Employee), "employeeId");
        if (options.Value.OffboardingTasks.All(t => t.Type != command.Type.Trim())) return PersonnelErrors.TypeNotConfigured("type", command.Type);
        var owner = await people.UserOfAsync(command.OwnerEmployeeId, "ownerEmployeeId", cancellationToken);
        if (owner.IsFailure) return owner.Error;
        var task = OffboardingTask.Create(access.CompanyId, command.EmployeeId, owner.Value, command.Type.Trim(), command.DueDate);
        db.OffboardingTasks.Add(task);
        await db.SaveChangesAsync(cancellationToken);
        return task.ToDto();
    }

    public async Task<Result<OffboardingTaskDto>> Handle(CompleteOffboardingTaskCommand command, CancellationToken cancellationToken)
    {
        var loaded = await LoadAsync(command.Id, command.RowVersion, cancellationToken);
        if (loaded.IsFailure) return loaded.Error;
        var task = loaded.Value;
        if (!await access.DocumentExistsAsync(command.EvidenceDocumentId, cancellationToken)) return PersonnelErrors.EvidenceRequired;
        task.Complete(command.EvidenceDocumentId);
        await db.SaveChangesAsync(cancellationToken);
        return task.ToDto();
    }

    public async Task<Result<OffboardingTaskDto>> Handle(WaiveOffboardingTaskCommand command, CancellationToken cancellationToken)
    {
        var loaded = await LoadAsync(command.Id, command.RowVersion, cancellationToken, manageOnly: true);
        if (loaded.IsFailure) return loaded.Error;
        var task = loaded.Value;
        task.Waive();
        db.RecordAccess("Offboarding_Task", task.Id, "Waive", new { reason = command.Reason.Trim() });
        await db.SaveChangesAsync(cancellationToken);
        return task.ToDto();
    }

    private async Task<Result<OffboardingTask>> LoadAsync(Guid id, byte[] rowVersion, CancellationToken cancellationToken, bool manageOnly = false)
    {
        var task = await db.OffboardingTasks.FirstOrDefaultAsync(t => t.Id == id, cancellationToken);
        if (task is null) return CommonErrors.NotFound(nameof(OffboardingTask));
        var manager = await access.CanSeeEmployeeAsync(HumanResourcePermissions.Offboarding.Manage, task.EmployeeId, cancellationToken);
        if (!manager)
        {
            if (manageOnly || task.OwnerUserId != access.Me)
                return await access.CanSeeEmployeeAsync(HumanResourcePermissions.Offboarding.Read, task.EmployeeId, cancellationToken) || task.OwnerUserId == access.Me
                    ? PersonnelErrors.NotTaskOwner
                    : CommonErrors.NotFound(nameof(OffboardingTask));
        }
        var version = db.CheckAndTrackVersion(task, rowVersion);
        if (version.IsFailure) return version.Error;
        return task.IsOpen ? task : PersonnelErrors.TaskNotOpen;
    }
}
