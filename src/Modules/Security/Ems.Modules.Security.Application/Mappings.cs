using System.Linq.Expressions;
using Ems.Modules.Security.Contracts;
using Ems.Modules.Security.Domain.Permissions;
using Ems.Modules.Security.Domain.Roles;
using Ems.Modules.Security.Domain.Users;

namespace Ems.Modules.Security.Application;

internal static class Mappings
{
    public static readonly Expression<Func<User, UserDto>> UserProjection = u => new UserDto(
        u.Id, u.LoginName, u.Type.ToString(), u.Status.ToString(), u.EmployeeId, u.IdentitySubject,
        u.CreatedAt, u.UpdatedAt, Convert.ToBase64String(u.RowVersion));

    public static readonly Expression<Func<Role, RoleDto>> RoleProjection = r => new RoleDto(
        r.Id, r.Code, r.Name, r.Status.ToString(), r.CreatedAt, r.UpdatedAt, Convert.ToBase64String(r.RowVersion));

    public static readonly Expression<Func<Permission, PermissionDto>> PermissionProjection = p => new PermissionDto(
        p.Id, p.Code, p.Resource, p.Action, p.SensitiveField, "", "", "", false, false, false);

    private static readonly Func<User, UserDto> UserCompiled = UserProjection.Compile();
    private static readonly Func<Role, RoleDto> RoleCompiled = RoleProjection.Compile();

    public static UserDto ToDto(this User user) => UserCompiled(user);
    public static RoleDto ToDto(this Role role) => RoleCompiled(role);

    public static UserRoleDto ToDto(this UserRole userRole, string roleCode, DateTimeOffset now) => new(
        userRole.Id, userRole.UserId, userRole.RoleId, roleCode, userRole.ScopeType.ToString(), userRole.ScopeId,
        userRole.EffectiveFrom, userRole.EffectiveTo, userRole.IsEffectiveAt(now), Convert.ToBase64String(userRole.RowVersion));
}
