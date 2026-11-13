using Ems.BuildingBlocks.Infrastructure.Jobs;
using Ems.BuildingBlocks.Infrastructure.Security;
using Ems.Modules.Organization.Contracts;
using Ems.Modules.Training.Application.Commitments;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Ems.Modules.Training.Infrastructure;

/// <summary>FR-TRN-006: tác vụ Worker – vi phạm cam kết khi nghỉ việc trước hạn (lập khoản hoàn trả nháp), hoàn thành khi hết hạn; từng công ty một scope.</summary>
internal sealed class CommitmentLifecycleJob(
    IOrganizationModuleApi organization,
    IServiceScopeFactory scopes,
    IOptions<CommitmentLifecycleOptions> options,
    ILogger<CommitmentLifecycleJob> logger) : IScheduledJob
{
    public string Name => "TRN.CommitmentLifecycle";

    public TimeSpan Interval => TimeSpan.FromMinutes(Math.Max(1, options.Value.IntervalMinutes));

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        if (!options.Value.Enabled) return;
        foreach (var companyId in await organization.GetActiveCompanyIdsAsync(cancellationToken))
        {
            using var scope = scopes.CreateScope();
            scope.ServiceProvider.GetService<BackgroundCurrentUser>()?.RunAs(companyId, null);
            var changed = await scope.ServiceProvider.GetRequiredService<CommitmentLifecycleService>().RunAsync(cancellationToken);
            if (changed > 0) logger.LogInformation("Đã cập nhật {Count} cam kết đào tạo cho công ty {CompanyId}.", changed, companyId);
        }
    }
}
