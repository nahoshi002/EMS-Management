using Ems.BuildingBlocks.Application.Errors;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Persistence;
using Ems.BuildingBlocks.Application.Security;
using Ems.BuildingBlocks.Application.Validation;
using Ems.BuildingBlocks.Application.Workflow;
using Ems.Modules.Security.Application.Abstractions;
using Ems.Modules.Security.Contracts;
using Ems.Modules.Security.Domain;
using Ems.Modules.Security.Domain.Users;
using Ems.SharedKernel.Results;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace Ems.Modules.Security.Application.Users;

// FR-IAM-006 Ủy quyền: cấp quyền xử lý theo thời hạn, phạm vi và người được ủy quyền; hết thời hạn thì quyền chấm dứt.

[RequirePermission(SecurityPermissions.Delegation.Read)]
public sealed record ListDelegationsQuery(Guid? UserId, bool EffectiveOnly) : IQuery<IReadOnlyList<DelegationDto>>;

[RequirePermission(SecurityPermissions.Delegation.Manage)]
public sealed record CreateDelegationCommand(
    Guid FromUserId, Guid ToUserId, string ScopeType, DateTimeOffset EffectiveFrom, DateTimeOffset EffectiveTo) : ICommand<DelegationDto>;

[RequirePermission(SecurityPermissions.Delegation.Manage)]
public sealed record RevokeDelegationCommand(Guid Id, byte[] RowVersion) : ICommand<DelegationDto>;

internal sealed class CreateDelegationValidator : AbstractValidator<CreateDelegationCommand>
{
    public CreateDelegationValidator()
    {
        RuleFor(x => x.FromUserId).RequiredId();
        RuleFor(x => x.ToUserId).RequiredId();
        RuleFor(x => x.ScopeType).RequiredText(50);
        RuleFor(x => x.EffectiveTo).GreaterThan(x => x.EffectiveFrom).WithMessage(_ => Texts.T("Ngày kết thúc ủy quyền phải sau ngày bắt đầu."));
    }
}

internal sealed class DelegationHandlers(
    ISecurityDbContext db,
    ICurrentUser currentUser,
    TimeProvider clock,
    IEnumerable<IWorkflowResourceProvider> workflowResources) :
    IQueryHandler<ListDelegationsQuery, IReadOnlyList<DelegationDto>>,
    ICommandHandler<CreateDelegationCommand, DelegationDto>,
    ICommandHandler<RevokeDelegationCommand, DelegationDto>
{
    public async Task<Result<IReadOnlyList<DelegationDto>>> Handle(ListDelegationsQuery query, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var items = await db.Delegations.AsNoTracking()
            .Where(d => query.UserId == null || d.FromUserId == query.UserId || d.ToUserId == query.UserId)
            .Where(d => !query.EffectiveOnly || (d.Status == DelegationStatus.Active && d.EffectiveFrom <= now && d.EffectiveTo > now))
            .OrderByDescending(d => d.EffectiveFrom)
            .ToListAsync(cancellationToken);
        return Result.Success<IReadOnlyList<DelegationDto>>(items.Select(d => ToDto(d, now)).ToList());
    }

    public async Task<Result<DelegationDto>> Handle(CreateDelegationCommand command, CancellationToken cancellationToken)
    {
        var scope = command.ScopeType.Trim();
        if (scope != Delegation.AllScope && !workflowResources.Any(r => r.ResourceType == scope))
            return SecurityErrors.DelegationScopeInvalid(scope);

        var users = await db.Users.Where(u => u.Id == command.FromUserId || u.Id == command.ToUserId)
            .Select(u => new { u.Id, u.Status }).ToListAsync(cancellationToken);
        if (users.All(u => u.Id != command.FromUserId)) return CommonErrors.ReferenceNotFound("User", "fromUserId");
        var to = users.FirstOrDefault(u => u.Id == command.ToUserId);
        if (to is null) return CommonErrors.ReferenceNotFound("User", "toUserId");
        if (to.Status != UserStatus.Active)
            return Error.BusinessRule("IAM_DELEGATE_INACTIVE", "Người được ủy quyền đang bị khóa.");

        var delegation = Delegation.Create(currentUser.CompanyId, command.FromUserId, command.ToUserId, scope,
            command.EffectiveFrom, command.EffectiveTo);
        db.Delegations.Add(delegation);
        await db.SaveChangesAsync(cancellationToken);
        return ToDto(delegation, clock.GetUtcNow());
    }

    public async Task<Result<DelegationDto>> Handle(RevokeDelegationCommand command, CancellationToken cancellationToken)
    {
        var delegation = await db.Delegations.FirstOrDefaultAsync(d => d.Id == command.Id, cancellationToken);
        if (delegation is null) return CommonErrors.NotFound(nameof(Delegation));

        var version = db.CheckAndTrackVersion(delegation, command.RowVersion);
        if (version.IsFailure) return version.Error;

        delegation.Revoke();
        await db.SaveChangesAsync(cancellationToken);
        return ToDto(delegation, clock.GetUtcNow());
    }

    private static DelegationDto ToDto(Delegation d, DateTimeOffset now) => new(
        d.Id, d.FromUserId, d.ToUserId, d.ScopeType, d.EffectiveFrom, d.EffectiveTo, d.Status.ToString(),
        d.Status == DelegationStatus.Active && d.EffectiveFrom <= now && now < d.EffectiveTo,
        d.CreatedAt, Convert.ToBase64String(d.RowVersion));
}
