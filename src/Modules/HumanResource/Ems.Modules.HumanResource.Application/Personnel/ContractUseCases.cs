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
using Ems.SharedKernel.Results;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Ems.Modules.HumanResource.Application.Personnel;

// FR-HR-003 (UAT-019), SQ01, AC01, API-HR-07 – chốt 2026-11-12.

[RequirePermission(HumanResourcePermissions.Contract.Read)]
public sealed record ListContractsQuery(Guid EmployeeId) : IQuery<IReadOnlyList<EmployeeContractDto>>;

[RequirePermission(HumanResourcePermissions.Contract.Read)]
public sealed record GetContractQuery(Guid Id) : IQuery<EmployeeContractDto>;

/// <summary>API-HR-07: hợp đồng hoặc phụ lục/gia hạn (nháp).</summary>
[RequirePermission(HumanResourcePermissions.Contract.Manage)]
public sealed record CreateContractCommand(Guid EmployeeId, Guid? ParentContractId, string Number, string Type, DateOnly EffectiveFrom, DateOnly? EffectiveTo,
    Guid? DocumentId) : ICommand<EmployeeContractDto>;

[RequirePermission(HumanResourcePermissions.Contract.Manage)]
public sealed record UpdateContractCommand(Guid Id, byte[] RowVersion, string Number, string Type, DateOnly EffectiveFrom, DateOnly? EffectiveTo,
    Guid? DocumentId) : ICommand<EmployeeContractDto>;

[RequirePermission(HumanResourcePermissions.Contract.Submit)]
public sealed record SubmitContractCommand(Guid Id) : ICommand<WorkflowInstanceDto>;

[RequirePermission(HumanResourcePermissions.Contract.Manage)]
public sealed record TerminateContractCommand(Guid Id, byte[] RowVersion, string Reason) : ICommand<EmployeeContractDto>;

internal sealed class CreateContractValidator : AbstractValidator<CreateContractCommand>
{
    public CreateContractValidator()
    {
        RuleFor(x => x.EmployeeId).RequiredId();
        RuleFor(x => x.Number).RequiredText(80);
        RuleFor(x => x.Type).RequiredText(50);
    }
}

internal sealed class UpdateContractValidator : AbstractValidator<UpdateContractCommand>
{
    public UpdateContractValidator()
    {
        RuleFor(x => x.Number).RequiredText(80);
        RuleFor(x => x.Type).RequiredText(50);
    }
}

internal sealed class TerminateContractValidator : AbstractValidator<TerminateContractCommand>
{
    public TerminateContractValidator() => RuleFor(x => x.Reason).RequiredText(1000);
}

/// <summary>Kiểm tra dùng chung khi trình và khi duyệt: hợp đồng chính không chồng thời gian.</summary>
internal static class ContractRules
{
    public static async Task<bool> OverlapsAsync(IHumanResourceDbContext db, EmployeeContract contract, CancellationToken cancellationToken)
    {
        if (!contract.IsMain) return false;
        var others = await db.EmployeeContracts.AsNoTracking()
            .Where(c => c.EmployeeId == contract.EmployeeId && c.Id != contract.Id && c.ParentContractId == null
                        && (c.Status == EmployeeContractStatus.Pending_Approval || c.Status == EmployeeContractStatus.Active))
            .ToListAsync(cancellationToken);
        return others.Any(o => o.Overlaps(contract.EffectiveFrom, contract.EffectiveTo));
    }

    public static string VersionOf(EmployeeContract c) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
        string.Join("|", c.Id, c.EmployeeId, c.ParentContractId, c.Number, c.Type, c.EffectiveFrom, c.EffectiveTo, c.DocumentId))));
}

