using Ems.BuildingBlocks.Application.Persistence;
using Ems.Modules.Organization.Domain.Branches;
using Ems.Modules.Organization.Domain.Companies;
using Ems.Modules.Organization.Domain.Departments;
using Ems.Modules.Organization.Domain.Positions;
using Microsoft.EntityFrameworkCore;

namespace Ems.Modules.Organization.Application.Abstractions;

/// <summary>Kho dữ liệu của ORG; mọi DbSet đã lọc theo công ty của phiên.</summary>
public interface IOrganizationDbContext : IUnitOfWork
{
    DbSet<Company> Companies { get; }
    DbSet<Branch> Branches { get; }
    DbSet<Department> Departments { get; }
    DbSet<Position> Positions { get; }

    /// <summary>Bảng mở rộng người phụ trách chi nhánh (chốt 2026-11-28).</summary>
    DbSet<Ems.Modules.Organization.Domain.BranchManager> BranchManagers { get; }
    DbSet<Ems.Modules.Organization.Domain.PositionLeadership> PositionLeaderships { get; }

    /// <summary>C4 (chốt 2026-12-12): phương án thay đổi đơn vị đang có (bảng mở rộng).</summary>
    DbSet<Ems.Modules.Organization.Domain.OrganizationChangePlan> OrganizationChangePlans { get; }
}
