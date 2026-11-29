using Ems.BuildingBlocks.Infrastructure.Jobs;
using Ems.BuildingBlocks.Infrastructure.Security;
using Ems.Modules.Communication.Application.Notifications;
using Ems.Modules.Organization.Contracts;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Ems.Modules.Communication.Infrastructure;

/// <summary>Worker: dọn thông báo đã đọc quá hạn giữ (chốt 2026-11-23, mặc định 12 tháng) – từng công ty một scope.</summary>
internal sealed class NotificationRetentionJob(
    IOrganizationModuleApi organization,
    IServiceScopeFactory scopes,
    IOptions<NotificationOptions> options,
    ILogger<NotificationRetentionJob> logger) : IScheduledJob
{
    public string Name => "EML.NotificationRetention";

    public TimeSpan Interval => TimeSpan.FromHours(Math.Max(1, options.Value.RetentionIntervalHours));

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        if (!options.Value.RetentionEnabled) return;
        await scopes.ForEachCompanyAsync(await organization.GetActiveCompanyIdsAsync(cancellationToken), Name, logger, async (scope, companyId) =>
        {
            var removed = await scope.ServiceProvider.GetRequiredService<NotificationRetention>().RunAsync(cancellationToken);
            if (removed > 0)
                logger.LogInformation("Đã dọn {Count} thông báo đã đọc quá {Months} tháng của công ty {CompanyId}.", removed, options.Value.RetentionMonths,
                    companyId);
        }, cancellationToken);
    }
}
