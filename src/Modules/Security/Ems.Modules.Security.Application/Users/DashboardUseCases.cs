using Ems.BuildingBlocks.Application.Dashboard;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Security;
using Ems.SharedKernel.Results;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Ems.Modules.Security.Application.Users;

/// <summary>Trang tổng quan: <paramref name="FailedModules"/> = phân hệ lỗi khi tính (các phân hệ khác vẫn hiển thị).</summary>
public sealed record DashboardDto(DateTimeOffset GeneratedAt, IReadOnlyList<DashboardWidgetDto> Widgets, IReadOnlyList<string> FailedModules);

/// <summary>Trang tổng quan của người dùng hiện tại (chốt 2026-11-14): gom ô của mọi phân hệ – mỗi phân hệ tự lọc theo quyền và phạm vi.</summary>
[AllowAuthenticated]
public sealed record GetMyDashboardQuery : IQuery<DashboardDto>;

internal sealed class DashboardHandler(IEnumerable<IDashboardContributor> contributors, TimeProvider clock, ILogger<DashboardHandler> logger,
    ICurrentUser currentUser, IServiceProvider services)
    : IQueryHandler<GetMyDashboardQuery, DashboardDto>
{
    public async Task<Result<DashboardDto>> Handle(GetMyDashboardQuery query, CancellationToken cancellationToken)
    {
        // Giữ kết quả theo (công ty, người dùng) vài chục giây: trang chủ gọi mọi phân hệ và được mở lại liên tục (web + app hỏi định kỳ).
        var cache = services.GetService<IMemoryCache>();
        var seconds = services.GetService<IOptions<DashboardOptions>>()?.Value.CacheSeconds ?? 0;
        if (cache is null || seconds <= 0) return await ComputeAsync(cancellationToken);
        var key = $"dashboard:{currentUser.CompanyId:N}:{currentUser.UserId:N}";
        if (cache.TryGetValue(key, out DashboardDto? cached) && cached is not null) return cached;
        var computed = await ComputeAsync(cancellationToken);
        // Không giữ kết quả có phân hệ lỗi – lần sau tính lại.
        if (computed.FailedModules.Count == 0) cache.Set(key, computed, TimeSpan.FromSeconds(seconds));
        return computed;
    }

    private async Task<DashboardDto> ComputeAsync(CancellationToken cancellationToken)
    {
        var widgets = new List<DashboardWidgetDto>();
        var failed = new List<string>();
        // Tuần tự: các phân hệ dùng DbContext trong cùng scope (không chạy song song trên một DbContext).
        foreach (var contributor in contributors.OrderBy(c => c.Module, StringComparer.Ordinal))
        {
            try
            {
                widgets.AddRange(await contributor.GetWidgetsAsync(cancellationToken));
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Trang tổng quan: phân hệ {Module} lỗi khi tính ô.", contributor.Module);
                failed.Add(contributor.Module);
            }
        }
        return new DashboardDto(clock.GetUtcNow(), widgets, failed);
    }
}
