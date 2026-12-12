using System.Security.Cryptography;
using System.Text;
using Ems.BuildingBlocks.Application.Errors;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Persistence;
using Ems.BuildingBlocks.Application.Security;
using Ems.BuildingBlocks.Application.Validation;
using Ems.BuildingBlocks.Application.Workflow;
using Ems.Modules.HumanResource.Contracts;
using Ems.Modules.HumanResource.Domain;
using Ems.Modules.Platform.Contracts;
using Ems.Modules.Security.Contracts;
using Ems.SharedKernel.Results;
using Ems.SharedKernel.Time;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Ems.Modules.HumanResource.Application.Personnel;

// FR-HR-002 (UAT-018), FR-HR-006 (UAT-022), SQ02, AC01 – chốt 2026-11-12.

[RequirePermission(HumanResourcePermissions.Decision.Read)]
public sealed record ListDecisionsQuery(Guid EmployeeId) : IQuery<IReadOnlyList<EmployeeDecisionViewDto>>;

[RequirePermission(HumanResourcePermissions.Decision.Read)]
public sealed record GetDecisionQuery(Guid Id) : IQuery<EmployeeDecisionViewDto>;

[RequirePermission(HumanResourcePermissions.Decision.Manage)]
public sealed record CreateDecisionCommand(Guid EmployeeId, string Type, string Number, DateOnly EffectiveDate, Guid? DocumentId)
    : ICommand<EmployeeDecisionViewDto>;

[RequirePermission(HumanResourcePermissions.Decision.Manage)]
public sealed record UpdateDecisionCommand(Guid Id, byte[] RowVersion, string Type, string Number, DateOnly EffectiveDate, Guid? DocumentId)
    : ICommand<EmployeeDecisionViewDto>;

[RequirePermission(HumanResourcePermissions.Decision.Submit)]
public sealed record SubmitDecisionCommand(Guid Id) : ICommand<WorkflowInstanceDto>;

[RequirePermission(HumanResourcePermissions.Decision.Manage)]
public sealed record CancelDecisionCommand(Guid Id, byte[] RowVersion, string Reason) : ICommand<EmployeeDecisionViewDto>;

internal sealed class CreateDecisionValidator : AbstractValidator<CreateDecisionCommand>
{
    public CreateDecisionValidator()
    {
        RuleFor(x => x.EmployeeId).RequiredId();
        RuleFor(x => x.Type).RequiredText(50);
        RuleFor(x => x.Number).RequiredText(80);
    }
}

internal sealed class UpdateDecisionValidator : AbstractValidator<UpdateDecisionCommand>
{
    public UpdateDecisionValidator()
    {
        RuleFor(x => x.Type).RequiredText(50);
        RuleFor(x => x.Number).RequiredText(80);
    }
}

internal sealed class CancelDecisionValidator : AbstractValidator<CancelDecisionCommand>
{
    public CancelDecisionValidator() => RuleFor(x => x.Reason).RequiredText(1000);
}

/// <summary>Phạm vi quyết định: theo nhân viên xem được; quyết định hạn chế (FR-HR-006) chỉ quyền riêng hoặc chính nhân viên đó.</summary>
internal sealed class DecisionReader(IHumanResourceDbContext db, PersonnelAccess access, IOptions<PersonnelOptions> options)
{
    public async Task<IQueryable<EmployeeDecision>> VisibleAsync(string permission, CancellationToken cancellationToken)
    {
        var employees = await access.EmployeeIdsAsync(permission, cancellationToken);
        var restrictedTypes = options.Value.DecisionTypes.Where(t => t.Restricted).Select(t => t.Code).ToList();
        var mine = await access.MyEmployeeAsync(cancellationToken);
        var restrictedAllowed = await access.HasAsync(HumanResourcePermissions.Decision.ReadRestricted, cancellationToken);
        var restrictedScope = restrictedAllowed ? await access.EmployeeIdsAsync(HumanResourcePermissions.Decision.ReadRestricted, cancellationToken) : null;
        var query = db.EmployeeDecisions.Where(d => employees.Contains(d.EmployeeId));
        return restrictedScope is null
            ? query.Where(d => !restrictedTypes.Contains(d.Type) || (mine != null && d.EmployeeId == mine))
            : query.Where(d => !restrictedTypes.Contains(d.Type) || (mine != null && d.EmployeeId == mine) || restrictedScope.Contains(d.EmployeeId));
    }

