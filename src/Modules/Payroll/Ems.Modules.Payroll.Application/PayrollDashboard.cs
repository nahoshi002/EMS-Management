using Ems.BuildingBlocks.Application.Dashboard;
using Ems.BuildingBlocks.Application.Security;
using Ems.Modules.Payroll.Domain;
using Microsoft.EntityFrameworkCore;

namespace Ems.Modules.Payroll.Application;

/// <summary>
/// Trang tổng quan – PAY: kỳ lương chưa hoàn tất (theo trạng thái); tổng thu nhập kỳ lương đã duyệt gần nhất – chỉ người xem dòng lương phạm vi toàn công ty
/// (dữ liệu lương nhạy cảm; ADMIN không tự có quyền này).
/// </summary>
internal sealed class PayrollDashboard(IPayrollDbContext db, IPermissionService permissions, PayAccess access) : IDashboardContributor
{
    private static readonly PayrollPeriodStatus[] Approved =
        [PayrollPeriodStatus.Approved, PayrollPeriodStatus.Payment_Requested, PayrollPeriodStatus.Partially_Paid, PayrollPeriodStatus.Paid, PayrollPeriodStatus.Closed];

    public string Module => "PAY";

    public async Task<IReadOnlyList<DashboardWidgetDto>> GetWidgetsAsync(CancellationToken cancellationToken)
    {
        var widgets = new List<DashboardWidgetDto>();
        if (await permissions.HasPermissionAsync(PayrollPermissions.PeriodRead, cancellationToken))
        {
            var open = await db.PayrollPeriods.AsNoTracking().Where(p => p.Status != PayrollPeriodStatus.Closed && p.Status != PayrollPeriodStatus.Paid)
                .GroupBy(p => p.Status).Select(g => new { g.Key, Count = g.Count() }).ToListAsync(cancellationToken);
            var total = open.Sum(x => x.Count);
            widgets.Add(new("PAY.Periods_In_Progress", "Payroll", total, DashboardSeverity.Info, "/pay/periods?In_Progress=true",
                Series: open.OrderBy(x => x.Key).Select(x => new DashboardPointDto(x.Key.ToString(), x.Count)).ToList()));
        }
        if (await permissions.HasPermissionAsync(PayrollPermissions.LineRead, cancellationToken)
            && await access.EmployeesAsync(PayrollPermissions.LineRead, cancellationToken) is null)
        {
            var latest = await db.PayrollPeriods.AsNoTracking().Where(p => Approved.Contains(p.Status)).OrderByDescending(p => p.CreatedAt)
                .Select(p => new { p.Id }).FirstOrDefaultAsync(cancellationToken);
            if (latest is not null)
            {
                var gross = await db.PayrollLines.AsNoTracking().Where(l => l.PayrollPeriodId == latest.Id).SumAsync(l => l.GrossAmount, cancellationToken);
                widgets.Add(new("PAY.Latest_Gross", "Leadership", gross, DashboardSeverity.Info, "/pay/periods"));
            }
        }
        return widgets;
    }
}
