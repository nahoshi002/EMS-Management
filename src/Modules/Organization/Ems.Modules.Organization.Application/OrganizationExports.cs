using Ems.BuildingBlocks.Application.Exports;
using Ems.BuildingBlocks.Application.Paging;
using Ems.Modules.Organization.Application.Abstractions;
using Ems.Modules.Organization.Domain;
using Ems.Modules.Organization.Domain.Departments;
using Ems.Modules.Organization.Domain.Positions;
using Ems.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace Ems.Modules.Organization.Application;

// FR-SYS-006 xuất theo quyền: cùng quyền đọc và bộ lọc với API danh sách của ORG (dữ liệu ORG xem toàn công ty). Cột theo sổ 06.

internal sealed class DepartmentExportHandler(IOrganizationDbContext db) : IExportHandler
{
    public string ExportType => nameof(Department);

    public string RequiredPermission => OrganizationPermissions.Department.Read;

    public bool SupportsColumnFilters => true;

    public IReadOnlyList<string> Filters { get; } = ["Search", "Status", "Branch_ID", "Effective_On"];

    public async Task<Result<ExportTable>> ExportAsync(ExportFilters filters, int maxRows, CancellationToken cancellationToken = default)
    {
        var status = filters.Enum<OrganizationStatus>("Status");
        var on = filters.Date("Effective_On");
        var branch = filters.Guid("Branch_ID");
        if (status.IsFailure) return status.Error;
        if (on.IsFailure) return on.Error;
        if (branch.IsFailure) return branch.Error;
        var search = filters.Text("Search");
        var day = on.Value ?? default;

        var columns = db.Departments.AsNoTracking().ApplyFilters(filters.Columns, Departments.ListDepartmentsHandler.Sort);
        if (columns.IsFailure) return columns.Error;
        var rows = await columns.Value
            .WhereIf(search is not null, d => d.Code.Contains(search!) || d.Name.Contains(search!))
            .WhereIf(status.Value.HasValue, d => d.Status == status.Value)
            .WhereIf(branch.Value.HasValue, d => d.BranchId == branch.Value)
            .WhereIf(on.Value.HasValue, d => d.EffectiveFrom <= day && (d.EffectiveTo == null || d.EffectiveTo > day))
            .OrderBy(d => d.Code).Take(maxRows + 1)
            .Select(d => new { d.Code, d.Name, d.ParentDepartmentId, d.EffectiveFrom, d.EffectiveTo, d.ManagerEmployeeId, d.Status })
            .ToListAsync(cancellationToken);

        var parentIds = rows.Where(r => r.ParentDepartmentId != null).Select(r => r.ParentDepartmentId!.Value).Distinct().ToList();
        var parentCodes = await db.Departments.AsNoTracking().Where(d => parentIds.Contains(d.Id))
            .ToDictionaryAsync(d => d.Id, d => d.Code, cancellationToken);

        return new ExportTable(
            ["Department_Code", "Department_Name", "Parent_Department_Code", "Department_Effective_From", "Department_Effective_To",
                "Manager_Employee_ID", "Department_Status"],
            rows.Select(r => (IReadOnlyList<string?>)
            [
                r.Code, r.Name, r.ParentDepartmentId is { } p ? parentCodes.GetValueOrDefault(p) : null,
                ExportFilters.Format(r.EffectiveFrom), ExportFilters.Format(r.EffectiveTo), r.ManagerEmployeeId?.ToString(), r.Status.ToString(),
            ]).ToList());
    }
}

internal sealed class PositionExportHandler(IOrganizationDbContext db) : IExportHandler
{
    public string ExportType => nameof(Position);

    public string RequiredPermission => OrganizationPermissions.Position.Read;

    public bool SupportsColumnFilters => true;

    public IReadOnlyList<string> Filters { get; } = ["Search", "Status", "Department_ID"];

    public async Task<Result<ExportTable>> ExportAsync(ExportFilters filters, int maxRows, CancellationToken cancellationToken = default)
    {
        var status = filters.Enum<OrganizationStatus>("Status");
        var department = filters.Guid("Department_ID");
        if (status.IsFailure) return status.Error;
        if (department.IsFailure) return department.Error;
        var search = filters.Text("Search");

        var columns = db.Positions.AsNoTracking().ApplyFilters(filters.Columns, Positions.ListPositionsHandler.Sort);
        if (columns.IsFailure) return columns.Error;
        var rows = await (from p in columns.Value
                          join d in db.Departments.AsNoTracking() on p.DepartmentId equals d.Id
                          select new { p, DepartmentCode = d.Code })
            .WhereIf(search is not null, x => x.p.Code.Contains(search!) || x.p.Name.Contains(search!))
            .WhereIf(status.Value.HasValue, x => x.p.Status == status.Value)
            .WhereIf(department.Value.HasValue, x => x.p.DepartmentId == department.Value)
            .OrderBy(x => x.p.Code).Take(maxRows + 1)
            .Select(x => new { x.p.Code, x.p.Name, x.DepartmentCode, x.p.Headcount, x.p.Description, x.p.Status })
            .ToListAsync(cancellationToken);

        return new ExportTable(
            ["Position_Code", "Position_Name", "Department_Code", "Position_Headcount", "Position_Description", "Position_Status"],
            rows.Select(r => (IReadOnlyList<string?>)
                [r.Code, r.Name, r.DepartmentCode, r.Headcount.ToString(), r.Description, r.Status.ToString()]).ToList());
    }
}