    public async Task<EmployeeDecisionViewDto> ViewAsync(EmployeeDecision decision, CancellationToken cancellationToken)
    {
        var type = options.Value.Decision(decision.Type);
        var tasks = type?.Termination == true
            ? await db.OffboardingTasks.AsNoTracking().Where(t => t.EmployeeId == decision.EmployeeId).OrderBy(t => t.CreatedAt)
                .Select(OffboardingTaskMappings.Projection).ToListAsync(cancellationToken)
            : [];
        return new EmployeeDecisionViewDto(decision.ToDto(), type?.Restricted ?? false, type?.Termination ?? false, tasks);
    }
}

internal sealed class DecisionHandlers(IHumanResourceDbContext db, PersonnelAccess access, DecisionReader reader, IOptions<PersonnelOptions> options,
    IWorkflowModuleApi workflow) :
    IQueryHandler<ListDecisionsQuery, IReadOnlyList<EmployeeDecisionViewDto>>,
    IQueryHandler<GetDecisionQuery, EmployeeDecisionViewDto>,
    ICommandHandler<CreateDecisionCommand, EmployeeDecisionViewDto>,
    ICommandHandler<UpdateDecisionCommand, EmployeeDecisionViewDto>,
    ICommandHandler<SubmitDecisionCommand, WorkflowInstanceDto>,
    ICommandHandler<CancelDecisionCommand, EmployeeDecisionViewDto>
{
    public async Task<Result<IReadOnlyList<EmployeeDecisionViewDto>>> Handle(ListDecisionsQuery query, CancellationToken cancellationToken)
    {
        var decisions = await (await reader.VisibleAsync(HumanResourcePermissions.Decision.Read, cancellationToken)).AsNoTracking()
            .Where(d => d.EmployeeId == query.EmployeeId).OrderBy(d => d.EffectiveDate).ThenBy(d => d.CreatedAt).ToListAsync(cancellationToken);
        var result = new List<EmployeeDecisionViewDto>();
        foreach (var decision in decisions) result.Add(await reader.ViewAsync(decision, cancellationToken));
        return result;
    }

    public async Task<Result<EmployeeDecisionViewDto>> Handle(GetDecisionQuery query, CancellationToken cancellationToken)
    {
        var decision = await (await reader.VisibleAsync(HumanResourcePermissions.Decision.Read, cancellationToken)).AsNoTracking()
            .FirstOrDefaultAsync(d => d.Id == query.Id, cancellationToken);
        return decision is null ? CommonErrors.NotFound(nameof(EmployeeDecision)) : await reader.ViewAsync(decision, cancellationToken);
    }

    public async Task<Result<EmployeeDecisionViewDto>> Handle(CreateDecisionCommand command, CancellationToken cancellationToken)
    {
        if (!await access.CanSeeEmployeeAsync(HumanResourcePermissions.Decision.Manage, command.EmployeeId, cancellationToken))
            return CommonErrors.ReferenceNotFound(nameof(Employee), "employeeId");
        var check = await CheckAsync(command.Type, command.DocumentId, cancellationToken);
        if (check.IsFailure) return check.Error;
        var decision = EmployeeDecision.Create(access.CompanyId, command.EmployeeId, command.Type.Trim(), command.Number, command.EffectiveDate,
            command.DocumentId);
        db.EmployeeDecisions.Add(decision);
        await db.SaveChangesAsync(cancellationToken);
        return await reader.ViewAsync(decision, cancellationToken);
    }

    public async Task<Result<EmployeeDecisionViewDto>> Handle(UpdateDecisionCommand command, CancellationToken cancellationToken)
    {
        var loaded = await LoadAsync(command.Id, command.RowVersion, HumanResourcePermissions.Decision.Manage, cancellationToken);
        if (loaded.IsFailure) return loaded.Error;
        var decision = loaded.Value;
        if (!decision.IsDraft) return PersonnelErrors.DecisionLocked;
        var check = await CheckAsync(command.Type, command.DocumentId, cancellationToken);
        if (check.IsFailure) return check.Error;
        decision.Set(command.Type.Trim(), command.Number, command.EffectiveDate, command.DocumentId);
        await db.SaveChangesAsync(cancellationToken);
        return await reader.ViewAsync(decision, cancellationToken);
    }

    public async Task<Result<WorkflowInstanceDto>> Handle(SubmitDecisionCommand command, CancellationToken cancellationToken)
    {
        var decision = await (await reader.VisibleAsync(HumanResourcePermissions.Decision.Submit, cancellationToken))
            .FirstOrDefaultAsync(d => d.Id == command.Id, cancellationToken);
        if (decision is null) return CommonErrors.NotFound(nameof(EmployeeDecision));
        if (!decision.IsDraft) return PersonnelErrors.DecisionLocked;
        decision.Submit();
        await db.SaveChangesAsync(cancellationToken);
        Result<WorkflowInstanceDto> submitted;
        try
        {
            submitted = await workflow.SubmitAsync(DecisionWorkflow.Type, decision.Id, cancellationToken);
        }
        catch
        {
            decision.ReturnToDraft();
            await db.SaveChangesAsync(CancellationToken.None);
            throw;
        }
        if (submitted.IsFailure)
        {
            decision.ReturnToDraft();
            await db.SaveChangesAsync(CancellationToken.None);
        }
        return submitted;
    }

    public async Task<Result<EmployeeDecisionViewDto>> Handle(CancelDecisionCommand command, CancellationToken cancellationToken)
    {
        var loaded = await LoadAsync(command.Id, command.RowVersion, HumanResourcePermissions.Decision.Manage, cancellationToken);
        if (loaded.IsFailure) return loaded.Error;
        var decision = loaded.Value;
        if (!decision.IsDraft) return PersonnelErrors.DecisionLocked;
        decision.Cancel();
        db.RecordAccess(DecisionWorkflow.Type, decision.Id, "Cancel", new { reason = command.Reason.Trim() });
        await db.SaveChangesAsync(cancellationToken);
        return await reader.ViewAsync(decision, cancellationToken);
    }

    private async Task<Result> CheckAsync(string type, Guid? documentId, CancellationToken cancellationToken)
    {
        if (options.Value.Decision(type.Trim()) is null) return PersonnelErrors.TypeNotConfigured("type", type);
        if (documentId is { } doc && !await access.DocumentExistsAsync(doc, cancellationToken)) return CommonErrors.ReferenceNotFound("Document", "documentId");
        return Result.Success();
    }

    private async Task<Result<EmployeeDecision>> LoadAsync(Guid id, byte[] rowVersion, string permission, CancellationToken cancellationToken)
    {
        var decision = await (await reader.VisibleAsync(permission, cancellationToken)).FirstOrDefaultAsync(d => d.Id == id, cancellationToken);
        if (decision is null) return CommonErrors.NotFound(nameof(EmployeeDecision));
        var version = db.CheckAndTrackVersion(decision, rowVersion);
        return version.IsFailure ? version.Error : decision;
    }
}

