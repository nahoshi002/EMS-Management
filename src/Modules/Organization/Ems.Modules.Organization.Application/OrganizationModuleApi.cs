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

    public async Task<ManagerChain> GetManagerChainAsync(Guid departmentId, CancellationToken cancellationToken = default)
    {
        // Cây đơn vị của một công ty nhỏ (vài trăm dòng): đọc một lần rồi đi ngược trong bộ nhớ.
        var departments = await db.Departments.AsNoTracking()
            .Select(d => new { d.Id, d.ParentDepartmentId, d.BranchId, d.ManagerEmployeeId, d.Status })
            .ToDictionaryAsync(d => d.Id, cancellationToken);
        if (!departments.TryGetValue(departmentId, out var unit)) return new ManagerChain(null, null, null, null);

        Guid? ManagerOf(Guid id) =>
            departments.TryGetValue(id, out var d) && d.Status == OrganizationStatus.Active ? d.ManagerEmployeeId : null;

        // Chuỗi tổ tiên (cha → gốc), chặn vòng lặp phòng khi dữ liệu cũ sai.
        var ancestors = new List<Guid>();
        var visited = new HashSet<Guid> { departmentId };
        for (var current = unit.ParentDepartmentId; current is { } id && departments.ContainsKey(id) && visited.Add(id);
             current = departments[id].ParentDepartmentId)
            ancestors.Add(id);

        var parent = ancestors.Select(ManagerOf).FirstOrDefault(m => m is not null);
        var root = ancestors.Count > 0 ? ancestors[^1] : departmentId;
        var branchId = new[] { departmentId }.Concat(ancestors).Select(id => departments[id].BranchId).FirstOrDefault(b => b is not null);
        Guid? branch = null;
        if (branchId is { } b && await db.Branches.AnyAsync(x => x.Id == b && x.Status == OrganizationStatus.Active, cancellationToken))
            branch = await db.BranchManagers.AsNoTracking().Where(m => m.BranchId == b).Select(m => m.EmployeeId).FirstOrDefaultAsync(cancellationToken);

        return new ManagerChain(ManagerOf(departmentId), parent, ManagerOf(root), branch);
    }

    public async Task<DepartmentChain?> GetDepartmentChainAsync(Guid departmentId, CancellationToken cancellationToken = default)
    {
        var departments = await db.Departments.AsNoTracking()
            .Select(d => new { d.Id, d.ParentDepartmentId, d.BranchId, d.ManagerEmployeeId, d.Status })
            .ToDictionaryAsync(d => d.Id, cancellationToken);
        if (!departments.TryGetValue(departmentId, out var unit)) return null;

        // Như GetManagerChainAsync: đi ngược cây trong bộ nhớ, chặn vòng lặp; chỉ đơn vị đang hoạt động mới có lãnh đạo nhận việc.
        var ancestors = new List<Guid>();
        var visited = new HashSet<Guid> { departmentId };
        for (var current = unit.ParentDepartmentId; current is { } id && departments.ContainsKey(id) && visited.Add(id);
             current = departments[id].ParentDepartmentId)
            ancestors.Add(id);
        var root = ancestors.Count > 0 ? ancestors[^1] : departmentId;
        var managers = new[] { departmentId }.Concat(ancestors)
            .ToDictionary(id => id, id => departments[id].Status == OrganizationStatus.Active ? departments[id].ManagerEmployeeId : null);
        var activeAncestors = ancestors.Where(id => departments[id].Status == OrganizationStatus.Active).ToList();

        var branchId = new[] { departmentId }.Concat(ancestors).Select(id => departments[id].BranchId).FirstOrDefault(b => b is not null);
        Guid? branch = null;
        if (branchId is { } b && await db.Branches.AnyAsync(x => x.Id == b && x.Status == OrganizationStatus.Active, cancellationToken))
            branch = await db.BranchManagers.AsNoTracking().Where(m => m.BranchId == b).Select(m => m.EmployeeId).FirstOrDefaultAsync(cancellationToken);
        return new DepartmentChain(departmentId, activeAncestors, root, managers, branch);
    }

    public async Task<IReadOnlyList<LeadershipPosition>> GetLeadershipPositionsAsync(CancellationToken cancellationToken = default) =>
        await (from l in db.PositionLeaderships.AsNoTracking()
               join p in db.Positions.AsNoTracking() on l.PositionId equals p.Id
               where l.Role != null && p.Status == OrganizationStatus.Active
               select new LeadershipPosition(p.Id, p.DepartmentId, l.Role!)).ToListAsync(cancellationToken);
}
