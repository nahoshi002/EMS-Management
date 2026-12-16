using Ems.BuildingBlocks.Infrastructure.Outbox;
using Ems.Modules.Asset.Application.Assets;
using Ems.Modules.Asset.Domain;

namespace Ems.Modules.Asset.Infrastructure;

/// <summary>C8: sự kiện PUR <c>GoodsReceiptEquipmentReceived</c> (phong bì JSON – AST không tham chiếu PUR) → hồ sơ thiết bị nháp.</summary>
public sealed class GoodsReceiptEquipmentReceivedHandler(EquipmentFromReceiptService service) : IOutboxMessageHandler
{
    public string EventType => "GoodsReceiptEquipmentReceived";

    public async Task<OutboxHandleResult> HandleAsync(ClaimedOutboxEvent message, CancellationToken cancellationToken)
    {
        var received = message.ReadData<EquipmentFromReceiptService.Received>();
        if (received is null) return OutboxHandleResult.Failed;
        await service.CreateDraftsAsync(received, cancellationToken);
        return OutboxHandleResult.Done;
    }
}

/// <summary>C10: thu hồi giấy / báo hỏng → báo người đặt lịch.</summary>
public sealed class EquipmentBookingsAffectedHandler(BookingHolderNotifier notifier) : IOutboxMessageHandler
{
    public string EventType => nameof(EquipmentBookingsAffected);

    public async Task<OutboxHandleResult> HandleAsync(ClaimedOutboxEvent message, CancellationToken cancellationToken)
    {
        var affected = message.ReadData<EquipmentBookingsAffected>();
        if (affected is null) return OutboxHandleResult.Failed;
        await notifier.NotifyAsync(affected, cancellationToken);
        return OutboxHandleResult.Done;
    }
}

/// <summary>C11: hồ sơ xử lý giấy bị từ chối → báo Quản lý thiết bị (EQM).</summary>
public sealed class RecertificationRequestedHandler(RecertificationNotifier notifier) : IOutboxMessageHandler
{
    public string EventType => nameof(RecertificationRequested);

    public async Task<OutboxHandleResult> HandleAsync(ClaimedOutboxEvent message, CancellationToken cancellationToken)
    {
        var requested = message.ReadData<RecertificationRequested>();
        if (requested is null) return OutboxHandleResult.Failed;
        await notifier.NotifyAsync(requested, cancellationToken);
        return OutboxHandleResult.Done;
    }
}
