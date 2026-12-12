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

    /// <summary>Thời gian tối đa một bộ xử lý chạy; phải nhỏ hơn <see cref="LeaseSeconds"/> (A8) – kiểm lúc khởi động.</summary>
    public int HandlerTimeoutSeconds { get; set; } = 60;

    /// <summary>
    /// Bảng Outbox_Event không có cột đếm lần thử; giới hạn thử lại theo thời gian kể từ giờ hẹn xử lý (giờ hẹn gửi thư), hoặc lúc tạo nếu không hẹn (A7).
    /// </summary>
    public int MaxRetryWindowHours { get; set; } = 24;
}

/// <summary>
/// Kiểm cấu hình Outbox lúc khởi động (A8, SQ08): thời gian xử lý một việc phải nhỏ hơn thời gian lease – nếu không, lease hết khi bộ xử lý còn chạy và Worker
/// khác nhận lại việc (xử lý trùng). Sai cấu hình → không khởi động.
/// </summary>
public sealed class OutboxOptionsValidator : IValidateOptions<OutboxOptions>
{
    public ValidateOptionsResult Validate(string? name, OutboxOptions options)
    {
        List<string> errors = [];
        if (options.BatchSize < 1) errors.Add("Outbox:BatchSize phải lớn hơn 0.");
        if (options.LeaseSeconds < 1) errors.Add("Outbox:LeaseSeconds phải lớn hơn 0.");
        if (options.HandlerTimeoutSeconds < 1) errors.Add("Outbox:HandlerTimeoutSeconds phải lớn hơn 0.");
        if (options.HandlerTimeoutSeconds >= options.LeaseSeconds)
            errors.Add($"Outbox:HandlerTimeoutSeconds ({options.HandlerTimeoutSeconds}) phải nhỏ hơn Outbox:LeaseSeconds ({options.LeaseSeconds}).");
        if (options.MaxRetryWindowHours < 1) errors.Add("Outbox:MaxRetryWindowHours phải lớn hơn 0.");
        return errors.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(errors);
    }
}

/// <summary>Cửa sổ thử lại của một việc Outbox (A7, SQ08).</summary>
public static class OutboxRetryWindow
{
    /// <summary>Hết cửa sổ: quá <see cref="OutboxOptions.MaxRetryWindowHours"/> kể từ giờ hẹn xử lý (hoặc lúc tạo nếu không hẹn).</summary>
    public static bool IsExhausted(ClaimedOutboxEvent message, DateTimeOffset now, OutboxOptions settings) =>
        now - message.RetryWindowStart > TimeSpan.FromHours(settings.MaxRetryWindowHours);
}

/// <summary>
/// Vòng lặp Worker: nhận việc có lease, gọi bộ xử lý theo loại sự kiện, ghi kết quả.
/// Mỗi lời gọi ra ngoài có timeout; lỗi bất ngờ → Retry, quá cửa sổ thử lại (tính từ giờ hẹn) → Failed và báo bộ xử lý để đưa hồ sơ về trạng thái cuối.
/// Ghi kết quả chỉ khi Worker còn giữ lease (A8).
/// </summary>
public sealed class OutboxProcessor(
    IServiceScopeFactory scopeFactory,
    IOptions<OutboxOptions> options,
    TimeProvider clock,
    ILogger<OutboxProcessor> logger) : BackgroundService
{
    /// <summary>Loại sự kiện → lớp bộ xử lý (dựng một lần): mỗi việc chỉ tạo đúng bộ xử lý của nó, không tạo mọi bộ xử lý kèm cây phụ thuộc.</summary>
    private Dictionary<string, Type>? _handlerTypes;

    private OutboxOptions? _lastValid;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            // Đọc cấu hình mỗi vòng: đổi trên màn Cấu hình hệ thống áp dụng không cần khởi động lại (tối ưu 2026-11-29).
            var settings = CurrentSettings();
            var claimed = 0;
            try
            {
                claimed = await RunOnceAsync(settings, stoppingToken);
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

    /// <summary>Cấu hình đang áp dụng; bị sửa sai khi đang chạy (vd thời gian xử lý ≥ lease) → giữ cấu hình hợp lệ gần nhất và ghi lỗi.</summary>
    private OutboxOptions CurrentSettings()
    {
        try
        {
            return _lastValid = options.Value;
        }
        catch (OptionsValidationException ex) when (_lastValid is not null)
        {
            logger.LogError(ex, "Cấu hình Outbox không hợp lệ; tiếp tục dùng cấu hình hợp lệ gần nhất.");
            return _lastValid;
        }
    }

    private Dictionary<string, Type> HandlerTypes(IServiceProvider services) =>
        _handlerTypes ??= services.GetServices<IOutboxMessageHandler>()
            .GroupBy(h => h.EventType, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.First().GetType(), StringComparer.Ordinal);

    /// <summary>Nhận và xử lý một lô; trả số việc đã nhận. Công khai để kiểm thử hai Worker (A8-1) trên SQL Server thật.</summary>
    public async Task<int> RunOnceAsync(OutboxOptions settings, CancellationToken cancellationToken)
    {
        using var scope = scopeFactory.CreateScope();
        var store = scope.ServiceProvider.GetRequiredService<OutboxStore>();

        var batch = await store.ClaimAsync(settings.BatchSize, TimeSpan.FromSeconds(settings.LeaseSeconds), cancellationToken);
        if (batch.Count == 0) return 0;
        var handlerTypes = HandlerTypes(scope.ServiceProvider);

        // Sự kiện không có bộ xử lý (đa số – mọi sự kiện miền đều ghi Outbox): hoàn tất cả nhóm bằng một lệnh, không gia hạn lease từng việc.
        await store.CompleteManyAsync(batch.Where(m => !handlerTypes.ContainsKey(m.EventType)).ToList(), cancellationToken);

        foreach (var message in batch.Where(m => handlerTypes.ContainsKey(m.EventType)))
        {
            var eventType = message.EventType;
            // Việc cuối lô có thể bắt đầu sau khi lease của lô hết: gia hạn trước khi xử lý; mất lease → Worker khác đã nhận, bỏ qua.
            var held = await store.RenewLeaseAsync(message.Id, message.LeaseUntil, TimeSpan.FromSeconds(settings.LeaseSeconds), cancellationToken);
            if (held is null)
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
            if (result == OutboxHandleResult.Retry && OutboxRetryWindow.IsExhausted(message, now, settings))
            {
                result = OutboxHandleResult.Failed;
                // A7: hồ sơ nghiệp vụ không được kẹt ở trạng thái chờ thử lại (vd thư Retry_Scheduled làm đợt gửi không kết thúc).
                try
                {
                    await handler.OnRetryExhaustedAsync(message, cancellationToken);
                }
                catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
                {
                    logger.LogError(ex, "Bộ xử lý {EventType} không đưa được hồ sơ về trạng thái cuối khi hết lượt thử ({OutboxId}).", eventType, message.Id);
                }
            }

            DateTimeOffset? next = result == OutboxHandleResult.Retry ? now.AddSeconds(settings.RetryDelaySeconds) : null;
            if (!await store.CompleteAsync(message.Id, held.Value, result, next, cancellationToken))
                logger.LogWarning("Việc Outbox {OutboxId} không còn do Worker này giữ (lease hết, Worker khác đã nhận); bỏ kết quả {Result}.",
                    message.Id, result);
        }
        return batch.Count;
    }
}
