using Ems.BuildingBlocks.Infrastructure.Jobs;
using Ems.BuildingBlocks.Infrastructure.Security;
using Ems.Modules.Cases.Application;
using Ems.Modules.Cases.Application.Processing;
using Ems.Modules.Organization.Contracts;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Ems.Modules.Cases.Infrastructure;

/// <summary>C14 (chốt 2026-12-12, SQ10): tác vụ Worker cảnh báo sắp quá hạn và leo thang khi quá hạn SLA, lần lượt từng công ty đang hoạt động.</summary>
internal sealed class CaseSlaAlertJob(
    IOrganizationModuleApi organization,
    IServiceScopeFactory scopes,
    IOptions<CaseOptions> options,
    ILogger<CaseSlaAlertJob> logger) : IScheduledJob
{
    public string Name => "CASE.SlaAlerts";

    public TimeSpan Interval => TimeSpan.FromMinutes(Math.Max(1, options.Value.SlaAlerts.IntervalMinutes));

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        if (!options.Value.SlaAlerts.Enabled) return;
        await scopes.ForEachCompanyAsync(await organization.GetActiveCompanyIdsAsync(cancellationToken), Name, logger, async (scope, companyId) =>
        {
            var created = await scope.ServiceProvider.GetRequiredService<ICaseSlaAlerts>().RunAsync(cancellationToken);
            if (created > 0) logger.LogInformation("Đã tạo {Count} thông báo cảnh báo SLA hồ sơ cho công ty {CompanyId}.", created, companyId);
        }, cancellationToken);
    }
}
