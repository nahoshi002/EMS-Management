using Ems.BuildingBlocks.Infrastructure.Persistence;
using Ems.Modules.Organization.Application.Abstractions;
using Ems.Modules.Organization.Domain.Branches;
using Ems.Modules.Organization.Domain.Companies;
using Ems.Modules.Organization.Domain.Departments;
using Ems.Modules.Organization.Domain.Positions;
using Microsoft.EntityFrameworkCore;

namespace Ems.Modules.Organization.Infrastructure.Persistence;

public sealed class OrganizationDbContext(DbContextOptions<OrganizationDbContext> options, EmsDbContextServices services)
    : EmsDbContext(options, services), IOrganizationDbContext
{
    public const string SchemaName = "Organization";

    public override string Schema => SchemaName;

    public DbSet<Company> Companies => Set<Company>();
    public DbSet<Branch> Branches => Set<Branch>();
    public DbSet<Department> Departments => Set<Department>();
    public DbSet<Position> Positions => Set<Position>();
    public DbSet<Ems.Modules.Organization.Domain.BranchManager> BranchManagers => Set<Ems.Modules.Organization.Domain.BranchManager>();
    public DbSet<Ems.Modules.Organization.Domain.PositionLeadership> PositionLeaderships => Set<Ems.Modules.Organization.Domain.PositionLeadership>();
    public DbSet<Ems.Modules.Organization.Domain.OrganizationChangePlan> OrganizationChangePlans => Set<Ems.Modules.Organization.Domain.OrganizationChangePlan>();

    protected override void ConfigureModel(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(OrganizationDbContext).Assembly);
        // Company không có Company_ID: phiên chỉ thấy công ty của mình.
        modelBuilder.Entity<Company>().HasQueryFilter(c => c.Id == CurrentCompanyId);
    }
}

public sealed class OrganizationDbContextDesignTimeFactory : DesignTimeDbContextFactoryBase<OrganizationDbContext>
{
    protected override string Schema => OrganizationDbContext.SchemaName;

    protected override OrganizationDbContext Create(DbContextOptions<OrganizationDbContext> options, EmsDbContextServices services) =>
        new(options, services);
}
