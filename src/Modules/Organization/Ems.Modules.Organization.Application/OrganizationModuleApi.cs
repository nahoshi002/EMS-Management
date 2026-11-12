using Ems.Modules.Organization.Application.Abstractions;
using Ems.Modules.Organization.Contracts;
using Ems.Modules.Organization.Domain;
using Microsoft.EntityFrameworkCore;

namespace Ems.Modules.Organization.Application;

internal sealed class OrganizationModuleApi(IOrganizationDbContext db) : IOrganizationModuleApi
{
    /// <summary>Phương án thành lập chưa duyệt (Draft) không được dùng cho phân công, phạm vi quyền (FR-ORG-005).</summary>
    public Task<bool> DepartmentExistsAsync(Guid departmentId, CancellationToken cancellationToken = default) =>
        db.Departments.AnyAsync(d => d.Id == departmentId && d.Status != OrganizationStatus.Draft, cancellationToken);

    public Task<bool> PositionExistsAsync(Guid positionId, CancellationToken cancellationToken = default) =>
        db.Positions.AnyAsync(p => p.Id == positionId, cancellationToken);

    public Task<Guid?> GetDepartmentManagerEmployeeIdAsync(Guid departmentId, CancellationToken cancellationToken = default) =>
        db.Departments.AsNoTracking().Where(d => d.Id == departmentId && d.Status == OrganizationStatus.Active)
            .Select(d => d.ManagerEmployeeId).FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyDictionary<Guid, DepartmentInfo>> GetDepartmentsAsync(IReadOnlyCollection<Guid> departmentIds,
        CancellationToken cancellationToken = default) =>
        await db.Departments.AsNoTracking().Where(d => departmentIds.Contains(d.Id))
            .Select(d => new DepartmentInfo(d.Id, d.Code, d.Name))
            .ToDictionaryAsync(d => d.Id, cancellationToken);

    public Task<Guid?> FindActiveCompanyIdAsync(string companyCode, CancellationToken cancellationToken = default)
    {
        var code = companyCode.Trim();
        // Chưa có phiên nên phải bỏ bộ lọc công ty; chỉ trả Id.
        return db.Companies.IgnoreQueryFilters()
            .Where(c => c.Code == code && c.Status == OrganizationStatus.Active)
            .Select(c => (Guid?)c.Id)
            .FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<IReadOnlyDictionary<Guid, PositionInfo>> GetPositionsAsync(IReadOnlyCollection<Guid> positionIds,
        CancellationToken cancellationToken = default) =>
        await db.Positions.AsNoTracking().Where(p => positionIds.Contains(p.Id))
            .Select(p => new PositionInfo(p.Id, p.Code, p.Name, p.DepartmentId))
            .ToDictionaryAsync(p => p.Id, cancellationToken);

    public async Task<IReadOnlyList<Guid>> GetActiveCompanyIdsAsync(CancellationToken cancellationToken = default) =>
        await db.Companies.IgnoreQueryFilters().Where(c => c.Status == OrganizationStatus.Active).Select(c => c.Id).ToListAsync(cancellationToken);
}