/// <summary>
/// Quyết định là hồ sơ nguồn SYS (Resource_Type "Employee_Decision"). Duyệt → Approved; quyết định nghỉ việc lập checklist bàn giao từ mẫu cấu hình
/// (SQ02 "Lưu checklist bàn giao"); thu hồi truy cập và ngừng hồ sơ do tác vụ Worker làm tới ngày hiệu lực.
/// </summary>
internal sealed class DecisionWorkflow(IHumanResourceDbContext db, IOptions<PersonnelOptions> options, ISecurityModuleApi security, TimeProvider clock,
    ILogger<DecisionWorkflow> logger) : IWorkflowResourceProvider, IWorkflowOutcomeHandler
{
    public const string Type = "Employee_Decision";

    public string ResourceType => Type;

    private static string VersionOf(EmployeeDecision d) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
        string.Join("|", d.Id, d.EmployeeId, d.Type, d.Number, d.EffectiveDate, d.DocumentId))));

    public async Task<Result<WorkflowResourceSnapshot>> GetSnapshotAsync(Guid resourceId, CancellationToken cancellationToken = default)
    {
        var decision = await db.EmployeeDecisions.AsNoTracking().FirstOrDefaultAsync(d => d.Id == resourceId, cancellationToken);
        if (decision is null) return CommonErrors.NotFound(nameof(EmployeeDecision));
        if (decision.Status != EmployeeDecisionStatus.Pending_Approval) return PersonnelErrors.DecisionLocked;
        return new WorkflowResourceSnapshot(VersionOf(decision), decision.CreatedByUserId, null);
    }

    public async Task ApplyAsync(WorkflowCompletion completion, CancellationToken cancellationToken = default)
    {
        var decision = await db.EmployeeDecisions.FirstOrDefaultAsync(d => d.Id == completion.ResourceId, cancellationToken);
        if (decision is null || decision.Status != EmployeeDecisionStatus.Pending_Approval) return;
        if (completion.Outcome != WorkflowOutcome.Approved || VersionOf(decision) != completion.ResourceVersion)
        {
            if (completion.Outcome == WorkflowOutcome.Approved)
                logger.LogWarning("Quyết định {DecisionId} đổi sau khi trình (quy trình {InstanceId}): trả về nháp.", decision.Id, completion.InstanceId);
            decision.ReturnToDraft();
            await db.SaveChangesAsync(cancellationToken);
            return;
        }
        decision.Approve();
        if (options.Value.Decision(decision.Type)?.Termination == true)
            foreach (var template in options.Value.OffboardingTasks)
            {
                // Người phụ trách: người đầu tiên đang hoạt động trong vai trò mẫu; không có → người lập quyết định (B10: ghi nhật ký, không bỏ qua im lặng).
                var owner = template.OwnerRoleCode is { Length: > 0 } role
                    ? (await security.GetActiveUserIdsInRoleAsync(role, clock.GetUtcNow(), cancellationToken)).Order().FirstOrDefault()
                    : Guid.Empty;
                if (owner == Guid.Empty)
                {
                    if (decision.CreatedByUserId is not { } creator)
                    {
                        // Không xác định được người lập (dữ liệu hệ thống): không tạo được việc – báo lỗi và ghi Audit_Log để nhân sự giao tay.
                        logger.LogError("Quyết định {DecisionId}: việc bàn giao {Type} không có người phụ trách (vai trò {Role} trống, không rõ người lập).",
                            decision.Id, template.Type, template.OwnerRoleCode);
                        db.RecordAccess("Offboarding_Task", null, "Owner_Not_Found",
                            new { decisionId = decision.Id, employeeId = decision.EmployeeId, type = template.Type, role = template.OwnerRoleCode });
                        continue;
                    }
                    logger.LogWarning("Quyết định {DecisionId}: vai trò {Role} không có người đang hoạt động – việc {Type} giao người lập quyết định {UserId}.",
                        decision.Id, template.OwnerRoleCode, template.Type, creator);
                    db.RecordAccess("Offboarding_Task", null, "Owner_Fallback_To_Decision_Maker",
                        new { decisionId = decision.Id, employeeId = decision.EmployeeId, type = template.Type, role = template.OwnerRoleCode, ownerUserId = creator });
                    owner = creator;
                }
                db.OffboardingTasks.Add(OffboardingTask.Create(decision.CompanyId, decision.EmployeeId, owner, template.Type,
                    decision.EffectiveDate.AddDays(template.DueDaysAfterEffective)));
            }
        await db.SaveChangesAsync(cancellationToken);
    }
}

