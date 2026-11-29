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
    /// <summary>Loại sự kiện → lớp bộ xử lý (dựng một lần): mỗi việc chỉ tạo đúng bộ xử lý của nó, không tạo mọi bộ xử lý kèm cây phụ thuộc.</summary>
    private Dictionary<string, Type>? _handlerTypes;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            // Đọc cấu hình mỗi vòng: đổi trên màn Cấu hình hệ thống áp dụng không cần khởi động lại (tối ưu 2026-11-29).
            var settings = options.Value;
            var claimed = 0;
            try
            {
                claimed = await ProcessBatchAsync(settings, stoppingToken);
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogError(ex, "Lỗi khi xử lý lô Outbox.");
            }
            // Lô đầy: còn việc tồn – xử lý tiếp ngay thay vì chờ chu kỳ sau (trước đây tối đa BatchSize việc mỗi chu kỳ).
            if (claimed >= settings.BatchSize) continue;
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(Math.Max(1, settings.PollIntervalSeconds)), clock, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    private Dictionary<string, Type> HandlerTypes(IServiceProvider services) =>
        _handlerTypes ??= services.GetServices<IOutboxMessageHandler>()
            .GroupBy(h => h.EventType, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.First().GetType(), StringComparer.Ordinal);

    private async Task<int> ProcessBatchAsync(OutboxOptions settings, CancellationToken cancellationToken)
    {
        using var scope = scopeFactory.CreateScope();
        var store = scope.ServiceProvider.GetRequiredService<OutboxStore>();

        var batch = await store.ClaimAsync(settings.BatchSize, TimeSpan.FromSeconds(settings.LeaseSeconds), cancellationToken);
        if (batch.Count == 0) return 0;
        var handlerTypes = HandlerTypes(scope.ServiceProvider);

        // Sự kiện không có bộ xử lý (đa số – mọi sự kiện miền đều ghi Outbox): hoàn tất cả nhóm bằng một lệnh, không gia hạn lease từng việc.
        var unhandled = batch.Where(m => !handlerTypes.ContainsKey(m.EventType)).Select(m => m.Id).ToList();
        await store.CompleteManyAsync(unhandled, cancellationToken);

        foreach (var message in batch.Where(m => handlerTypes.ContainsKey(m.EventType)))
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
            var handler = (IOutboxMessageHandler)ActivatorUtilities.CreateInstance(messageScope.ServiceProvider, handlerTypes[eventType]);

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
        return batch.Count;
    }
}
