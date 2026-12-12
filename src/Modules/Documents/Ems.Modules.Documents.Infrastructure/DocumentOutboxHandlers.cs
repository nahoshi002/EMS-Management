using Ems.BuildingBlocks.Infrastructure.Outbox;
using Ems.Modules.Documents.Application.Documents;
using Ems.Modules.Documents.Domain;

namespace Ems.Modules.Documents.Infrastructure;

// B4 (rà soát luồng 2026-12-11), LN-C15: Worker tạo thông báo DOC từ sự kiện ghi cùng giao dịch nghiệp vụ. Nguồn sự kiện (Outbox_Event_Source_ID) = mã hồ sơ.
// Thông báo có khóa chống trùng → nhận lại việc (lease hết, thử lại) không báo hai lần.

/// <summary>Giao xử lý văn bản → báo người/đơn vị được giao.</summary>
public sealed class DocumentAssignedHandler(DocumentNotifier notifier) : IOutboxMessageHandler
{
    public string EventType => nameof(DocumentAssigned);

    public async Task<OutboxHandleResult> HandleAsync(ClaimedOutboxEvent message, CancellationToken cancellationToken)
    {
        await notifier.AssignedAsync(message.SourceId, cancellationToken);
        return OutboxHandleResult.Done;
    }
}

/// <summary>Yêu cầu xác nhận đã đọc → báo người phải đọc.</summary>
public sealed class DocumentReadRequestedHandler(DocumentNotifier notifier) : IOutboxMessageHandler
{
    public string EventType => nameof(DocumentReadRequested);

    public async Task<OutboxHandleResult> HandleAsync(ClaimedOutboxEvent message, CancellationToken cancellationToken)
    {
        await notifier.ReadRequestedAsync(message.SourceId, cancellationToken);
        return OutboxHandleResult.Done;
    }
}

/// <summary>Văn bản đã phát hành → báo người trong phạm vi phân phối (LN-C15).</summary>
public sealed class DocumentPublishedHandler(DocumentNotifier notifier) : IOutboxMessageHandler
{
    public string EventType => nameof(DocumentPublished);

    public async Task<OutboxHandleResult> HandleAsync(ClaimedOutboxEvent message, CancellationToken cancellationToken)
    {
        await notifier.PublishedAsync(message.SourceId, cancellationToken);
        return OutboxHandleResult.Done;
    }
}
