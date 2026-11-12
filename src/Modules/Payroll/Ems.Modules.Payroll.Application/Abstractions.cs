using Ems.SharedKernel.Results;
using Ems.BuildingBlocks.Application.Persistence;
using Ems.BuildingBlocks.Application.Security;
using Ems.Modules.HumanResource.Contracts;
using Ems.Modules.Payroll.Domain;
using Ems.Modules.Security.Contracts;
using Ems.SharedKernel.Time;
using Microsoft.EntityFrameworkCore;

namespace Ems.Modules.Payroll.Application;

public interface IPayrollDbContext : IUnitOfWork
{
    DbSet<SalaryPolicy> SalaryPolicies { get; }
    DbSet<PayrollPeriod> PayrollPeriods { get; }
    DbSet<PayrollLine> PayrollLines { get; }
    DbSet<PayrollAdjustment> PayrollAdjustments { get; }
    DbSet<PaymentBatch> PaymentBatches { get; }
}

/// <summary>
/// Mã quyền PAY – dữ liệu lương cấp riêng (ma trận sổ 06: PAY "Xem tạo sửa trình" + "Thu nhập trong phạm vi", EMP xem bản thân,
/// APP xem phục vụ duyệt, LEAD báo cáo, AUD chỉ xem; ADMIN, HR, FIN không – BR-IAM-02, UAT-X-019).
/// </summary>
public static class PayrollPermissions
{
    public const string PolicyRead = "PAY.SalaryPolicy.Read";
    public const string PolicyManage = "PAY.SalaryPolicy.Manage";
    public const string PolicySubmit = "PAY.SalaryPolicy.Submit";
    public const string PeriodRead = "PAY.PayrollPeriod.Read";

    /// <summary>Tạo kỳ, đổi chính sách, nhập khoản phát sinh, tính lương.</summary>
    public const string PeriodManage = "PAY.PayrollPeriod.Manage";

    public const string PeriodSubmit = "PAY.PayrollPeriod.Submit";

    /// <summary>API-PAY-07 khóa kỳ.</summary>
    public const string PeriodClose = "PAY.PayrollPeriod.Close";

    public const string PeriodReport = "PAY.PayrollPeriod.Report";

    /// <summary>Xem lương từng người (thu nhập trong phạm vi).</summary>
    public const string LineRead = "PAY.PayrollLine.Read";

    public const string AdjustmentCreate = "PAY.PayrollAdjustment.Create";
    public const string AdjustmentSubmit = "PAY.PayrollAdjustment.Submit";

    /// <summary>FR-PAY-007 lập lô, xuất danh sách chi, ghi kết quả.</summary>
    public const string PaymentManage = "PAY.PaymentBatch.Manage";

    /// <summary>FR-PAY-006 phiếu lương của chính mình.</summary>
    public const string PayslipRead = "PAY.Payslip.Read";
}

internal sealed class PayrollPermissionProvider : IPermissionDefinitionProvider
{
    public IEnumerable<PermissionDefinition> GetDefinitions() =>
        typeof(PayrollPermissions).GetFields().Select(f => PermissionDefinition.FromCode((string)f.GetValue(null)!));
}

/// <summary>
/// Phạm vi lương theo nhân viên ("Thu nhập trong phạm vi"): Company – mọi người; Department – nhân viên có phân công chính hôm nay tại đơn vị;
/// Self – nhân viên gắn với tài khoản; Assigned_Record – Employee_ID được giao. Null = không giới hạn.
/// </summary>
internal sealed class PayAccess(IPermissionService permissions, ICurrentUser currentUser, ISecurityModuleApi security,
    IHumanResourceModuleApi humanResource, TimeProvider clock)
{
    public async Task<IReadOnlyCollection<Guid>?> EmployeesAsync(string permissionCode, CancellationToken cancellationToken)
    {
        var scopes = await permissions.GetScopesAsync(permissionCode, cancellationToken);
        if (scopes.Any(s => s.ScopeType == ScopeTypes.Company)) return null;
        var ids = scopes.Where(s => s.ScopeType == ScopeTypes.AssignedRecord && s.ScopeId is not null).Select(s => s.ScopeId!.Value).ToHashSet();
        if (scopes.Any(s => s.ScopeType == ScopeTypes.Self) && await security.GetLinkedEmployeeIdAsync(currentUser.UserId, cancellationToken) is { } self)
            ids.Add(self);
        foreach (var department in scopes.Where(s => s.ScopeType == ScopeTypes.Department && s.ScopeId is not null).Select(s => s.ScopeId!.Value).Distinct())
            ids.UnionWith(await humanResource.GetPrimaryEmployeeIdsAsync(department, clock.GetLocalToday(), cancellationToken));
        return ids;
    }

    public async Task<bool> CanAccessAsync(string permissionCode, Guid employeeId, CancellationToken cancellationToken) =>
        await EmployeesAsync(permissionCode, cancellationToken) is not { } ids || ids.Contains(employeeId);

    /// <summary>
    /// Chốt 2026-11-12: tính kỳ (tổng toàn công ty) và lô chi trả (danh sách thực lĩnh mọi người) chỉ cho quyền phạm vi Company – như thanh toán ở FIN.
    /// </summary>
    public async Task<Result> RequireCompanyWideAsync(string permissionCode, CancellationToken cancellationToken) =>
        (await permissions.GetScopesAsync(permissionCode, cancellationToken)).Any(s => s.ScopeType == ScopeTypes.Company)
            ? Result.Success()
            : CompanyScopeRequired;

    public static readonly Error CompanyScopeRequired = Error.Forbidden("PAY_COMPANY_SCOPE_REQUIRED",
        "Tính kỳ lương và lô chi trả gồm thu nhập của toàn công ty: cần quyền phạm vi toàn công ty.");
}
