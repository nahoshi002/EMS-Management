using Ems.BuildingBlocks.Application.Dashboard;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Security;
using Ems.Modules.Finance.Application.Budgets;
using Ems.Modules.Finance.Domain;
using Ems.SharedKernel.Time;
using Microsoft.EntityFrameworkCore;

namespace Ems.Modules.Finance.Application;

/// <summary>
/// Trang tổng quan – FIN: đề nghị đã duyệt chưa chi xong (phạm vi đề nghị; quá hạn = nguy cấp), công nợ quá hạn phải thu/phải trả (chỉ phạm vi công ty, như
/// danh sách công nợ), ngân sách đang hiệu lực đã dùng (tổng − còn khả dụng) / tổng – theo báo cáo ngân sách, tiền tệ có tổng lớn nhất.
/// </summary>
internal sealed class FinanceDashboard(IFinanceDbContext db, IPermissionService permissions, FinAccess access, ISender sender, TimeProvider clock)
    : IDashboardContributor
{
    public string Module => "FIN";

    public async Task<IReadOnlyList<DashboardWidgetDto>> GetWidgetsAsync(CancellationToken cancellationToken)
    {
        var widgets = new List<DashboardWidgetDto>();
        var today = clock.GetLocalToday();
        if (await permissions.HasPermissionAsync(FinancePermissions.RequestRead, cancellationToken))
        {
            var scope = await access.RequestsAsync(FinancePermissions.RequestRead, cancellationToken);
            var employees = scope?.EmployeeIds.ToList() ?? [];
            var me = scope?.UserId ?? Guid.Empty;
            var all = scope is null;
            var unpaid = await db.FinanceRequests.AsNoTracking()
                .Where(r => r.Status == FinanceRequestStatus.Approved || r.Status == FinanceRequestStatus.Partially_Paid)
                .Where(r => all || r.CreatedByUserId == me || (r.EmployeeId != null && employees.Contains(r.EmployeeId.Value)))
                .Select(r => r.DueDate).ToListAsync(cancellationToken);
            var overdue = unpaid.Count(d => d < today);
            widgets.Add(new("FIN.Requests_Unpaid", "Finance", unpaid.Count,
                overdue > 0 ? DashboardSeverity.Danger : DashboardSeverity.When(unpaid.Count, DashboardSeverity.Info), "/fin/requests?Unpaid=true",
                Series: [new("Overdue", overdue), new("On_Time", unpaid.Count - overdue)]));
        }
        if (await permissions.HasPermissionAsync(FinancePermissions.DebtRead, cancellationToken)
            && await access.IsCompanyWideAsync(FinancePermissions.DebtRead, cancellationToken))
        {
            var overdue = await db.Debts.AsNoTracking()
                .Where(d => (d.Status == DebtStatus.Open || d.Status == DebtStatus.Partially_Settled) && d.DueDate < today)
                .GroupBy(d => d.Type).Select(g => new { g.Key, Count = g.Count() }).ToListAsync(cancellationToken);
            var total = overdue.Sum(x => x.Count);
            widgets.Add(new("FIN.Debts_Overdue", "Finance", total, DashboardSeverity.When(total, DashboardSeverity.Danger), "/fin/debts?Overdue=true",
                Series: overdue.OrderBy(x => x.Key).Select(x => new DashboardPointDto(x.Key.ToString(), x.Count)).ToList()));
        }
        if (await permissions.HasPermissionAsync(FinancePermissions.BudgetReport, cancellationToken))
        {
            var report = await sender.Send(new GetBudgetReportQuery(null), cancellationToken);
            if (report.IsSuccess)
            {
                var current = report.Value.Rows.Where(r => r.StartDate <= today && r.EndDate >= today).GroupBy(r => r.CurrencyCode)
                    .Select(g => new { Currency = g.Key, Total = g.Sum(r => r.TotalAmount), Used = g.Sum(r => r.TotalAmount - r.AvailableAmount) })
                    .OrderByDescending(x => x.Total).FirstOrDefault();
                if (current is not null && current.Total > 0)
                {
                    var ratio = current.Used / current.Total;
                    widgets.Add(new("FIN.Budget_Used", "Finance", current.Used,
                        ratio >= 1 ? DashboardSeverity.Danger : ratio >= 0.9m ? DashboardSeverity.Warning : DashboardSeverity.Ok, "/fin/budgets", current.Total,
                        Unit: current.Currency));
                }
            }
        }
        return widgets;
    }
}
