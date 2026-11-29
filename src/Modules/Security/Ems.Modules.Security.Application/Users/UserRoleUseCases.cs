using Ems.BuildingBlocks.Application.Errors;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Persistence;
using Ems.BuildingBlocks.Application.Security;
using Ems.Modules.Organization.Contracts;
using Ems.Modules.Security.Application.Abstractions;
using Ems.Modules.Security.Contracts;
using Ems.Modules.Security.Domain;
using Ems.Modules.Security.Domain.Roles;
using Ems.Modules.Security.Domain.Users;
using Ems.SharedKernel.Results;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace Ems.Modules.Security.Application.Users;

// CL01 (User_Role), FR-IAM-004 (phạm vi dữ liệu), FR-IAM-008 (lịch sử cấp quyền giữ nguyên, thu hồi bằng Effective_To).

[RequirePermission(SecurityPermissions.UserRole.Read)]
public sealed record ListUserRolesQuery(Guid UserId, bool IncludeEnded) : IQuery<IReadOnlyList<UserRoleDto>>;

internal sealed class ListUserRolesHandler(ISecurityDbContext db, TimeProvider clock) : IQueryHandler<ListUserRolesQuery, IReadOnlyList<UserRoleDto>>
{
    public async Task<Result<IReadOnlyList<UserRoleDto>>> Handle(ListUserRolesQuery query, CancellationToken cancellationToken)
    {
        if (!await db.Users.AnyAsync(u => u.Id == query.UserId, cancellationToken)) return CommonErrors.NotFound(nameof(User));

        var now = clock.GetUtcNow();
        var rows = await (from ur in db.UserRoles.AsNoTracking()
                          join r in db.Roles.AsNoTracking() on ur.RoleId equals r.Id
                          where ur.UserId == query.UserId && (query.IncludeEnded || ur.EffectiveTo == null || ur.EffectiveTo > now)
                          orderby ur.EffectiveFrom descending
                          select new { UserRole = ur, r.Code })
            .ToListAsync(cancellationToken);

        return Result.Success<IReadOnlyList<UserRoleDto>>(rows.Select(x => x.UserRole.ToDto(x.Code, now)).ToList());
    }
}

[RequirePermission(SecurityPermissions.UserRole.Assign)]
public sealed record AssignUserRoleCommand(
    Guid UserId, Guid RoleId, string ScopeType, Guid? ScopeId, DateTimeOffset? EffectiveFrom, DateTimeOffset? EffectiveTo)
    : ICommand<UserRoleDto>;

[RequirePermission(SecurityPermissions.UserRole.Assign)]
public sealed record EndUserRoleCommand(Guid UserId, Guid UserRoleId, byte[] RowVersion) : ICommand<UserRoleDto>;

internal sealed class AssignUserRoleValidator : AbstractValidator<AssignUserRoleCommand>
{
    public AssignUserRoleValidator()
    {
        RuleFor(x => x.RoleId).NotEqual(Guid.Empty);
        RuleFor(x => x.ScopeType).IsEnumName(typeof(RoleScopeType), caseSensitive: false);
        RuleFor(x => x.EffectiveTo).GreaterThan(x => x.EffectiveFrom)
            .When(x => x.EffectiveFrom.HasValue && x.EffectiveTo.HasValue)
            .WithMessage(_ => Texts.T("Thời điểm kết thúc phải sau thời điểm bắt đầu."));
    }
}

internal sealed class UserRoleCommandHandlers(
    ISecurityDbContext db,
    ICurrentUser currentUser,
    TimeProvider clock,
    IOrganizationModuleApi organization) :
    ICommandHandler<AssignUserRoleCommand, UserRoleDto>,
    ICommandHandler<EndUserRoleCommand, UserRoleDto>
{
    public async Task<Result<UserRoleDto>> Handle(AssignUserRoleCommand command, CancellationToken cancellationToken)
    {
        if (!await db.Users.AnyAsync(u => u.Id == command.UserId, cancellationToken)) return CommonErrors.NotFound(nameof(User));
        if (command.UserId == currentUser.UserId) return SecurityErrors.SelfGrantForbidden; // tách nhiệm vụ (chốt 2026-11-12)

        var role = await db.Roles.AsNoTracking().FirstOrDefaultAsync(r => r.Id == command.RoleId, cancellationToken);
        if (role is null) return CommonErrors.ReferenceNotFound(nameof(Role), "roleId");
        if (role.Status != RoleStatus.Active) return SecurityErrors.RoleInactive;

        var scopeType = Enum.Parse<RoleScopeType>(command.ScopeType, ignoreCase: true);

        // Gọi chéo phân hệ qua hợp đồng công khai: phạm vi đơn vị phải là phòng ban cùng công ty (BR-DATA-01).
        if (scopeType == RoleScopeType.Department && command.ScopeId is { } departmentId &&
            !await organization.DepartmentExistsAsync(departmentId, cancellationToken))
            return CommonErrors.ReferenceNotFound("Department", "scopeId");

        var now = clock.GetUtcNow();
        var userRole = UserRole.Create(currentUser.CompanyId, command.UserId, command.RoleId, scopeType, command.ScopeId,
            command.EffectiveFrom ?? now, command.EffectiveTo);
        db.UserRoles.Add(userRole);
        await db.SaveChangesAsync(cancellationToken);
        return userRole.ToDto(role.Code, now);
    }

    public async Task<Result<UserRoleDto>> Handle(EndUserRoleCommand command, CancellationToken cancellationToken)
    {
        var userRole = await db.UserRoles.FirstOrDefaultAsync(
            ur => ur.Id == command.UserRoleId && ur.UserId == command.UserId, cancellationToken);
        if (userRole is null) return CommonErrors.NotFound(nameof(UserRole));

        var version = db.CheckAndTrackVersion(userRole, command.RowVersion);
        if (version.IsFailure) return version.Error;

        var now = clock.GetUtcNow();
        userRole.End(now);
        await db.SaveChangesAsync(cancellationToken);

        var roleCode = await db.Roles.Where(r => r.Id == userRole.RoleId).Select(r => r.Code).FirstAsync(cancellationToken);
        return userRole.ToDto(roleCode, now);
    }
}
