using Ems.BuildingBlocks.Infrastructure.Jobs;
using Ems.Modules.Organization.Application.Departments;
using Ems.Modules.Organization.Contracts;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Ems.Modules.Organization.Infrastructure;

/// <summary>Tác vụ Worker ORG (C4 – chốt 2026-12-12, AC11): áp dụng phương án thay đổi cơ cấu đã duyệt khi tới ngày hiệu lực.</summary>
internal sealed class OrganizationChangeJob(IOrganizationModuleApi organization, IServiceScopeFactory scopes, ILogger<OrganizationChangeJob> logger)
    : IScheduledJob
{
    public string Name => "ORG.OrganizationChange";

    public TimeSpan Interval => TimeSpan.FromMinutes(30);

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        await scopes.ForEachCompanyAsync(await organization.GetActiveCompanyIdsAsync(cancellationToken), Name, logger, async (scope, companyId) =>
        {
            var applied = await scope.ServiceProvider.GetRequiredService<OrganizationChangeService>().RunAsync(cancellationToken);
            if (applied > 0) logger.LogInformation("ORG công ty {CompanyId}: xử lý {Count} phương án thay đổi cơ cấu tới ngày hiệu lực.", companyId, applied);
        }, cancellationToken);
    }
}
