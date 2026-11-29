using Ems.BuildingBlocks.Application.Persistence;
using Ems.Modules.Security.Domain;
using Ems.Modules.Security.Domain.Permissions;
using Ems.Modules.Security.Domain.Roles;
using Ems.Modules.Security.Domain.Users;
using Microsoft.EntityFrameworkCore;

namespace Ems.Modules.Security.Application.Abstractions;

public interface ISecurityDbContext : IUnitOfWork
{
    DbSet<User> Users { get; }
    DbSet<Role> Roles { get; }
    DbSet<Permission> Permissions { get; }
    DbSet<UserRole> UserRoles { get; }
    DbSet<RolePermission> RolePermissions { get; }
    DbSet<SessionRevocation> SessionRevocations { get; }
    DbSet<Delegation> Delegations { get; }
    DbSet<UserCredential> UserCredentials { get; }
    DbSet<UserPreference> UserPreferences { get; }
}
