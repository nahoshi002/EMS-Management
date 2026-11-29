using Ems.BuildingBlocks.Application.Errors;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Paging;
using Ems.BuildingBlocks.Application.Persistence;
using Ems.BuildingBlocks.Application.Security;
using Ems.BuildingBlocks.Application.Validation;
using Ems.Modules.Organization.Application.Abstractions;
using Ems.Modules.Organization.Contracts;
using Ems.Modules.Organization.Domain;
using Ems.Modules.Organization.Domain.Departments;
using Ems.Modules.Organization.Domain.Positions;
using Ems.SharedKernel.Results;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace Ems.Modules.Organization.Application.Positions;

// FR-ORG-003 (mỗi vị trí có đơn vị sở hữu), FR-ORG-004 (định biên).

[RequirePermission(OrganizationPermissions.Position.Read)]
public sealed record ListPositionsQuery(PageRequest Page, string? Search, OrganizationStatus? Status, Guid? DepartmentId)
    : IQuery<PagedResult<PositionDto>>;

internal sealed class ListPositionsHandler(IOrganizationDbContext db) : IQueryHandler<ListPositionsQuery, PagedResult<PositionDto>>
{
    /// <summary>Dùng chung với bộ xuất (lọc theo cột, ADR-0011).</summary>
    internal static readonly SortMap<Position> Sort = new SortMap<Position>()
        .Add("code", p => p.Code).Add("name", p => p.Name).Add("headcount", p => p.Headcount)
        .Add("status", p => p.Status).Add("createdAt", p => p.CreatedAt)
        .Default("code");

    public Task<Result<PagedResult<PositionDto>>> Handle(ListPositionsQuery query, CancellationToken cancellationToken)
    {
        var search = query.Search?.Trim();
        return db.Positions.AsNoTracking()
            .WhereIf(!string.IsNullOrEmpty(search), p => p.Code.Contains(search!) || p.Name.Contains(search!))
            .WhereIf(query.Status.HasValue, p => p.Status == query.Status)
            .WhereIf(query.DepartmentId.HasValue, p => p.DepartmentId == query.DepartmentId)
            .ToPageAsync(query.Page, Sort, Mappings.PositionProjection, cancellationToken);
    }
}

[RequirePermission(OrganizationPermissions.Position.Read)]
public sealed record GetPositionQuery(Guid Id) : IQuery<PositionDto>;

internal sealed class GetPositionHandler(IOrganizationDbContext db) : IQueryHandler<GetPositionQuery, PositionDto>
{
    public async Task<Result<PositionDto>> Handle(GetPositionQuery query, CancellationToken cancellationToken)
    {
        var position = await db.Positions.AsNoTracking().Where(p => p.Id == query.Id)
            .Select(Mappings.PositionProjection).FirstOrDefaultAsync(cancellationToken);
        return position is null ? CommonErrors.NotFound(nameof(Position)) : position;
    }
}

[RequirePermission(OrganizationPermissions.Position.Create)]
public sealed record CreatePositionCommand(Guid DepartmentId, string Code, string Name, int Headcount, string? Description)
    : ICommand<PositionDto>;

[RequirePermission(OrganizationPermissions.Position.Update)]
public sealed record UpdatePositionCommand(
    Guid Id, byte[] RowVersion, Guid DepartmentId, string Code, string Name, int Headcount, string? Description)
    : ICommand<PositionDto>;

[RequirePermission(OrganizationPermissions.Position.Update)]
public sealed record ChangePositionStatusCommand(Guid Id, byte[] RowVersion, OrganizationStatus Status) : ICommand<PositionDto>;

internal sealed class CreatePositionValidator : AbstractValidator<CreatePositionCommand>
{
    public CreatePositionValidator()
    {
        RuleFor(x => x.DepartmentId).RequiredId();
        RuleFor(x => x.Code).RequiredText(30);
        RuleFor(x => x.Name).RequiredText(200);
        RuleFor(x => x.Headcount).GreaterThanOrEqualTo(0);
    }
}

internal sealed class UpdatePositionValidator : AbstractValidator<UpdatePositionCommand>
{
    public UpdatePositionValidator()
    {
        RuleFor(x => x.DepartmentId).RequiredId();
        RuleFor(x => x.Code).RequiredText(30);
        RuleFor(x => x.Name).RequiredText(200);
        RuleFor(x => x.Headcount).GreaterThanOrEqualTo(0);
    }
}

internal sealed class PositionCommandHandlers(IOrganizationDbContext db, ICurrentUser currentUser) :
    ICommandHandler<CreatePositionCommand, PositionDto>,
    ICommandHandler<UpdatePositionCommand, PositionDto>,
    ICommandHandler<ChangePositionStatusCommand, PositionDto>
{
    public async Task<Result<PositionDto>> Handle(CreatePositionCommand command, CancellationToken cancellationToken)
    {
        var code = command.Code.Trim();
        if (await db.Positions.AnyAsync(p => p.Code == code, cancellationToken)) return CommonErrors.DuplicateCode(nameof(Position), code);
        var departmentCheck = await CheckDepartmentAsync(command.DepartmentId, cancellationToken);
        if (departmentCheck.IsFailure) return departmentCheck.Error;

        var position = Position.Create(currentUser.CompanyId, command.DepartmentId, code, command.Name, command.Headcount, command.Description);
        db.Positions.Add(position);
        await db.SaveChangesAsync(cancellationToken);
        return position.ToDto();
    }

    public async Task<Result<PositionDto>> Handle(UpdatePositionCommand command, CancellationToken cancellationToken)
    {
        var position = await db.Positions.FirstOrDefaultAsync(p => p.Id == command.Id, cancellationToken);
        if (position is null) return CommonErrors.NotFound(nameof(Position));

        var version = db.CheckAndTrackVersion(position, command.RowVersion);
        if (version.IsFailure) return version.Error;

        var code = command.Code.Trim();
        if (await db.Positions.AnyAsync(p => p.Code == code && p.Id != command.Id, cancellationToken))
            return CommonErrors.DuplicateCode(nameof(Position), code);
        var departmentCheck = await CheckDepartmentAsync(command.DepartmentId, cancellationToken);
        if (departmentCheck.IsFailure) return departmentCheck.Error;

        position.Update(command.DepartmentId, code, command.Name, command.Headcount, command.Description);
        await db.SaveChangesAsync(cancellationToken);
        return position.ToDto();
    }

    /// <summary>BR-DATA-01 + FR-ORG-005: đơn vị sở hữu phải tồn tại trong công ty và đã được duyệt thành lập.</summary>
    private async Task<Result> CheckDepartmentAsync(Guid departmentId, CancellationToken cancellationToken)
    {
        var status = await db.Departments.Where(d => d.Id == departmentId).Select(d => (OrganizationStatus?)d.Status)
            .FirstOrDefaultAsync(cancellationToken);
        if (status is null) return CommonErrors.ReferenceNotFound(nameof(Department), "departmentId");
        return status == OrganizationStatus.Draft ? OrganizationErrors.DepartmentNotEstablished : Result.Success();
    }

    public async Task<Result<PositionDto>> Handle(ChangePositionStatusCommand command, CancellationToken cancellationToken)
    {
        var position = await db.Positions.FirstOrDefaultAsync(p => p.Id == command.Id, cancellationToken);
        if (position is null) return CommonErrors.NotFound(nameof(Position));

        var version = db.CheckAndTrackVersion(position, command.RowVersion);
        if (version.IsFailure) return version.Error;

        position.ChangeStatus(command.Status);
        await db.SaveChangesAsync(cancellationToken);
        return position.ToDto();
    }
}
