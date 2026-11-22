using Ems.BuildingBlocks.Application.Dashboard;
using Ems.BuildingBlocks.Application.Security;
using Ems.Modules.Communication.Domain;
using Microsoft.EntityFrameworkCore;

namespace Ems.Modules.Communication.Application;

/// <summary>Trang tổng quan – EML: thông báo chưa đọc của tôi (mọi người dùng), tin SMS/Zalo gửi lỗi.</summary>
internal sealed class CommunicationDashboard(ICommunicationDbContext db, IPermissionService permissions, ICurrentUser currentUser) : IDashboardContributor
{
    public string Module => "EML";

    public async Task<IReadOnlyList<DashboardWidgetDto>> GetWidgetsAsync(CancellationToken cancellationToken)
    {
        var me = currentUser.UserId;
        var unread = await db.Notifications.AsNoTracking().CountAsync(n => n.UserId == me && n.ReadAt == null, cancellationToken);
        var widgets = new List<DashboardWidgetDto> { new("EML.My_Unread_Notifications", "Me", unread, DashboardSeverity.When(unread, DashboardSeverity.Info), "/notifications?Unread_Only=true") };
        if (await permissions.HasPermissionAsync(CommunicationPermissions.ChannelMessageRead, cancellationToken))
        {
            var failed = await db.ChannelMessages.AsNoTracking().CountAsync(m => m.Status == ChannelMessageStatus.Failed, cancellationToken);
            widgets.Add(new("EML.Channel_Failed", "Customer", failed, DashboardSeverity.When(failed, DashboardSeverity.Danger), "/eml/channel-messages?Status=Failed"));
        }
        return widgets;
    }
}
