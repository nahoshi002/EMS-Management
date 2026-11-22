using Ems.BuildingBlocks.Application;
using Ems.BuildingBlocks.Application.Imports;
using Ems.BuildingBlocks.Application.Security;
using Ems.BuildingBlocks.Application.Workflow;
using Ems.Modules.HumanResource.Contracts;
using Ems.Modules.Payroll.Application.Periods;
using Ems.Modules.Payroll.Application.Policies;
using Ems.Modules.Payroll.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Ems.Modules.Payroll.Application;

/// <summary>
/// Nhập khoản phát sinh của kỳ lương qua Import_Batch (FR-PAY-003 "các khoản phát sinh"): Payroll_Period_Code, Employee_Code, mã khoản, số tiền
/// (âm = khấu trừ). Mỗi nhân viên trong tệp được thay toàn bộ khoản của kỳ nháp đó.
/// </summary>
internal sealed class PayrollItemImportHandler(IPayrollDbContext db, IHumanResourceModuleApi humanResource, PayAccess access, ICurrentUser currentUser)
    : IImportHandler
{
    private const string Period = "Payroll_Period_Code";
    private const string Employee = "Employee_Code";
    private const string Code = "Item_Code";
    private const string Amount = "Item_Amount";
    private const string Note = "Item_Note";

    public string ImportType => "Payroll_Item";

    public string RequiredPermission => PayrollPermissions.PeriodManage;

    public IReadOnlyList<ImportColumn> Columns { get; } =
    [
        new(Period, true, "Mã bảng lương (đang nháp)"),
        new(Employee, true, "Mã nhân viên"),
        new(Code, true, "Mã khoản, vd THUONG, KT_KHAC"),
        new(Amount, true, "Số tiền; âm = khấu trừ (dấu chấm thập phân)"),
        new(Note, false, "Ghi chú"),
    ];

    public async Task<IReadOnlyList<ImportRowResult>> ValidateAsync(IReadOnlyList<ImportRow> rows, CancellationToken cancellationToken = default) =>
        (await CheckAsync(rows, cancellationToken)).Select(r => r.Result).ToList();

    public async Task<IReadOnlyList<ImportRowResult>> ImportAsync(IReadOnlyList<ImportRow> rows, CancellationToken cancellationToken = default)
    {
        var checkedRows = await CheckAsync(rows, cancellationToken);
        foreach (var group in checkedRows.Where(r => r.Result.IsValid).GroupBy(r => (r.Period!.Id, r.EmployeeId)))
        {
            var line = await db.PayrollLines.FirstOrDefaultAsync(l => l.PayrollPeriodId == group.Key.Id && l.EmployeeId == group.Key.EmployeeId, cancellationToken);
            if (line is null)
            {
                line = PayrollLine.Create(currentUser.CompanyId, group.Key.Id, group.Key.EmployeeId);
                db.PayrollLines.Add(line);
            }
            line.SetItems(group.Select(r => r.Item!).ToList());
            db.LockForUpdate(group.First().Period!);
        }
        await db.SaveChangesAsync(cancellationToken);
        return checkedRows.Select(r => r.Result).ToList();
    }

    private async Task<List<(ImportRowResult Result, PayrollPeriod? Period, Guid EmployeeId, PayrollItem? Item)>> CheckAsync(
        IReadOnlyList<ImportRow> rows, CancellationToken cancellationToken)
    {
        var codes = rows.Select(r => r[Employee]).OfType<string>().Distinct().ToList();
        var employees = await humanResource.FindEmployeeIdsByCodesAsync(codes, cancellationToken);
        var allowed = await access.EmployeesAsync(PayrollPermissions.PeriodManage, cancellationToken);
        var periodCodes = rows.Select(r => r[Period]).OfType<string>().Distinct().ToList();
        var periods = await db.PayrollPeriods.Where(p => periodCodes.Contains(p.Code)).ToListAsync(cancellationToken);
        var output = new List<(ImportRowResult, PayrollPeriod?, Guid, PayrollItem?)>();
        foreach (var row in rows)
        {
            var errors = new List<string>();
            var period = periods.FirstOrDefault(p => p.Code == row[Period]);
            if (period is null) errors.Add($"Không có bảng lương '{row[Period]}'.");
            else if (!period.IsDraft) errors.Add("Bảng lương đã duyệt: dùng điều chỉnh (FR-PAY-005).");
            Guid employee = default;
            if (row[Employee] is null || !employees.TryGetValue(row[Employee]!, out employee)) errors.Add($"Không có nhân viên '{row[Employee]}'.");
            else if (allowed is not null && !allowed.Contains(employee)) errors.Add("Nhân viên ngoài phạm vi quyền.");
            if (string.IsNullOrWhiteSpace(row[Code]) || row[Code]!.Length > 30) errors.Add("Thiếu mã khoản hoặc quá 30 ký tự.");
            if (!decimal.TryParse(row[Amount], System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out var amount))
                errors.Add("Số tiền không hợp lệ.");
            output.Add(errors.Count > 0
                ? (new ImportRowResult(row.LineNumber, errors), null, default, null)
                : (ImportRowResult.Ok(row.LineNumber), period, employee, new PayrollItem(row[Code]!.Trim().ToUpperInvariant(), amount, row[Note])));
        }
        return output;
    }
}

