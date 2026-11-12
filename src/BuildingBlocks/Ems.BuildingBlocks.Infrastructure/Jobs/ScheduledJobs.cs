using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Ems.BuildingBlocks.Infrastructure.Jobs;

/// <summary>
/// Tác vụ định kỳ của một phân hệ (vd nhắc hạn giấy thiết bị FR-EQC-011). Chỉ Worker chạy (<see cref="ScheduledJobRunner"/>).
/// Tác vụ PHẢI idempotent và an toàn khi hai Worker cùng chạy: chống trùng bằng khóa duy nhất nghiệp vụ, không bằng khóa tiến trình.
/// Tác vụ nhắc việc không phải nguồn quyết định quyền (BR-EQC-07).
/// </summary>
public interface IScheduledJob
{
    string Name { get; }

    TimeSpan Interval { get; }

    Task RunAsync(CancellationToken cancellationToken);
}

/// <summary>Vòng lặp Worker: chạy từng tác vụ định kỳ theo chu kỳ của nó, mỗi lần một scope mới; lỗi được ghi log, không dừng Worker.</summary>
public sealed class ScheduledJobRunner(IServiceScopeFactory scopeFactory, TimeProvider clock, ILogger<ScheduledJobRunner> logger) : BackgroundService
{
    private static readonly TimeSpan Tick = TimeSpan.FromSeconds(30);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var lastRun = new Dictionary<string, DateTimeOffset>();
        using var timer = new PeriodicTimer(Tick, clock);
        do
        {
            IReadOnlyList<(string Name, TimeSpan Interval)> jobs;
            using (var scope = scopeFactory.CreateScope())
                jobs = scope.ServiceProvider.GetServices<IScheduledJob>().Select(j => (j.Name, j.Interval)).ToList();

            foreach (var (name, interval) in jobs)
            {
                var now = clock.GetUtcNow();
                if (lastRun.TryGetValue(name, out var last) && now - last < interval) continue;
                lastRun[name] = now;
                try
                {
                    using var scope = scopeFactory.CreateScope();
                    var job = scope.ServiceProvider.GetServices<IScheduledJob>().First(j => j.Name == name);
                    await job.RunAsync(stoppingToken);
                }
                catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
                {
                    logger.LogError(ex, "Tác vụ định kỳ {Job} lỗi.", name);
                }
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
