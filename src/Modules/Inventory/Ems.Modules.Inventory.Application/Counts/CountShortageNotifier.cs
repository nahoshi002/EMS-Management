using Ems.Modules.Communication.Contracts;
using Ems.Modules.Inventory.Domain;
using Microsoft.EntityFrameworkCore;

namespace Ems.Modules.Inventory.Application.Counts;

/// <summary>
/// B9 (rà soát 2026-12-11): Worker nhận sự kiện <see cref="StockCountReservationShortage"/> (ghi cùng giao dịch điều chỉnh) và báo người lập giữ chỗ,
/// người lập đợt: giữ chỗ vượt tồn thực tế sau kiểm kê, liệt kê vật tư/lô và số giữ chỗ bị ảnh hưởng. Gọi lại không tạo trùng (khóa theo đợt).
/// </summary>
public sealed class CountShortageNotifier(IInventoryDbContext db, INotificationPublisher notifications)
{
    public async Task<int> NotifyAsync(StockCountReservationShortage shortage, CancellationToken cancellationToken)
    {
        if (shortage.RecipientUserIds.Count == 0 || shortage.Lines.Count == 0) return 0;
        var itemIds = shortage.Lines.Select(l => l.ItemId).Distinct().ToList();
        var codes = await db.Items.AsNoTracking().Where(i => itemIds.Contains(i.Id)).ToDictionaryAsync(i => i.Id, i => i.Code, cancellationToken);
        var detail = string.Join("; ", shortage.Lines.Select(l =>
            $"{codes.GetValueOrDefault(l.ItemId, l.ItemId.ToString())}: {l.ReservedQuantity:0.####}/{l.PhysicalQuantity:0.####} ({l.ReservationIds.Count})"));
        var count = shortage.Lines.Sum(l => l.ReservationIds.Count);
        return await notifications.PublishAsync(NotificationRequest.Localized(shortage.RecipientUserIds, "Stock_Count", shortage.StockCountId,
            () => Texts.F("Sau kiểm kê {0}, giữ chỗ vượt tồn thực tế ({1} giữ chỗ bị ảnh hưởng – giữ/tồn): {2}. Kiểm tra và trả bớt giữ chỗ.",
                shortage.Number, count, detail),
            $"INV-COUNT-SHORTAGE:{shortage.StockCountId:N}"), cancellationToken);
    }
}