/// <summary>Hồ sơ PAY làm nguồn liên kết đa loại (SYS Workflow_Instance): chính sách theo quyền đọc chính sách; kỳ, điều chỉnh theo quyền đọc kỳ.</summary>
internal sealed class PayrollResourceAccess(string type, string permission, Func<IPayrollDbContext, Guid, Task<bool>> exists, IPayrollDbContext db,
    IPermissionService permissions) : IResourceAccessProvider
{
    public string ResourceType => type;

    public Task<bool> ExistsAsync(Guid resourceId, CancellationToken cancellationToken = default) => exists(db, resourceId);

    public async Task<bool> CanReadAsync(Guid resourceId, CancellationToken cancellationToken = default) =>
        await permissions.HasPermissionAsync(permission, cancellationToken) && await exists(db, resourceId);
}

public static class DependencyInjection
{
    public static IServiceCollection AddPayrollApplication(this IServiceCollection services)
    {
        services.AddScoped<Ems.BuildingBlocks.Application.Dashboard.IDashboardContributor, PayrollDashboard>();
        services.AddModuleApplication(typeof(DependencyInjection).Assembly);
        services.AddScoped<PayAccess>();
        services.AddScoped<PayrollEngine>();
        services.AddScoped<IImportHandler, PayrollItemImportHandler>();

        services.AddScoped<PolicyWorkflow>();
        services.AddScoped<PeriodWorkflow>();
        services.AddScoped<AdjustmentWorkflow>();
        services.AddScoped<IWorkflowResourceProvider>(sp => sp.GetRequiredService<PolicyWorkflow>());
        services.AddScoped<IWorkflowOutcomeHandler>(sp => sp.GetRequiredService<PolicyWorkflow>());
        services.AddScoped<IWorkflowResourceProvider>(sp => sp.GetRequiredService<PeriodWorkflow>());
        services.AddScoped<IWorkflowOutcomeHandler>(sp => sp.GetRequiredService<PeriodWorkflow>());
        services.AddScoped<IWorkflowResourceProvider>(sp => sp.GetRequiredService<AdjustmentWorkflow>());
        services.AddScoped<IWorkflowOutcomeHandler>(sp => sp.GetRequiredService<AdjustmentWorkflow>());

        AddAccess(services, PolicyWorkflow.Type, PayrollPermissions.PolicyRead, (db, id) => db.SalaryPolicies.AnyAsync(p => p.Id == id));
        AddAccess(services, PeriodWorkflow.Type, PayrollPermissions.PeriodRead, (db, id) => db.PayrollPeriods.AnyAsync(p => p.Id == id));
        AddAccess(services, AdjustmentWorkflow.Type, PayrollPermissions.LineRead, (db, id) => db.PayrollAdjustments.AnyAsync(a => a.Id == id));
        return services;
    }

    private static void AddAccess(IServiceCollection services, string type, string permission, Func<IPayrollDbContext, Guid, Task<bool>> exists) =>
        services.AddScoped<IResourceAccessProvider>(sp =>
            new PayrollResourceAccess(type, permission, exists, sp.GetRequiredService<IPayrollDbContext>(), sp.GetRequiredService<IPermissionService>()));
}
