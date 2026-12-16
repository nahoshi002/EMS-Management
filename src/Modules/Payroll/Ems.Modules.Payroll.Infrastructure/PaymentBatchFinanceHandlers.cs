using Ems.BuildingBlocks.Infrastructure.Outbox;
using Ems.Modules.Payroll.Application.Periods;
using Ems.Modules.Payroll.Domain;

namespace Ems.Modules.Payroll.Infrastructure;

/// <summary>Worker (chốt C5): lô chi lương đã lập → đề nghị chi nháp bên FIN, ngoài transaction PAY (quy tắc 8); idempotent theo mã lô.</summary>
internal sealed class PaymentBatchRequestedHandler(PaymentBatchFinanceSync sync) : IOutboxMessageHandler
{
    private sealed record Payload(Guid BatchId);

    public string EventType => nameof(PaymentBatchRequested);

    public async Task<OutboxHandleResult> HandleAsync(ClaimedOutboxEvent message, CancellationToken cancellationToken)
    {
        var data = message.ReadData<Payload>();
        if (data is null) return OutboxHandleResult.Failed;
        return await sync.RequestedAsync(data.BatchId, cancellationToken) ? OutboxHandleResult.Done : OutboxHandleResult.Retry;
    }
}

/// <summary>Worker (chốt C5): lô chi lương bị hủy → hủy đề nghị chi nháp FIN lập từ lô (nếu còn hủy được).</summary>
internal sealed class PaymentBatchCancelledHandler(PaymentBatchFinanceSync sync) : IOutboxMessageHandler
{
    private sealed record Payload(Guid BatchId);

    public string EventType => nameof(PaymentBatchCancelled);

    public async Task<OutboxHandleResult> HandleAsync(ClaimedOutboxEvent message, CancellationToken cancellationToken)
    {
        var data = message.ReadData<Payload>();
        if (data is null) return OutboxHandleResult.Failed;
        return await sync.CancelledAsync(data.BatchId, cancellationToken) ? OutboxHandleResult.Done : OutboxHandleResult.Retry;
    }
}
