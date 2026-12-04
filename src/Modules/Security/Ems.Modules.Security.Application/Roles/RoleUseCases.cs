using Ems.BuildingBlocks.Application.Errors;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Paging;
using Ems.BuildingBlocks.Application.Persistence;
using Ems.BuildingBlocks.Application.Security;
using Ems.BuildingBlocks.Application.Validation;
using Ems.Modules.Security.Application.Abstractions;
using Ems.Modules.Security.Contracts;
using Ems.Modules.Security.Domain;
using Ems.Modules.Security.Domain.Permissions;
using Ems.Modules.Security.Domain.Roles;
using Ems.SharedKernel.Results;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace Ems.Modules.Security.Application.Roles;

// FR-IAM-003 (vai trò theo tài nguyên và hành động), CL01 Role_Set_Permissions(), FR-IAM-008 (nhật ký cấp quyền).

[RequirePermission(SecurityPermissions.Role.Read)]
public sealed record ListRolesQuery(PageRequest Page, string? Search, RoleStatus? Status) : IQuery<PagedResult<RoleDto>>;

internal sealed class ListRolesHandler(ISecurityDbContext db) : IQueryHandler<ListRolesQuery, PagedResult<RoleDto>>
{
    private static readonly SortMap<Role> Sort = new SortMap<Role>()
        .Add("code", r => r.Code).Add("name", r => r.Name).Add("status", r => r.Status).Add("createdAt", r => r.CreatedAt)
        .Default("code");

    public Task<Result<PagedResult<RoleDto>>> Handle(ListRolesQuery query, CancellationToken cancellationToken)
    {
        var search = query.Search?.Trim();
        return db.Roles.AsNoTracking()
            .WhereIf(!string.IsNullOrEmpty(search), r => r.Code.Contains(search!) || r.Name.Contains(search!))
            .WhereIf(query.Status.HasValue, r => r.Status == query.Status)
            .ToPageAsync(query.Page, Sort, Mappings.RoleProjection, cancellationToken);
    }
}

[RequirePermission(SecurityPermissions.Role.Read)]
public sealed record GetRoleQuery(Guid Id) : IQuery<RoleDetailDto>;

internal sealed class GetRoleHandler(ISecurityDbContext db) : IQueryHandler<GetRoleQuery, RoleDetailDto>
{
    public async Task<Result<RoleDetailDto>> Handle(GetRoleQuery query, CancellationToken cancellationToken)
    {
        var role = await db.Roles.AsNoTracking().FirstOrDefaultAsync(r => r.Id == query.Id, cancellationToken);
        if (role is null) return CommonErrors.NotFound(nameof(Role));
        return await RoleDetails.LoadAsync(db, role, cancellationToken);
    }
}

[RequirePermission(SecurityPermissions.Role.Create)]
public sealed record CreateRoleCommand(string Code, string Name) : ICommand<RoleDto>;

[RequirePermission(SecurityPermissions.Role.Update)]
public sealed record UpdateRoleCommand(Guid Id, byte[] RowVersion, string Code, string Name) : ICommand<RoleDto>;

[RequirePermission(SecurityPermissions.Role.Update)]
public sealed record ChangeRoleStatusCommand(Guid Id, byte[] RowVersion, RoleStatus Status) : ICommand<RoleDto>;

/// <summary>Thay toàn bộ danh sách quyền của vai trò (PUT). Mọi thêm/bớt được ghi Audit_Log.</summary>
[RequirePermission(SecurityPermissions.Role.Update)]
public sealed record SetRolePermissionsCommand(Guid RoleId, IReadOnlyList<RolePermissionItem> Permissions) : ICommand<RoleDetailDto>;

internal sealed class CreateRoleValidator : AbstractValidator<CreateRoleCommand>
{
    public CreateRoleValidator()
    {
        RuleFor(x => x.Code).RequiredText(50);
        RuleFor(x => x.Name).RequiredText(200);
    }
}

internal sealed class UpdateRoleValidator : AbstractValidator<UpdateRoleCommand>
{
    public UpdateRoleValidator()
    {
        RuleFor(x => x.Code).RequiredText(50);
        RuleFor(x => x.Name).RequiredText(200);
    }
}

internal sealed class SetRolePermissionsValidator : AbstractValidator<SetRolePermissionsCommand>
{
    public SetRolePermissionsValidator()
    {
        RuleFor(x => x.Permissions).Cascade(CascadeMode.Stop).NotNull()
            .Must(items => items.Select(i => i.PermissionId).Distinct().Count() == items.Count)
            .WithMessage(_ => Texts.T("Danh sách quyền bị trùng."));
        RuleForEach(x => x.Permissions).ChildRules(item =>
        {
            item.RuleFor(i => i.PermissionId).NotEqual(Guid.Empty);
            item.RuleFor(i => i.ScopePolicy).Must(p => RoleScopePolicies.Accepted.Contains(p?.Trim()))
                .WithMessage(_ => Texts.T("Chính sách phạm vi chỉ nhận: Assignment (theo phân công), Department (tối đa trong đơn vị), Self (chỉ bản thân)."));
        });
    }
}

