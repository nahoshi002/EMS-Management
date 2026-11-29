using Ems.BuildingBlocks.Infrastructure.Persistence;
using Ems.Modules.Security.Application.Abstractions;
using Ems.Modules.Security.Domain;
using Ems.Modules.Security.Domain.Permissions;
using Ems.Modules.Security.Domain.Roles;
using Ems.Modules.Security.Domain.Users;
using Microsoft.EntityFrameworkCore;

namespace Ems.Modules.Security.Infrastructure.Persistence;

public sealed class SecurityDbContext(DbContextOptions<SecurityDbContext> options, EmsDbContextServices services)
    : EmsDbContext(options, services), ISecurityDbContext
{
    public const string SchemaName = "Security";

    public override string Schema => SchemaName;

    public DbSet<User> Users => Set<User>();
    public DbSet<Role> Roles => Set<Role>();
    public DbSet<Permission> Permissions => Set<Permission>();
    public DbSet<UserRole> UserRoles => Set<UserRole>();
    public DbSet<RolePermission> RolePermissions => Set<RolePermission>();
    public DbSet<SessionRevocation> SessionRevocations => Set<SessionRevocation>();
    public DbSet<Delegation> Delegations => Set<Delegation>();
    public DbSet<UserCredential> UserCredentials => Set<UserCredential>();
    public DbSet<UserPreference> UserPreferences => Set<UserPreference>();

    protected override void ConfigureModel(ModelBuilder modelBuilder) =>
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(SecurityDbContext).Assembly);
}

public sealed class SecurityDbContextDesignTimeFactory : DesignTimeDbContextFactoryBase<SecurityDbContext>
{
    protected override string Schema => SecurityDbContext.SchemaName;

    protected override SecurityDbContext Create(DbContextOptions<SecurityDbContext> options, EmsDbContextServices services) =>
        new(options, services);
}