internal sealed class ContractHandlers(IHumanResourceDbContext db, PersonnelAccess access, IOptions<PersonnelOptions> options, IWorkflowModuleApi workflow) :
    IQueryHandler<ListContractsQuery, IReadOnlyList<EmployeeContractDto>>,
    IQueryHandler<GetContractQuery, EmployeeContractDto>,
    ICommandHandler<CreateContractCommand, EmployeeContractDto>,
    ICommandHandler<UpdateContractCommand, EmployeeContractDto>,
    ICommandHandler<SubmitContractCommand, WorkflowInstanceDto>,
    ICommandHandler<TerminateContractCommand, EmployeeContractDto>
{
    public async Task<Result<IReadOnlyList<EmployeeContractDto>>> Handle(ListContractsQuery query, CancellationToken cancellationToken)
    {
        if (!await access.CanSeeEmployeeAsync(HumanResourcePermissions.Contract.Read, query.EmployeeId, cancellationToken))
            return CommonErrors.NotFound(nameof(Employee));
        return await db.EmployeeContracts.AsNoTracking().Where(c => c.EmployeeId == query.EmployeeId).OrderBy(c => c.EffectiveFrom)
            .ThenBy(c => c.CreatedAt).Select(EmployeeContractMappings.Projection).ToListAsync(cancellationToken);
    }

    public async Task<Result<EmployeeContractDto>> Handle(GetContractQuery query, CancellationToken cancellationToken)
    {
        var contract = await FindAsync(query.Id, HumanResourcePermissions.Contract.Read, false, cancellationToken);
        return contract is null ? CommonErrors.NotFound(nameof(EmployeeContract)) : contract.ToDto();
    }

    public async Task<Result<EmployeeContractDto>> Handle(CreateContractCommand command, CancellationToken cancellationToken)
    {
        if (!await access.CanSeeEmployeeAsync(HumanResourcePermissions.Contract.Manage, command.EmployeeId, cancellationToken))
            return CommonErrors.ReferenceNotFound(nameof(Employee), "employeeId");
        var check = await CheckAsync(command.Type, command.DocumentId, cancellationToken);
        if (check.IsFailure) return check.Error;
        if (command.ParentContractId is { } parentId)
        {
            // FR-HR-003: phụ lục liên kết hợp đồng và ngày hiệu lực.
            var parent = await db.EmployeeContracts.AsNoTracking().FirstOrDefaultAsync(c => c.Id == parentId, cancellationToken);
            if (parent is null || parent.EmployeeId != command.EmployeeId || !parent.IsMain || parent.Status != EmployeeContractStatus.Active
                || command.EffectiveFrom < parent.EffectiveFrom)
                return PersonnelErrors.ParentContractInvalid;
        }
        var contract = EmployeeContract.Create(access.CompanyId, command.EmployeeId, command.ParentContractId, command.Number, command.Type.Trim(),
            command.EffectiveFrom, command.EffectiveTo, command.DocumentId);
        db.EmployeeContracts.Add(contract);
        await db.SaveChangesAsync(cancellationToken);
        return contract.ToDto();
    }

    public async Task<Result<EmployeeContractDto>> Handle(UpdateContractCommand command, CancellationToken cancellationToken)
    {
        var loaded = await LoadAsync(command.Id, command.RowVersion, HumanResourcePermissions.Contract.Manage, cancellationToken);
        if (loaded.IsFailure) return loaded.Error;
        var contract = loaded.Value;
        if (!contract.IsDraft) return PersonnelErrors.ContractLocked;
        var check = await CheckAsync(command.Type, command.DocumentId, cancellationToken);
        if (check.IsFailure) return check.Error;
        contract.Set(command.Number, command.Type.Trim(), command.EffectiveFrom, command.EffectiveTo, command.DocumentId);
        await db.SaveChangesAsync(cancellationToken);
        return contract.ToDto();
    }

    public async Task<Result<WorkflowInstanceDto>> Handle(SubmitContractCommand command, CancellationToken cancellationToken)
    {
        var contract = await FindAsync(command.Id, HumanResourcePermissions.Contract.Submit, true, cancellationToken);
        if (contract is null) return CommonErrors.NotFound(nameof(EmployeeContract));
        if (!contract.IsDraft) return PersonnelErrors.ContractLocked;
        if (contract.DocumentId is null) return PersonnelErrors.SignedDocumentRequired;
        if (await ContractRules.OverlapsAsync(db, contract, cancellationToken)) return PersonnelErrors.ContractOverlap;
        contract.Submit();
        db.LockForUpdate(contract);
        await db.SaveChangesAsync(cancellationToken);
        Result<WorkflowInstanceDto> submitted;
        try
        {
            submitted = await workflow.SubmitAsync(ContractWorkflow.Type, contract.Id, cancellationToken);
        }
        catch
        {
            contract.ReturnToDraft();
            await db.SaveChangesAsync(CancellationToken.None);
            throw;
        }
        if (submitted.IsFailure)
        {
            contract.ReturnToDraft();
            await db.SaveChangesAsync(CancellationToken.None);
        }
        return submitted;
    }

    public async Task<Result<EmployeeContractDto>> Handle(TerminateContractCommand command, CancellationToken cancellationToken)
    {
        var loaded = await LoadAsync(command.Id, command.RowVersion, HumanResourcePermissions.Contract.Manage, cancellationToken);
        if (loaded.IsFailure) return loaded.Error;
        var contract = loaded.Value;
        if (contract.Status != EmployeeContractStatus.Active) return PersonnelErrors.ContractLocked;
        contract.Terminate();
        db.RecordAccess(ContractWorkflow.Type, contract.Id, "Terminate", new { reason = command.Reason.Trim() });
        await db.SaveChangesAsync(cancellationToken);
        return contract.ToDto();
    }

    private async Task<Result> CheckAsync(string type, Guid? documentId, CancellationToken cancellationToken)
    {
        if (!options.Value.ContractTypes.Contains(type.Trim())) return PersonnelErrors.TypeNotConfigured("type", type);
        if (documentId is { } doc && !await access.DocumentExistsAsync(doc, cancellationToken)) return CommonErrors.ReferenceNotFound("Document", "documentId");
        return Result.Success();
    }

    private async Task<EmployeeContract?> FindAsync(Guid id, string permission, bool track, CancellationToken cancellationToken)
    {
        var employees = await access.EmployeeIdsAsync(permission, cancellationToken);
        var query = db.EmployeeContracts.Where(c => c.Id == id && employees.Contains(c.EmployeeId));
        return await (track ? query : query.AsNoTracking()).FirstOrDefaultAsync(cancellationToken);
    }

    private async Task<Result<EmployeeContract>> LoadAsync(Guid id, byte[] rowVersion, string permission, CancellationToken cancellationToken)
    {
        var contract = await FindAsync(id, permission, true, cancellationToken);
        if (contract is null) return CommonErrors.NotFound(nameof(EmployeeContract));
        var version = db.CheckAndTrackVersion(contract, rowVersion);
        return version.IsFailure ? version.Error : contract;
    }
}

