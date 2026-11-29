using Ems.BuildingBlocks.Infrastructure.Security;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Ems.BuildingBlocks.Infrastructure.Jobs;

public static class CompanyJobs
{
    /// <summary>
    /// Chạy <paramref name="work"/> lần lượt cho từng công ty, mỗi công ty một scope và chạy dưới danh nghĩa công ty đó (bộ lọc Company_ID).
    /// Lỗi của một công ty được ghi log và KHÔNG dừng các công ty sau (tối ưu 2026-11-29 – trước đây một công ty lỗi làm bỏ sót các công ty còn lại).
    /// </summary>
    public static async Task ForEachCompanyAsync(this IServiceScopeFactory scopes, IEnumerable<Guid> companyIds, string jobName, ILogger logger,
        Func<IServiceScope, Guid, Task> work, CancellationToken cancellationToken)
    {
        foreach (var companyId in companyIds)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                using var scope = scopes.CreateScope();
                scope.ServiceProvider.GetService<BackgroundCurrentUser>()?.RunAs(companyId, null);
                await work(scope, companyId);
            }
            catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
            {
                logger.LogError(ex, "Tác vụ {Job} lỗi ở công ty {CompanyId}; tiếp tục với công ty khác.", jobName, companyId);
            }
        }
    }
}