/// <summary>
/// SQ02, AC01 (chốt 2026-11-12): tới ngày hiệu lực của quyết định nghỉ việc đã duyệt – khóa tài khoản (IAM) và ngừng hồ sơ nhân viên; hợp đồng quá hạn →
/// Expired. Idempotent: chạy lại không làm gì thêm.
/// </summary>
public sealed class PersonnelLifecycleService(IHumanResourceDbContext db, IOptions<PersonnelOptions> options, ISecurityModuleApi security,
    TimeProvider clock, ILogger<PersonnelLifecycleService> logger)
{
    public async Task<int> RunAsync(CancellationToken cancellationToken)
    {
        var today = clock.GetLocalToday();
        var changed = 0;
        var terminationTypes = options.Value.DecisionTypes.Where(t => t.Termination).Select(t => t.Code).ToList();
        var due = await db.EmployeeDecisions.AsNoTracking()
            .Where(d => d.Status == EmployeeDecisionStatus.Approved && terminationTypes.Contains(d.Type) && d.EffectiveDate <= today)
            .Select(d => new { d.EmployeeId, d.Number }).ToListAsync(cancellationToken);
        foreach (var item in due)
        {
            var employee = await db.Employees.FirstOrDefaultAsync(e => e.Id == item.EmployeeId, cancellationToken);
            if (employee is null || employee.Status != EmployeeStatus.Active) continue;
            var locked = await security.LockEmployeeAccountsAsync(employee.Id,
                Ems.SharedKernel.Localization.LocalizedText.Encode("Quyết định nghỉ việc {0}", item.Number), cancellationToken);
            employee.ChangeStatus(EmployeeStatus.Inactive);
            db.RecordAccess(nameof(Employee), employee.Id, "Offboard", new { decision = item.Number, accountsLocked = locked });
            changed++;
        }
        foreach (var contract in await db.EmployeeContracts.Where(c => c.Status == EmployeeContractStatus.Active && c.EffectiveTo != null
                                                                       && c.EffectiveTo < today).ToListAsync(cancellationToken))
        {
            contract.Expire();
            changed++;
        }
        if (changed > 0)
        {
            await db.SaveChangesAsync(cancellationToken);
            logger.LogInformation("HR: đã áp {Count} thay đổi theo ngày hiệu lực.", changed);
        }
        return changed;
    }
}
