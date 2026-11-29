using Ems.BuildingBlocks.Application.Dashboard;
using Ems.BuildingBlocks.Application.Paging;
using Ems.BuildingBlocks.Application.Security;
using Ems.Modules.Purchase.Domain;
using Microsoft.EntityFrameworkCore;

namespace Ems.Modules.Purchase.Application;

/// <summary>Trang tổng quan – PUR trong phạm vi (như danh sách): đề nghị mua đã duyệt chưa lập đơn, đơn mua đang chờ nhận hàng.</summary>
internal sealed class PurchaseDashboard(IPurchaseDbContext db, IPermissionService permissions, PurAccess access, ICurrentUser currentUser) : IDashboardContributor
{
    public string Module => "PUR";

    public async Task<IReadOnlyList<DashboardWidgetDto>> GetWidgetsAsync(CancellationToken cancellationToken)
    {
        var widgets = new List<DashboardWidgetDto>();
        var me = currentUser.UserId;
        if (await permissions.HasPermissionAsync(PurchasePermissions.RequestRead, cancellationToken))
        {
            var scope = await access.ScopeAsync(PurchasePermissions.RequestRead, cancellationToken);
            var departments = scope?.Departments.ToList();
            var approved = await db.PurchaseRequests.AsNoTracking()
                .WhereIf(scope is not null, r => departments!.Contains(r.DepartmentId) || r.CreatedByUserId == me)
                .Where(r => r.Status == PurchaseRequestStatus.Approved && !db.PurchaseOrders.Any(o => o.PurchaseRequestId == r.Id
                    && o.Status != PurchaseOrderStatus.Cancelled && o.Status != PurchaseOrderStatus.Superseded))
                .CountAsync(cancellationToken);
            widgets.Add(new("PUR.Requests_Awaiting_Order", "Supply", approved, DashboardSeverity.When(approved, DashboardSeverity.Info), "/pur/requests?Awaiting_Order=true"));
        }
        if (await permissions.HasPermissionAsync(PurchasePermissions.OrderRead, cancellationToken))
        {
            var scope = await access.ScopeAsync(PurchasePermissions.OrderRead, cancellationToken);
            var departments = scope?.Departments.ToList();
            var open = await db.PurchaseOrders.AsNoTracking()
                .WhereIf(scope is not null, o => o.CreatedByUserId == me
                    || db.PurchaseRequests.Any(r => r.Id == o.PurchaseRequestId && departments!.Contains(r.DepartmentId)))
                .Where(o => o.Status == PurchaseOrderStatus.Approved || o.Status == PurchaseOrderStatus.Partially_Received)
                .GroupBy(o => o.Status).Select(g => new { g.Key, Count = g.Count() }).ToListAsync(cancellationToken);
            widgets.Add(new("PUR.Orders_Awaiting_Receipt", "Supply", open.Sum(x => x.Count), DashboardSeverity.Info, "/pur/orders?Awaiting_Receipt=true",
                Series: open.OrderBy(x => x.Key).Select(x => new DashboardPointDto(x.Key.ToString(), x.Count)).ToList()));
        }
        return widgets;
    }
}