internal sealed class RoleCommandHandlers(ISecurityDbContext db, ICurrentUser currentUser, TimeProvider clock) :
    ICommandHandler<CreateRoleCommand, RoleDto>,
    ICommandHandler<UpdateRoleCommand, RoleDto>,
    ICommandHandler<ChangeRoleStatusCommand, RoleDto>,
    ICommandHandler<SetRolePermissionsCommand, RoleDetailDto>
{
    public async Task<Result<RoleDto>> Handle(CreateRoleCommand command, CancellationToken cancellationToken)
    {
        var code = command.Code.Trim();
        if (await db.Roles.AnyAsync(r => r.Code == code, cancellationToken)) return CommonErrors.DuplicateCode(nameof(Role), code);

        var role = Role.Create(currentUser.CompanyId, code, command.Name);
        db.Roles.Add(role);
        await db.SaveChangesAsync(cancellationToken);
        return role.ToDto();
    }

    public async Task<Result<RoleDto>> Handle(UpdateRoleCommand command, CancellationToken cancellationToken)
    {
        var role = await db.Roles.FirstOrDefaultAsync(r => r.Id == command.Id, cancellationToken);
        if (role is null) return CommonErrors.NotFound(nameof(Role));

        var version = db.CheckAndTrackVersion(role, command.RowVersion);
        if (version.IsFailure) return version.Error;

        var code = command.Code.Trim();
        if (await db.Roles.AnyAsync(r => r.Code == code && r.Id != command.Id, cancellationToken))
            return CommonErrors.DuplicateCode(nameof(Role), code);

        role.Update(code, command.Name);
        await db.SaveChangesAsync(cancellationToken);
        return role.ToDto();
    }

    public async Task<Result<RoleDto>> Handle(ChangeRoleStatusCommand command, CancellationToken cancellationToken)
    {
        var role = await db.Roles.FirstOrDefaultAsync(r => r.Id == command.Id, cancellationToken);
        if (role is null) return CommonErrors.NotFound(nameof(Role));

        var version = db.CheckAndTrackVersion(role, command.RowVersion);
        if (version.IsFailure) return version.Error;

        role.ChangeStatus(command.Status);
        await db.SaveChangesAsync(cancellationToken);
        return role.ToDto();
    }

    public async Task<Result<RoleDetailDto>> Handle(SetRolePermissionsCommand command, CancellationToken cancellationToken)
    {
        var role = await db.Roles.FirstOrDefaultAsync(r => r.Id == command.RoleId, cancellationToken);
        if (role is null) return CommonErrors.NotFound(nameof(Role));
        // Tách nhiệm vụ (chốt 2026-11-12): không sửa quyền của vai trò mình đang giữ (kể cả phân quyền sắp hiệu lực).
        var now = clock.GetUtcNow();
        if (await db.UserRoles.AnyAsync(ur => ur.RoleId == role.Id && ur.UserId == currentUser.UserId
                                              && (ur.EffectiveTo == null || ur.EffectiveTo > now), cancellationToken))
            return SecurityErrors.SelfGrantForbidden;

        var requested = command.Permissions.ToDictionary(p => p.PermissionId, p => p.ScopePolicy.Trim());
        var knownIds = await db.Permissions.Where(p => requested.Keys.Contains(p.Id)).Select(p => p.Id).ToListAsync(cancellationToken);
        if (knownIds.Count != requested.Count) return CommonErrors.ReferenceNotFound(nameof(Permission), "permissions");

        var existing = await db.RolePermissions.Where(rp => rp.RoleId == role.Id).ToListAsync(cancellationToken);
        foreach (var current in existing)
        {
            if (!requested.TryGetValue(current.PermissionId, out var policy)) db.RolePermissions.Remove(current);
            else if (current.ScopePolicy != policy) current.ChangeScopePolicy(policy);
        }

        var existingIds = existing.Select(e => e.PermissionId).ToHashSet();
        foreach (var (permissionId, policy) in requested.Where(r => !existingIds.Contains(r.Key)))
            db.RolePermissions.Add(RolePermission.Create(currentUser.CompanyId, role.Id, permissionId, policy));

        await db.SaveChangesAsync(cancellationToken);
        return await RoleDetails.LoadAsync(db, role, cancellationToken);
    }
}

internal static class RoleDetails
{
    public static async Task<RoleDetailDto> LoadAsync(ISecurityDbContext db, Role role, CancellationToken cancellationToken)
    {
        var permissions = await (from rp in db.RolePermissions.AsNoTracking()
                                 join p in db.Permissions.AsNoTracking() on rp.PermissionId equals p.Id
                                 where rp.RoleId == role.Id
                                 orderby p.Code
                                 select new RolePermissionDto(p.Id, p.Code, rp.ScopePolicy))
            .ToListAsync(cancellationToken);

        return new RoleDetailDto(role.Id, role.Code, role.Name, role.Status.ToString(), permissions,
            role.CreatedAt, role.UpdatedAt, Convert.ToBase64String(role.RowVersion));
    }
}

[RequirePermission(SecurityPermissions.Permission.Read)]
public sealed record ListPermissionsQuery(string? Resource) : IQuery<IReadOnlyList<PermissionDto>>;

internal sealed class ListPermissionsHandler(ISecurityDbContext db, Services.PermissionDirectory directory) : IQueryHandler<ListPermissionsQuery, IReadOnlyList<PermissionDto>>
{
    public async Task<Result<IReadOnlyList<PermissionDto>>> Handle(ListPermissionsQuery query, CancellationToken cancellationToken)
    {
        var items = await db.Permissions.AsNoTracking()
            .WhereIf(!string.IsNullOrWhiteSpace(query.Resource), p => p.Resource == query.Resource)
            .OrderBy(p => p.Code)
            .Select(Mappings.PermissionProjection)
            .ToListAsync(cancellationToken);
        return Result.Success<IReadOnlyList<PermissionDto>>(items.Select(directory.Enrich).ToList());
    }
}
