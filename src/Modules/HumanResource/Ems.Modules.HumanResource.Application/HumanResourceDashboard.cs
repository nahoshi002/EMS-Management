using Ems.BuildingBlocks.Application.Dashboard;
using Ems.BuildingBlocks.Application.Security;
using Ems.Modules.HumanResource.Application.Personnel;
using Ems.Modules.HumanResource.Domain;
using Microsoft.EntityFrameworkCore;

namespace Ems.Modules.HumanResource.Application;

/// <summary>
/// Trang tổng quan – HR/CER trong phạm vi quyền (cùng bộ lọc với danh sách): nhân sự đang làm (+ số vào làm 6 tháng), thử việc sắp kết thúc, yêu cầu đổi thông
/// tin chờ duyệt, hợp đồng sắp hết hạn, chứng chỉ hành nghề hết hạn / sắp hết hạn (tính theo bản hiệu lực xa nhất của mỗi người × loại).
/// </summary>
internal sealed class HumanResourceDashboard(IHumanResourceDbContext db, IPermissionService permissions, EmployeeAccess employees, PersonnelAccess access,
    ProbationReader probations) : IDashboardContributor
{
    public const int SoonDays = 30;

    public string Module => "HR";

    public async Task<IReadOnlyList<DashboardWidgetDto>> GetWidgetsAsync(CancellationToken cancellationToken)
    {
        var widgets = new List<DashboardWidgetDto>();
        var today = access.Today;
        var soon = today.AddDays(SoonDays);

        if (await permissions.HasPermissionAsync(HumanResourcePermissions.Employee.Read, cancellationToken))
        {
            var visible = (await employees.VisibleAsync(HumanResourcePermissions.Employee.Read, cancellationToken)).AsNoTracking();
            var active = await visible.CountAsync(e => e.Status == EmployeeStatus.Active, cancellationToken);
            var firstMonth = new DateOnly(today.Year, today.Month, 1).AddMonths(-5);
            var hires = await visible.Where(e => e.Status != EmployeeStatus.Draft && e.HireDate != null && e.HireDate >= firstMonth).Select(e => e.HireDate!.Value)
                .ToListAsync(cancellationToken);
            var series = Enumerable.Range(0, 6).Select(i => firstMonth.AddMonths(i))
                .Select(m => new DashboardPointDto(m.ToString("yyyy-MM"), hires.Count(h => h.Year == m.Year && h.Month == m.Month))).ToList();
            widgets.Add(new("HR.Headcount", "HR", active, DashboardSeverity.Info, "/hr/employees?Status=Active", Series: series));

            var ids = await access.EmployeeIdsAsync(HumanResourcePermissions.Employee.Read, cancellationToken);
            var changes = await db.EmployeeChangeRequests.AsNoTracking()
                .CountAsync(r => r.Status == EmployeeChangeRequestStatus.Pending_Approval && ids.Contains(r.EmployeeId), cancellationToken);
            widgets.Add(new("HR.Change_Requests_Pending", "HR", changes, DashboardSeverity.When(changes, DashboardSeverity.Info), "/hr/change-requests"));
        }

        if (await permissions.HasPermissionAsync(HumanResourcePermissions.Probation.Read, cancellationToken))
        {
            var ending = await (await probations.VisibleAsync(cancellationToken)).AsNoTracking()
                .CountAsync(p => p.Status == EmployeeProbationStatus.Ongoing && p.PlannedEndDate <= soon, cancellationToken);
            widgets.Add(new("HR.Probation_Ending", "HR", ending, DashboardSeverity.When(ending), $"/hr/probations?Ending_Within_Days={SoonDays}"));
        }

        if (await permissions.HasPermissionAsync(HumanResourcePermissions.Contract.Read, cancellationToken))
        {
            var ids = await access.EmployeeIdsAsync(HumanResourcePermissions.Contract.Read, cancellationToken);
            var expiring = await db.EmployeeContracts.AsNoTracking()
                .CountAsync(c => c.Status == EmployeeContractStatus.Active && c.EffectiveTo != null && c.EffectiveTo >= today && c.EffectiveTo <= soon
                                 && ids.Contains(c.EmployeeId), cancellationToken);
            widgets.Add(new("HR.Contracts_Expiring", "HR", expiring, DashboardSeverity.When(expiring), $"/hr/employees?Contract_Expiring_Days={SoonDays}"));
        }

        if (await permissions.HasPermissionAsync(HumanResourcePermissions.Credential.Read, cancellationToken))
        {
            // Bản hiệu lực xa nhất của mỗi (nhân viên đang làm, loại chứng chỉ) – đã gia hạn thì bản cũ hết hạn không còn tính.
            var ids = await access.EmployeeIdsAsync(HumanResourcePermissions.Credential.Read, cancellationToken);
            var me = access.Me;
            var activeEmployees = db.Employees.Where(e => e.Status == EmployeeStatus.Active).Select(e => e.Id);
            var rows = await db.EmployeeCredentials.AsNoTracking()
                .Where(c => (ids.Contains(c.EmployeeId) || c.CreatedByUserId == me) && activeEmployees.Contains(c.EmployeeId)
                            && c.VerificationStatus != EmployeeCredentialVerificationStatus.Rejected)
                .Select(c => new { c.EmployeeId, c.CredentialTypeId, c.NoExpiry, c.ValidTo }).ToListAsync(cancellationToken);
            var latest = rows.GroupBy(r => (r.EmployeeId, r.CredentialTypeId))
                .Select(g => g.Any(r => r.NoExpiry || r.ValidTo == null) ? (DateOnly?)null : g.Max(r => r.ValidTo)).Where(v => v is not null).Select(v => v!.Value).ToList();
            var expired = latest.Count(v => v < today);
            var expiring = latest.Count(v => v >= today && v <= soon);
            widgets.Add(new("CER.Credentials_Expired", "HR", expired, DashboardSeverity.When(expired, DashboardSeverity.Danger), "/cer/credentials?Expired_Only=true"));
            widgets.Add(new("CER.Credentials_Expiring", "HR", expiring, DashboardSeverity.When(expiring), $"/cer/credentials?tab=expiring&Days={SoonDays}"));
        }
        return widgets;
    }
}
