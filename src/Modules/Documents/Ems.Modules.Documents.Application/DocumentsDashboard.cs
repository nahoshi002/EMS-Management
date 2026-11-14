using Ems.BuildingBlocks.Application.Dashboard;
using Ems.BuildingBlocks.Application.Security;
using Ems.Modules.Documents.Domain;
using Microsoft.EntityFrameworkCore;

namespace Ems.Modules.Documents.Application;

/// <summary>Trang tổng quan – DOC: văn bản đã soát/ký chưa phát hành (trong phạm vi văn bản được xem).</summary>
internal sealed class DocumentsDashboard(IPermissionService permissions, DocumentAccess access) : IDashboardContributor
{
    public string Module => "DOC";

    public async Task<IReadOnlyList<DashboardWidgetDto>> GetWidgetsAsync(CancellationToken cancellationToken)
    {
        if (!await permissions.HasPermissionAsync(DocumentPermissions.Read, cancellationToken)) return [];
        var waiting = await (await access.VisibleAsync(DocumentPermissions.Read, cancellationToken)).AsNoTracking()
            .CountAsync(d => d.Status == DocumentStatus.Reviewed || d.Status == DocumentStatus.Signed, cancellationToken);
        return [new("DOC.Documents_Unpublished", "Document", waiting, DashboardSeverity.When(waiting, DashboardSeverity.Info), "/doc/documents")];
    }
}
