using Ems.BuildingBlocks.Application.Errors;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Paging;
using Ems.BuildingBlocks.Application.Persistence;
using Ems.BuildingBlocks.Application.Security;
using Ems.BuildingBlocks.Application.Validation;
using Ems.Modules.Organization.Application.Abstractions;
using Ems.Modules.Organization.Contracts;
using Ems.Modules.Organization.Domain;
using Ems.Modules.Organization.Domain.Branches;
using Ems.SharedKernel.Results;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace Ems.Modules.Organization.Application.Branches;

// FR-ORG-001: chi nhánh theo mã duy nhất trong công ty; trùng mã bị từ chối; ngừng hoạt động không xóa.

[RequirePermission(OrganizationPermissions.Branch.Read)]
public sealed record ListBranchesQuery(PageRequest Page, string? Search, OrganizationStatus? Status) : IQuery<PagedResult<BranchDto>>;

internal sealed class ListBranchesHandler(IOrganizationDbContext db) : IQueryHandler<ListBranchesQuery, PagedResult<BranchDto>>
{
    private static readonly SortMap<Branch> Sort = new SortMap<Branch>()
        .Add("code", b => b.Code).Add("name", b => b.Name).Add("status", b => b.Status).Add("createdAt", b => b.CreatedAt)
        .Default("code");

    public Task<Result<PagedResult<BranchDto>>> Handle(ListBranchesQuery query, CancellationToken cancellationToken)
    {
        var search = query.Search?.Trim();
        return db.Branches.AsNoTracking()
            .WhereIf(!string.IsNullOrEmpty(search), b => b.Code.Contains(search!) || b.Name.Contains(search!))
            .WhereIf(query.Status.HasValue, b => b.Status == query.Status)
            .ToPageAsync(query.Page, Sort, Mappings.BranchProjection, cancellationToken);
    }
}

[RequirePermission(OrganizationPermissions.Branch.Read)]
public sealed record GetBranchQuery(Guid Id) : IQuery<BranchDto>;

internal sealed class GetBranchHandler(IOrganizationDbContext db) : IQueryHandler<GetBranchQuery, BranchDto>
{
    public async Task<Result<BranchDto>> Handle(GetBranchQuery query, CancellationToken cancellationToken)
    {
        var branch = await db.Branches.AsNoTracking().Where(b => b.Id == query.Id)
            .Select(Mappings.BranchProjection).FirstOrDefaultAsync(cancellationToken);
        return branch is null ? CommonErrors.NotFound(nameof(Branch)) : branch;
    }
}

[RequirePermission(OrganizationPermissions.Branch.Create)]
public sealed record CreateBranchCommand(string Code, string Name, string? Address) : ICommand<BranchDto>;

[RequirePermission(OrganizationPermissions.Branch.Update)]
public sealed record UpdateBranchCommand(Guid Id, byte[] RowVersion, string Code, string Name, string? Address) : ICommand<BranchDto>;

[RequirePermission(OrganizationPermissions.Branch.Update)]
public sealed record ChangeBranchStatusCommand(Guid Id, byte[] RowVersion, OrganizationStatus Status) : ICommand<BranchDto>;

internal sealed class CreateBranchValidator : AbstractValidator<CreateBranchCommand>
{
    public CreateBranchValidator()
    {
        RuleFor(x => x.Code).RequiredText(30);
        RuleFor(x => x.Name).RequiredText(200);
        RuleFor(x => x.Address).OptionalText(500);
    }
}

internal sealed class UpdateBranchValidator : AbstractValidator<UpdateBranchCommand>
{
    public UpdateBranchValidator()
    {
        RuleFor(x => x.Code).RequiredText(30);
        RuleFor(x => x.Name).RequiredText(200);
        RuleFor(x => x.Address).OptionalText(500);
    }
}

internal sealed class BranchCommandHandlers(IOrganizationDbContext db, ICurrentUser currentUser) :
    ICommandHandler<CreateBranchCommand, BranchDto>,
    ICommandHandler<UpdateBranchCommand, BranchDto>,
    ICommandHandler<ChangeBranchStatusCommand, BranchDto>
{
    public async Task<Result<BranchDto>> Handle(CreateBranchCommand command, CancellationToken cancellationToken)
    {
        var code = command.Code.Trim();
        if (await db.Branches.AnyAsync(b => b.Code == code, cancellationToken)) return CommonErrors.DuplicateCode(nameof(Branch), code);

        var branch = Branch.Create(currentUser.CompanyId, code, command.Name, command.Address);
        db.Branches.Add(branch);
        await db.SaveChangesAsync(cancellationToken);
        return branch.ToDto();
    }

    public async Task<Result<BranchDto>> Handle(UpdateBranchCommand command, CancellationToken cancellationToken)
    {
        var branch = await db.Branches.FirstOrDefaultAsync(b => b.Id == command.Id, cancellationToken);
        if (branch is null) return CommonErrors.NotFound(nameof(Branch));

        var version = db.CheckAndTrackVersion(branch, command.RowVersion);
        if (version.IsFailure) return version.Error;

        var code = command.Code.Trim();
        if (await db.Branches.AnyAsync(b => b.Code == code && b.Id != command.Id, cancellationToken))
            return CommonErrors.DuplicateCode(nameof(Branch), code);

        branch.Update(code, command.Name, command.Address);
        await db.SaveChangesAsync(cancellationToken);
        return branch.ToDto();
    }

    public async Task<Result<BranchDto>> Handle(ChangeBranchStatusCommand command, CancellationToken cancellationToken)
    {
        var branch = await db.Branches.FirstOrDefaultAsync(b => b.Id == command.Id, cancellationToken);
        if (branch is null) return CommonErrors.NotFound(nameof(Branch));

        var version = db.CheckAndTrackVersion(branch, command.RowVersion);
        if (version.IsFailure) return version.Error;

        branch.ChangeStatus(command.Status);
        await db.SaveChangesAsync(cancellationToken);
        return branch.ToDto();
    }
}
