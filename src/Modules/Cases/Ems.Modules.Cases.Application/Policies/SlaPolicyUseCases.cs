using System.Security.Cryptography;
using System.Text;
using Ems.BuildingBlocks.Application.Errors;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Persistence;
using Ems.BuildingBlocks.Application.Security;
using Ems.BuildingBlocks.Application.Validation;
using Ems.BuildingBlocks.Application.Workflow;
using Ems.Modules.Cases.Contracts;
using Ems.Modules.Cases.Domain;
using Ems.Modules.Platform.Contracts;
using Ems.SharedKernel.Results;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Ems.Modules.Cases.Application.Policies;

// NV-09, FR-CASE-004, BR-CASE-01 (chốt 2026-11-12): chính sách SLA có lịch và điều kiện tạm dừng được duyệt; sửa = phiên bản mới, không viết lại lịch sử.

[RequirePermission(CasePermissions.SlaPolicyManage)]
public sealed record ListSlaPoliciesQuery(string? Code) : IQuery<IReadOnlyList<SlaPolicyViewDto>>;

/// <summary>Mã mới → phiên bản 1; mã đã có → phiên bản kế tiếp (nháp).</summary>
[RequirePermission(CasePermissions.SlaPolicyManage)]
public sealed record CreateSlaPolicyCommand(string Code, int ResponseMinutes, int ResolutionMinutes, string CalendarDefinition, string PauseStates)
    : ICommand<SlaPolicyViewDto>;

[RequirePermission(CasePermissions.SlaPolicyManage)]
public sealed record UpdateSlaPolicyCommand(Guid Id, byte[] RowVersion, int ResponseMinutes, int ResolutionMinutes, string CalendarDefinition,
    string PauseStates) : ICommand<SlaPolicyViewDto>;

[RequirePermission(CasePermissions.SlaPolicySubmit)]
public sealed record SubmitSlaPolicyCommand(Guid Id) : ICommand<WorkflowInstanceDto>;

internal sealed class CreateSlaPolicyValidator : AbstractValidator<CreateSlaPolicyCommand>
{
    public CreateSlaPolicyValidator()
    {
        RuleFor(x => x.Code).RequiredText(30);
        RuleFor(x => x.ResponseMinutes).GreaterThan(0);
        RuleFor(x => x.ResolutionMinutes).GreaterThanOrEqualTo(x => x.ResponseMinutes);
    }
}

internal sealed class SlaPolicyHandlers(ICasesDbContext db, ICurrentUser currentUser, IWorkflowModuleApi workflow) :
    IQueryHandler<ListSlaPoliciesQuery, IReadOnlyList<SlaPolicyViewDto>>,
    ICommandHandler<CreateSlaPolicyCommand, SlaPolicyViewDto>,
    ICommandHandler<UpdateSlaPolicyCommand, SlaPolicyViewDto>,
    ICommandHandler<SubmitSlaPolicyCommand, WorkflowInstanceDto>
{
    public async Task<Result<IReadOnlyList<SlaPolicyViewDto>>> Handle(ListSlaPoliciesQuery query, CancellationToken cancellationToken)
    {
        var code = query.Code?.Trim();
        var policies = await db.SLAPolicies.AsNoTracking().Where(p => code == null || p.Code == code).OrderBy(p => p.Code).ThenBy(p => p.VersionNumber)
            .ToListAsync(cancellationToken);
        var ids = policies.Select(p => p.Id).ToList();
        var states = await db.SLAPolicyStates.AsNoTracking().Where(s => ids.Contains(s.SLAPolicyId)).ToDictionaryAsync(s => s.SLAPolicyId, cancellationToken);
        return policies.Select(p => View(p, states[p.Id])).ToList();
    }

    public async Task<Result<SlaPolicyViewDto>> Handle(CreateSlaPolicyCommand command, CancellationToken cancellationToken)
    {
        var code = command.Code.Trim();
        var versions = await db.SLAPolicies.AsNoTracking().Where(p => p.Code == code).Select(p => new { p.Id, p.VersionNumber }).ToListAsync(cancellationToken);
        var ids = versions.Select(v => v.Id).ToList();
        if (await db.SLAPolicyStates.AnyAsync(s => ids.Contains(s.SLAPolicyId) && s.Status == SLAPolicyStateStatus.Draft, cancellationToken))
            return CaseErrors.PolicyPendingExists;
        var policy = SLAPolicy.Create(currentUser.CompanyId, code, versions.Count == 0 ? 1 : versions.Max(v => v.VersionNumber) + 1, command.ResponseMinutes,
            command.ResolutionMinutes, command.CalendarDefinition, command.PauseStates);
        db.SLAPolicies.Add(policy);
        var state = SLAPolicyState.Create(currentUser.CompanyId, policy.Id);
        db.SLAPolicyStates.Add(state);
        await db.SaveChangesAsync(cancellationToken);
        return View(policy, state);
    }

    public async Task<Result<SlaPolicyViewDto>> Handle(UpdateSlaPolicyCommand command, CancellationToken cancellationToken)
    {
        var policy = await db.SLAPolicies.FirstOrDefaultAsync(p => p.Id == command.Id, cancellationToken);
        if (policy is null) return CommonErrors.NotFound(nameof(SLAPolicy));
        var version = db.CheckAndTrackVersion(policy, command.RowVersion);
        if (version.IsFailure) return version.Error;
        var state = await db.SLAPolicyStates.FirstAsync(s => s.SLAPolicyId == policy.Id, cancellationToken);
        if (!state.IsDraft) return CaseErrors.PolicyNotDraft; // BR-CASE-01: bản đã duyệt không sửa
        policy.Set(command.ResponseMinutes, command.ResolutionMinutes, command.CalendarDefinition, command.PauseStates);
        await db.SaveChangesAsync(cancellationToken);
        return View(policy, state);
    }

    public async Task<Result<WorkflowInstanceDto>> Handle(SubmitSlaPolicyCommand command, CancellationToken cancellationToken)
    {
        if (!await db.SLAPolicies.AnyAsync(p => p.Id == command.Id, cancellationToken)) return CommonErrors.NotFound(nameof(SLAPolicy));
        return await workflow.SubmitAsync(SlaPolicyWorkflow.Type, command.Id, cancellationToken);
    }

    internal static SlaPolicyViewDto View(SLAPolicy policy, SLAPolicyState state) => new(policy.ToDto(), state.Status.ToString(), state.ApprovedAt);
}

