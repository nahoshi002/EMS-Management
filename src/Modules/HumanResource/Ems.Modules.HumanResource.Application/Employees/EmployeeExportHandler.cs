using Ems.BuildingBlocks.Application.Exports;
using Ems.BuildingBlocks.Application.Paging;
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

    public bool SupportsColumnFilters => true;

    public IReadOnlyList<string> Filters { get; } = ["Search", "Status", "Department_ID", "Effective_On", "Contract_Expiring_Days"];

    public async Task<Result<ExportTable>> ExportAsync(ExportFilters filters, int maxRows, CancellationToken cancellationToken = default)
    {
        var status = filters.Enum<EmployeeStatus>("Status");
        var department = filters.Guid("Department_ID");
        var on = filters.Date("Effective_On");
        if (status.IsFailure) return status.Error;
        if (department.IsFailure) return department.Error;
        if (on.IsFailure) return on.Error;
        int? contractDays = null;
        if (filters.Text("Contract_Expiring_Days") is { } daysText)
        {
            if (!int.TryParse(daysText, out var days) || days < 0)
                return Error.Validation("EXPORT_FILTER_INVALID", "Tham số Contract_Expiring_Days phải là số ngày không âm.",
                    new Dictionary<string, string[]> { ["Contract_Expiring_Days"] = ["Contract_Expiring_Days phải là số ngày không âm."] });
            contractDays = days;
        }
        var today = clock.GetLocalToday();
        var contractUntil = today.AddDays(contractDays ?? 0);

        var visible = await access.VisibleAsync(HumanResourcePermissions.Employee.Read, cancellationToken);
        var columnFilter = visible.AsNoTracking().ApplyFilters(filters.Columns, ListEmployeesHandler.Sort);
        if (columnFilter.IsFailure) return columnFilter.Error;
        var rows = await EmployeeListFilter.Apply(columnFilter.Value, db.EmployeeAssignments, filters.Text("Search"), status.Value,
                department.Value, on.Value ?? clock.GetLocalToday())
            .WhereIf(contractDays is not null, e => db.EmployeeContracts.Any(c => c.EmployeeId == e.Id && c.Status == EmployeeContractStatus.Active
                && c.EffectiveTo != null && c.EffectiveTo >= today && c.EffectiveTo <= contractUntil))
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
