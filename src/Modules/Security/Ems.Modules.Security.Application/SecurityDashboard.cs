using Ems.BuildingBlocks.Application.Dashboard;
using Ems.BuildingBlocks.Application.Security;
using Ems.Modules.Security.Application.Abstractions;
using Ems.Modules.Security.Domain;
using Microsoft.EntityFrameworkCore;

namespace Ems.Modules.Security.Application;

/// <summary>Trang tổng quan – IAM: tài khoản đang khóa.</summary>
internal sealed class SecurityDashboard(ISecurityDbContext db, IPermissionService permissions) : IDashboardContributor
{
    public string Module => "IAM";

    public async Task<IReadOnlyList<DashboardWidgetDto>> GetWidgetsAsync(CancellationToken cancellationToken)
    {
        if (!await permissions.HasPermissionAsync(SecurityPermissions.User.Read, cancellationToken)) return [];
        var locked = await db.Users.AsNoTracking().CountAsync(u => u.Status == UserStatus.Locked, cancellationToken);
        return [new("IAM.Users_Locked", "System", locked, DashboardSeverity.When(locked, DashboardSeverity.Info), "/iam/users?Status=Locked")];
    }
}