/// <summary>
/// Phiên bản chính sách SLA là hồ sơ nguồn quy trình duyệt (Resource_Type = "SLA_Policy"): duyệt → Active, bản Active trước của cùng mã → Retired
/// (hồ sơ đã gán giữ nguyên phiên bản – BR-CASE-01). Phiên bản hồ sơ = mã băm nội dung.
/// </summary>
internal sealed class SlaPolicyWorkflow(ICasesDbContext db, TimeProvider clock, ILogger<SlaPolicyWorkflow> logger)
    : IWorkflowResourceProvider, IWorkflowOutcomeHandler
{
    public const string Type = "SLA_Policy";

    public string ResourceType => Type;

    private static string VersionOf(SLAPolicy p) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{p.ResponseMinutes}|{p.ResolutionMinutes}|{p.CalendarDefinition}|{p.PauseStates}")));

    public async Task<Result<WorkflowResourceSnapshot>> GetSnapshotAsync(Guid resourceId, CancellationToken cancellationToken = default)
    {
        var policy = await db.SLAPolicies.AsNoTracking().FirstOrDefaultAsync(p => p.Id == resourceId, cancellationToken);
        if (policy is null) return CommonErrors.NotFound(nameof(SLAPolicy));
        if (!(await db.SLAPolicyStates.AsNoTracking().FirstAsync(s => s.SLAPolicyId == policy.Id, cancellationToken)).IsDraft)
            return CaseErrors.PolicyNotDraft;
        return new WorkflowResourceSnapshot(VersionOf(policy), policy.UpdatedByUserId ?? policy.CreatedByUserId, null);
    }

    public async Task ApplyAsync(WorkflowCompletion completion, CancellationToken cancellationToken = default)
    {
        var policy = await db.SLAPolicies.AsNoTracking().FirstOrDefaultAsync(p => p.Id == completion.ResourceId, cancellationToken);
        var state = policy is null ? null : await db.SLAPolicyStates.FirstAsync(s => s.SLAPolicyId == policy.Id, cancellationToken);
        if (policy is null || state is null || !state.IsDraft || completion.Outcome != WorkflowOutcome.Approved) return; // từ chối/trả: giữ nháp
        if (VersionOf(policy) != completion.ResourceVersion)
        {
            logger.LogWarning("Chính sách SLA {PolicyId} đổi sau khi trình: giữ nháp.", policy.Id);
            return;
        }
        var sameCode = db.SLAPolicies.Where(p => p.Code == policy.Code && p.Id != policy.Id).Select(p => p.Id);
        foreach (var previous in await db.SLAPolicyStates.Where(s => sameCode.Contains(s.SLAPolicyId) && s.Status == SLAPolicyStateStatus.Active)
                     .ToListAsync(cancellationToken))
            previous.Retire();
        state.Activate(clock.GetUtcNow());
        await db.SaveChangesAsync(cancellationToken);
    }
}
