using Ems.BuildingBlocks.Application.Dashboard;
using Ems.BuildingBlocks.Application.Security;
using Ems.Modules.Platform.Domain;
using Ems.Modules.Security.Contracts;
using Microsoft.EntityFrameworkCore;

namespace Ems.Modules.Platform.Application;

/// <summary>Trang tổng quan – SYS: việc chờ tôi duyệt (kể cả được ủy quyền), lô nhập chờ ghi, tin tích hợp cần xử lý.</summary>
internal sealed class PlatformDashboard(IPlatformDbContext db, IPermissionService permissions, ICurrentUser currentUser, ISecurityModuleApi security,
    Imports.ImportAccess imports, TimeProvider clock, IEnumerable<Ems.BuildingBlocks.Application.Workflow.IWorkflowResourceProvider> resources)
    : IDashboardContributor
{
    public string Module => "SYS";

    public async Task<IReadOnlyList<DashboardWidgetDto>> GetWidgetsAsync(CancellationToken cancellationToken)
    {
        var widgets = new List<DashboardWidgetDto>();
        if (await permissions.HasPermissionAsync(PlatformPermissions.Task.Decide, cancellationToken))
        {
            var me = currentUser.UserId;
            var delegators = (await security.GetEffectiveDelegationsToAsync(me, clock.GetUtcNow(), cancellationToken)).Select(g => g.FromUserId).Distinct().ToList();
            var pending = await db.WorkflowTasks.AsNoTracking()
                .CountAsync(t => t.Status == WorkflowTaskStatus.Pending && (t.AssignedUserId == me || delegators.Contains(t.AssignedUserId)), cancellationToken);
            widgets.Add(new("SYS.My_Pending_Tasks", "Me", pending, DashboardSeverity.When(pending), "/approvals"));
        }
        if (await permissions.HasPermissionAsync(PlatformPermissions.Import.Read, cancellationToken))
        {
            var waiting = await (await imports.VisibleAsync(PlatformPermissions.Import.Read, cancellationToken)).AsNoTracking()
                .CountAsync(b => b.Status == ImportBatchStatus.Validated, cancellationToken);
            widgets.Add(new("SYS.Imports_Waiting", "System", waiting, DashboardSeverity.When(waiting, DashboardSeverity.Info), "/sys/imports?Status=Validated"));
        }
        if (await permissions.HasPermissionAsync(PlatformPermissions.Integration.Read, cancellationToken))
        {
            var attention = await db.IntegrationMessages.AsNoTracking()
                .CountAsync(m => m.Status == IntegrationMessageStatus.Needs_Reconciliation || m.Status == IntegrationMessageStatus.Retry_Allowed, cancellationToken);
            widgets.Add(new("SYS.Integration_Attention", "System", attention, DashboardSeverity.When(attention, DashboardSeverity.Danger), "/sys/integration?Needs_Attention=true"));
        }
        if (await permissions.HasPermissionAsync(PlatformPermissions.Definition.Manage, cancellationToken))
        {
            // FR-SYS-002: loại hồ sơ chưa có quy trình hiệu lực – trình sẽ lỗi WORKFLOW_NO_ACTIVE_VERSION; chỉ người quản lý quy trình sửa được nên chỉ hiện cho họ.
            var missing = (await Definitions.WorkflowCoverage.ListAsync(db, resources, clock, cancellationToken)).Count(c => !c.HasActiveVersion);
            widgets.Add(new("SYS.Workflow_Missing", "System", missing, DashboardSeverity.When(missing), "/sys/workflows"));
        }
        return widgets;
    }
}
