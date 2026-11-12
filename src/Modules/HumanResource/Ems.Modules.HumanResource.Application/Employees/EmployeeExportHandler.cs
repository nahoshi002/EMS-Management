using Ems.BuildingBlocks.Application.Exports;
using Ems.Modules.HumanResource.Domain;
using Ems.SharedKernel.Results;
using Ems.SharedKernel.Time;
using Microsoft.EntityFrameworkCore;

namespace Ems.Modules.HumanResource.Application.Employees;

/// <summary>
/// Xuất hồ sơ nhân viên (FR-SYS-006): cùng phạm vi và bộ lọc với API-HR-01; cột = cột mẫu nhập "Employee" để nạp lại được.
/// Số định danh (FR-IAM-005): chỉ có cột khi người xuất có HR.Employee.Identity, và chỉ điền cho hồ sơ trong phạm vi của quyền đó.
/// </summary>
internal sealed class EmployeeExportHandler(IHumanResourceDbContext db, EmployeeAccess access, TimeProvider clock) : IExportHandler
{
    public string ExportType => nameof(Employee);

    public string RequiredPermission => HumanResourcePermissions.Employee.Read;

    public IReadOnlyList<string> Filters { get; } = ["Search", "Status", "Department_ID", "Effective_On"];

    public async Task<Result<ExportTable>> ExportAsync(ExportFilters filters, int maxRows, CancellationToken cancellationToken = default)
    {
        var status = filters.Enum<EmployeeStatus>("Status");
        var department = filters.Guid("Department_ID");
        var on = filters.Date("Effective_On");
        if (status.IsFailure) return status.Error;
        if (department.IsFailure) return department.Error;
        if (on.IsFailure) return on.Error;

        var visible = await access.VisibleAsync(HumanResourcePermissions.Employee.Read, cancellationToken);
        var rows = await EmployeeListFilter.Apply(visible.AsNoTracking(), db.EmployeeAssignments, filters.Text("Search"), status.Value,
                department.Value, on.Value ?? clock.GetLocalToday())
            .OrderBy(e => e.Code)
            .Take(maxRows + 1)
            .Select(e => new { e.Id, e.Code, e.Name, e.BirthDate, e.Email, e.Phone, e.IdentityNumber, e.HireDate })
            .ToListAsync(cancellationToken);

        var canSeeIdentity = await access.CanTouchIdentityAsync(cancellationToken);
        HashSet<Guid> identityAllowed = canSeeIdentity
            ? await access.IdentityVisibleAsync(rows.Where(r => r.IdentityNumber is not null).Select(r => r.Id).ToList(), cancellationToken)
            : [];

        var columns = new List<string> { "Employee_Code", "Employee_Name", "Employee_Birth_Date", "Employee_Email", "Employee_Phone" };
        if (canSeeIdentity) columns.Add("Employee_Identity_Number");
        columns.Add("Employee_Hire_Date");

        var data = rows.Select(r =>
        {
            var row = new List<string?> { r.Code, r.Name, ExportFilters.Format(r.BirthDate), r.Email, r.Phone };
            if (canSeeIdentity) row.Add(identityAllowed.Contains(r.Id) ? r.IdentityNumber : null);
            row.Add(ExportFilters.Format(r.HireDate));
            return (IReadOnlyList<string?>)row;
        }).ToList();

        return new ExportTable(columns, data);
    }
}
