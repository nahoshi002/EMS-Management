using Ems.BuildingBlocks.Infrastructure.Security;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Ems.BuildingBlocks.Infrastructure.Outbox;

public sealed class OutboxOptions
{
    public const string SectionName = "Outbox";

    public int BatchSize { get; set; } = 20;
    public int LeaseSeconds { get; set; } = 120;
    public int PollIntervalSeconds { get; set; } = 5;
    public int RetryDelaySeconds { get; set; } = 60;
    public int HandlerTimeoutSeconds { get; set; } = 60;

    /// <summary>Bảng Outbox_Event không có cột đếm lần thử; giới hạn thử lại theo thời gian kể từ khi tạo.</summary>
    public int MaxRetryWindowHours { get; set; } = 24;
}

/// <summary>
/// Vòng lặp Worker: nhận việc có lease, gọi bộ xử lý theo loại sự kiện, ghi kết quả.
/// Mỗi lời gọi ra ngoài có timeout; lỗi bất ngờ → Retry, quá cửa sổ thử lại → Failed.
/// </summary>
public sealed class OutboxProcessor(
    IServiceScopeFactory scopeFactory,
    IOptions<OutboxOptions> options,
    TimeProvider clock,
    ILogger<OutboxProcessor> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var settings = options.Value;
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(settings.PollIntervalSeconds), clock);
        do
        {
            try
            {
                await ProcessBatchAsync(settings, stoppingToken);
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogError(ex, "Lỗi khi xử lý lô Outbox.");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    private async Task ProcessBatchAsync(OutboxOptions settings, CancellationToken cancellationToken)
    {
        using var scope = scopeFactory.CreateScope();
        var store = scope.ServiceProvider.GetRequiredService<OutboxStore>();

        var batch = await store.ClaimAsync(settings.BatchSize, TimeSpan.FromSeconds(settings.LeaseSeconds), cancellationToken);
        foreach (var message in batch)
        {
            var eventType = message.EventType;
            // Việc cuối lô có thể bắt đầu sau khi lease của cả lô hết: gia hạn trước khi xử lý; mất lease → Worker khác đã nhận, bỏ qua.
            if (!await store.RenewLeaseAsync(message.Id, TimeSpan.FromSeconds(settings.LeaseSeconds), cancellationToken))
            {
                logger.LogInformation("Mất lease việc Outbox {OutboxId}; bỏ qua để không xử lý trùng.", message.Id);
                continue;
            }

            // Mỗi việc một scope: DbContext sạch, chạy với công ty và người phát sinh sự kiện (bộ lọc Company_ID, dấu vết).
            using var messageScope = scopeFactory.CreateScope();
            messageScope.ServiceProvider.GetService<BackgroundCurrentUser>()?.RunAs(message.CompanyId, message.CreatedByUserId);
            var handler = messageScope.ServiceProvider.GetServices<IOutboxMessageHandler>().FirstOrDefault(h => h.EventType == eventType);
            if (handler is null)
            {
                logger.LogDebug("Không có bộ xử lý cho {EventType} ({OutboxId}); đánh dấu Done.", eventType, message.Id);
                await store.CompleteAsync(message.Id, OutboxHandleResult.Done, null, cancellationToken);
                continue;
            }

            OutboxHandleResult result;
            try
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                timeout.CancelAfter(TimeSpan.FromSeconds(settings.HandlerTimeoutSeconds));
                result = await handler.HandleAsync(message, timeout.Token);
            }
            catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
            {
                logger.LogWarning(ex, "Bộ xử lý {EventType} lỗi với {OutboxId}.", eventType, message.Id);
                result = OutboxHandleResult.Retry;
            }

            var now = clock.GetUtcNow();
            if (result == OutboxHandleResult.Retry && now - message.CreatedAt > TimeSpan.FromHours(settings.MaxRetryWindowHours))
                result = OutboxHandleResult.Failed;

            DateTimeOffset? next = result == OutboxHandleResult.Retry ? now.AddSeconds(settings.RetryDelaySeconds) : null;
            await store.CompleteAsync(message.Id, result, next, cancellationToken);
        }
    }
}
