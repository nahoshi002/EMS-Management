using Ems.BuildingBlocks.Application.Dashboard;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Security;
using Ems.Modules.Inventory.Application.Reports;

namespace Ems.Modules.Inventory.Application;

/// <summary>Trang tổng quan – INV: cảnh báo tồn kho (hết hạn, sắp hết hạn, dưới tồn tối thiểu, chậm luân chuyển) – dùng đúng báo cáo cảnh báo trong phạm vi kho.</summary>
internal sealed class InventoryDashboard(IPermissionService permissions, ISender sender) : IDashboardContributor
{
    public string Module => "INV";

    public async Task<IReadOnlyList<DashboardWidgetDto>> GetWidgetsAsync(CancellationToken cancellationToken)
    {
        if (!await permissions.HasPermissionAsync(InventoryPermissions.ReportRead, cancellationToken)) return [];
        var report = await sender.Send(new GetStockAlertsQuery(null, null), cancellationToken);
        if (report.IsFailure) return [];
        var byKind = report.Value.Alerts.GroupBy(a => a.Kind).ToDictionary(g => g.Key, g => g.Count());
        var urgent = byKind.GetValueOrDefault("Expired") + byKind.GetValueOrDefault("Below_Minimum");
        var value = urgent + byKind.GetValueOrDefault("Near_Expiry");
        return
        [
            new("INV.Stock_Alerts", "Supply", value, urgent > 0 ? DashboardSeverity.Danger : DashboardSeverity.When(value), "/inv/stock?tab=alerts",
                Series: byKind.OrderBy(k => k.Key, StringComparer.Ordinal).Select(k => new DashboardPointDto(k.Key, k.Value)).ToList()),
        ];
    }
}