/// <summary>Hợp đồng là hồ sơ nguồn SYS (Resource_Type "Employee_Contract", SQ01): duyệt → Active (kiểm lại chồng thời gian); khác → Draft.</summary>
internal sealed class ContractWorkflow(IHumanResourceDbContext db, HiringTaskPlanner hiring, ILogger<ContractWorkflow> logger)
    : IWorkflowResourceProvider, IWorkflowOutcomeHandler
{
    public const string Type = "Employee_Contract";

    public string ResourceType => Type;

    public async Task<Result<WorkflowResourceSnapshot>> GetSnapshotAsync(Guid resourceId, CancellationToken cancellationToken = default)
    {
        var contract = await db.EmployeeContracts.AsNoTracking().FirstOrDefaultAsync(c => c.Id == resourceId, cancellationToken);
        if (contract is null) return CommonErrors.NotFound(nameof(EmployeeContract));
        if (contract.Status != EmployeeContractStatus.Pending_Approval) return PersonnelErrors.ContractLocked;
        return new WorkflowResourceSnapshot(ContractRules.VersionOf(contract), contract.CreatedByUserId, null);
    }

    public async Task ApplyAsync(WorkflowCompletion completion, CancellationToken cancellationToken = default)
    {
        var contract = await db.EmployeeContracts.FirstOrDefaultAsync(c => c.Id == completion.ResourceId, cancellationToken);
        if (contract is null || contract.Status != EmployeeContractStatus.Pending_Approval) return;
        if (completion.Outcome == WorkflowOutcome.Approved && ContractRules.VersionOf(contract) == completion.ResourceVersion
                                                           && !await ContractRules.OverlapsAsync(db, contract, cancellationToken))
        {
            // C2 (SQ01 "Trình hợp đồng và checklist → Được phê duyệt"): hợp đồng chính ĐẦU TIÊN của nhân viên được duyệt = tiếp nhận → lập việc tiếp nhận.
            // Gia hạn/hợp đồng sau của người đang làm không lập lại.
            var firstMain = contract.IsMain && !await db.EmployeeContracts.AnyAsync(c => c.EmployeeId == contract.EmployeeId && c.Id != contract.Id
                && c.ParentContractId == null
                && (c.Status == EmployeeContractStatus.Active || c.Status == EmployeeContractStatus.Expired || c.Status == EmployeeContractStatus.Terminated),
                cancellationToken);
            contract.Approve();
            if (firstMain) await hiring.PlanAsync(contract.CompanyId, contract.EmployeeId, contract.CreatedByUserId, cancellationToken);
        }
        else
        {
            if (completion.Outcome == WorkflowOutcome.Approved)
                logger.LogWarning("Hợp đồng {ContractId} đổi hoặc chồng thời gian khi duyệt (quy trình {InstanceId}): trả về nháp.", contract.Id,
                    completion.InstanceId);
            contract.ReturnToDraft();
        }
        await db.SaveChangesAsync(cancellationToken);
    }
}
