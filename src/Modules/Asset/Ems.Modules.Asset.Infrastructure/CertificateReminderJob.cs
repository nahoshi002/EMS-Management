using Ems.BuildingBlocks.Infrastructure.Jobs;
using Ems.BuildingBlocks.Infrastructure.Security;
using Ems.Modules.Asset.Application.Certificates;
using Ems.Modules.Organization.Contracts;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Ems.Modules.Asset.Infrastructure;

/// <summary>FR-EQC-011: tác vụ định kỳ của Worker, chạy lần lượt từng công ty đang hoạt động (mỗi công ty một scope và ngữ cảnh riêng).</summary>
internal sealed class CertificateReminderJob(
    IOrganizationModuleApi organization,
    IServiceScopeFactory scopes,
    IOptions<CertificateReminderOptions> options,
    ILogger<CertificateReminderJob> logger) : IScheduledJob
{
    public string Name => "EQC.CertificateReminder";

    public TimeSpan Interval => TimeSpan.FromMinutes(Math.Max(1, options.Value.IntervalMinutes));

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        if (!options.Value.Enabled) return;
        foreach (var companyId in await organization.GetActiveCompanyIdsAsync(cancellationToken))
        {
            using var scope = scopes.CreateScope();
            scope.ServiceProvider.GetService<BackgroundCurrentUser>()?.RunAs(companyId, null);
            var created = await scope.ServiceProvider.GetRequiredService<CertificateReminderService>().RunAsync(cancellationToken);
            if (created > 0) logger.LogInformation("Đã tạo {Count} thông báo nhắc hạn giấy thiết bị cho công ty {CompanyId}.", created, companyId);
        }
    }
}
