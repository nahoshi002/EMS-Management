using Ems.BuildingBlocks.Application.Errors;
using Ems.BuildingBlocks.Application.Security;
using Ems.Modules.Inventory.Contracts;
using Ems.Modules.Inventory.Domain;
using Ems.SharedKernel.Results;
using Ems.SharedKernel.Time;
using Microsoft.EntityFrameworkCore;

namespace Ems.Modules.Inventory.Application.Movements;

/// <summary>
/// Ghi sổ và đảo chứng từ kho (FR-INV-003..005, BR-INV-01). Mọi thay đổi số dư của một chứng từ nằm trong MỘT lần SaveChanges của phân hệ:
/// chuyển kho ghi cả hai vế hoặc không vế nào (UAT-059). Không tự lưu – người gọi dùng <see cref="StockLedger.SaveAsync"/>.
/// </summary>
internal sealed class MovementPoster(IInventoryDbContext db, StockLedger ledger, ICurrentUser currentUser, TimeProvider clock)
{
    /// <summary>Lập dòng nháp từ dữ liệu nhập: quy đổi về đơn vị cơ sở theo hệ số còn hiệu lực tại ngày chứng từ, xác định/tạo lô.</summary>
    public async Task<Result<List<StockMovementLine>>> BuildLinesAsync(StockMovement movement, IReadOnlyList<StockMovementLineInput> inputs,
        CancellationToken cancellationToken)
    {
        var date = EmsTime.ToLocalDate(movement.OccurredAt);
        var itemIds = inputs.Select(i => i.ItemId).Distinct().ToList();
        var items = await db.Items.AsNoTracking().Where(i => itemIds.Contains(i.Id)).ToDictionaryAsync(i => i.Id, cancellationToken);
        var lines = new List<StockMovementLine>();
        foreach (var input in inputs)
        {
            if (!items.TryGetValue(input.ItemId, out var item)) return CommonErrors.ReferenceNotFound(nameof(Item), "itemId");
            if (!item.IsActive) return InventoryErrors.ItemInactive;

            var factor = await FactorAsync(item, input.Unit, date, cancellationToken);
            if (factor.IsFailure) return factor.Error;
            var quantity = Math.Round(input.Quantity * factor.Value, 4, MidpointRounding.AwayFromZero);
            decimal? price = input.UnitPrice is { } p ? Math.Round(p / factor.Value, 4, MidpointRounding.AwayFromZero) : null;

            var lot = await ResolveLotAsync(movement.Type, item, input.StockLotId, input.LotNumber, input.ExpiryDate, input.SourceLineId, cancellationToken);
            if (lot.IsFailure) return lot.Error;
            if (item.TrackingType == ItemTrackingType.Serial && quantity != 1) return InventoryErrors.SerialQuantity;
            if (quantity <= 0) return InventoryErrors.QuantityNotPositive;

            lines.Add(StockMovementLine.Create(currentUser.CompanyId, movement.Id, item.Id, lot.Value, quantity, price, input.SourceLineId));
        }
        return lines;
    }

    /// <summary>Hệ số quy đổi về đơn vị cơ sở (1 khi trống/đúng đơn vị cơ sở) – FR-INV-001.</summary>
    public async Task<Result<decimal>> FactorAsync(Item item, string? unit, DateOnly date, CancellationToken cancellationToken)
    {
        if (item.IsBaseUnit(unit)) return 1m;
        var name = unit!.Trim();
        var conversions = await db.ItemUnitConversions.AsNoTracking().Where(c => c.ItemId == item.Id && c.Unit == name).ToListAsync(cancellationToken);
        return conversions.FirstOrDefault(c => c.Covers(date)) is { } conversion
            ? conversion.Factor
            : InventoryErrors.ConversionMissing(name);
    }

    /// <summary>Lô của dòng: theo id, theo số lô (phiếu nhận/hoàn trả tạo lô mới), hoặc lấy từ dòng xuất gốc khi hoàn trả.</summary>
    public async Task<Result<Guid?>> ResolveLotAsync(StockMovementType type, Item item, Guid? lotId, string? lotNumber, DateOnly? expiryDate,
        Guid? sourceLineId, CancellationToken cancellationToken)
    {
        if (!item.UsesLots)
            return lotId is not null || !string.IsNullOrWhiteSpace(lotNumber) ? InventoryErrors.LotNotAllowed : Result.Success<Guid?>(null);

        if (lotId is { } id)
        {
            var lot = await db.StockLots.AsNoTracking().FirstOrDefaultAsync(l => l.Id == id, cancellationToken);
            if (lot is null) return CommonErrors.ReferenceNotFound(nameof(StockLot), "stockLotId");
            return lot.ItemId == item.Id ? id : InventoryErrors.LotMismatch;
        }
        if (!string.IsNullOrWhiteSpace(lotNumber))
        {
            var number = lotNumber.Trim();
            var lot = db.StockLots.Local.FirstOrDefault(l => l.ItemId == item.Id && l.Number == number)
                      ?? await db.StockLots.FirstOrDefaultAsync(l => l.ItemId == item.Id && l.Number == number, cancellationToken);
            if (lot is null)
            {
                if (type is not (StockMovementType.Receipt or StockMovementType.Return or StockMovementType.Adjustment))
                    return CommonErrors.ReferenceNotFound(nameof(StockLot), "lotNumber");
                lot = StockLot.Create(currentUser.CompanyId, item.Id, number, expiryDate);
                db.StockLots.Add(lot);
            }
            else if (expiryDate is not null && lot.ExpiryDate != expiryDate) return InventoryErrors.LotExpiryConflict;
            return lot.Id;
        }
        if (type == StockMovementType.Return && sourceLineId is { } source
            && await db.StockMovementLines.AsNoTracking().Where(l => l.Id == source).Select(l => l.StockLotId).FirstOrDefaultAsync(cancellationToken) is { } fromIssue)
            return fromIssue;
        return InventoryErrors.LotRequired;
    }

    /// <summary>Ghi sổ phiếu nháp (nhận, xuất, hoàn trả, chuyển, điều chỉnh): cập nhật số dư, tiêu thụ giữ chỗ, rồi Posted.</summary>
    public async Task<Result> PostAsync(StockMovement movement, IReadOnlyList<StockMovementLine> allLines, CancellationToken cancellationToken)
    {
        if (!movement.IsDraft) return InventoryErrors.MovementNotDraft;
        var lines = allLines.Where(l => l.Quantity != 0).ToList();
        if (lines.Count == 0) return InventoryErrors.MovementEmpty;
        var legs = MovementLegs.Of(movement.Type, movement.WarehouseId, movement.DestinationWarehouseId);
        var warehouses = await CheckWarehousesAsync(legs.Select(l => l.WarehouseId), cancellationToken);
        if (warehouses.IsFailure) return warehouses;
        if (movement.Type != StockMovementType.Adjustment)
        {
            var counting = await ledger.CheckNotCountingAsync(legs.Select(l => l.WarehouseId), cancellationToken);
            if (counting.IsFailure) return counting;
        }

        var effects = new List<StockEffect>();
        foreach (var line in lines)
            foreach (var (warehouseId, sign) in legs)
                effects.Add(new StockEffect(warehouseId, line.ItemId, line.StockLotId, sign * line.Quantity, 0,
                    RequireUsableLot: movement.Type == StockMovementType.Issue));

        if (movement.Type == StockMovementType.Issue)
        {
            var consumed = await ConsumeReservationsAsync(movement, lines, effects, cancellationToken);
            if (consumed.IsFailure) return consumed;
        }
        if (movement.Type == StockMovementType.Return)
        {
            var returns = await CheckReturnsAsync(lines, cancellationToken);
            if (returns.IsFailure) return returns;
        }
        if (movement.Type is StockMovementType.Receipt or StockMovementType.Return or StockMovementType.Adjustment)
        {
            var serial = await CheckSerialsAsync(lines, cancellationToken);
            if (serial.IsFailure) return serial;
        }

        // Hạn dùng/khả dụng xét tại ngày muộn hơn giữa ngày chứng từ và hôm nay: lùi ngày chứng từ không xuất được lô đã hết hạn (FR-INV-004).
        var occurred = EmsTime.ToLocalDate(movement.OccurredAt);
        var today = clock.GetLocalToday();
        var applied = await ledger.ApplyAsync(effects, occurred > today ? occurred : today, movement.Type != StockMovementType.Adjustment,
            cancellationToken);
        if (applied.IsFailure) return applied;
        movement.Post();
        return Result.Success();
    }

    /// <summary>
    /// Đảo chứng từ đã ghi sổ bằng chứng từ đối ứng (Reversal) – không sửa số tồn đã ghi (FR-INV-006). Đảo phiếu nhận khi hàng đã xuất/giữ chỗ
    /// làm khả dụng âm → 409. Đảo phiếu xuất trả lại phần giữ chỗ đã tiêu thụ (nếu giữ chỗ chưa trả).
    /// </summary>
    public async Task<Result<StockMovement>> ReverseAsync(StockMovement original, Guid reversalId, CancellationToken cancellationToken)
    {
        if (original.Status != StockMovementStatus.Posted || original.Type is StockMovementType.Adjustment or StockMovementType.Reversal)
            return InventoryErrors.MovementNotReversible;
        var lines = await db.StockMovementLines.AsNoTracking().Where(l => l.StockMovementId == original.Id && l.Quantity != 0).ToListAsync(cancellationToken);
        var lineIds = lines.Select(l => (Guid?)l.Id).ToList();
        if (original.Type == StockMovementType.Issue
            && await (from l in db.StockMovementLines
                      join m in db.StockMovements on l.StockMovementId equals m.Id
                      where lineIds.Contains(l.SourceLineId) && m.Type == StockMovementType.Return && m.Status == StockMovementStatus.Posted
                      select l.Id).AnyAsync(cancellationToken))
            return InventoryErrors.MovementNotReversible; // đã hoàn trả một phần: đảo hoàn trả trước

        var legs = MovementLegs.Reversed(original.Type, original.WarehouseId, original.DestinationWarehouseId);
        var counting = await ledger.CheckNotCountingAsync(legs.Select(l => l.WarehouseId), cancellationToken);
        if (counting.IsFailure) return counting.Error;

        var reversal = StockMovement.CreateSystem(reversalId, currentUser.CompanyId, StockMovementType.Reversal, original.WarehouseId,
            original.DestinationWarehouseId, SystemNumber("DAO", original.Number, reversalId), clock.GetUtcNow());
        db.StockMovements.Add(reversal);
        var effects = new List<StockEffect>();
        foreach (var line in lines)
        {
            db.StockMovementLines.Add(StockMovementLine.Create(currentUser.CompanyId, reversal.Id, line.ItemId, line.StockLotId, line.Quantity,
                line.UnitPrice, line.Id));
            foreach (var (warehouseId, sign) in legs) effects.Add(new StockEffect(warehouseId, line.ItemId, line.StockLotId, sign * line.Quantity, 0));
        }
        if (original.Type == StockMovementType.Issue)
        {
            var reservationIds = lines.Where(l => l.SourceLineId is not null).Select(l => l.SourceLineId!.Value).Distinct().ToList();
            var reservations = await db.StockReservations.Where(r => reservationIds.Contains(r.Id)).ToListAsync(cancellationToken);
            foreach (var reservation in reservations.Where(r => r.Status != StockReservationStatus.Released))
            {
                var quantity = lines.Where(l => l.SourceLineId == reservation.Id).Sum(l => l.Quantity);
                reservation.Reopen();
                effects.Add(new StockEffect(reservation.WarehouseId, reservation.ItemId, reservation.StockLotId, 0, quantity));
            }
        }

        // Thời điểm ghi sổ đảo = hiện tại: lô gốc dùng lại theo hạn dùng hôm nay khi tính khả dụng.
        var applied = await ledger.ApplyAsync(effects, clock.GetLocalToday(), enforceAvailability: true, cancellationToken);
        if (applied.IsFailure) return applied.Error;
        reversal.Post();
        original.MarkReversed();
        return reversal;
    }

    /// <summary>Số chứng từ hệ thống: tiền tố + số gốc (cắt bớt) + 8 ký tự định danh – không trùng số người dùng nhập, ≤ 50 ký tự.</summary>
    public static string SystemNumber(string prefix, string source, Guid id)
    {
        var suffix = $"-{id:N}"[..9];
        var head = $"{prefix}-{source}";
        return (head.Length > 50 - suffix.Length ? head[..(50 - suffix.Length)] : head) + suffix;
    }

    private async Task<Result> CheckWarehousesAsync(IEnumerable<Guid> warehouseIds, CancellationToken cancellationToken)
    {
        var ids = warehouseIds.Distinct().ToList();
        var found = await db.Warehouses.AsNoTracking().Where(w => ids.Contains(w.Id)).ToListAsync(cancellationToken);
        if (found.Count != ids.Count) return CommonErrors.ReferenceNotFound(nameof(Warehouse), "warehouseId");
        return found.All(w => w.IsActive) ? Result.Success() : InventoryErrors.WarehouseInactive;
    }

    /// <summary>Dòng xuất trỏ giữ chỗ: cùng kho, vật tư (và lô nếu giữ theo lô), không vượt phần còn lại; xuất xong phần còn lại → Consumed.</summary>
    private async Task<Result> ConsumeReservationsAsync(StockMovement movement, List<StockMovementLine> lines, List<StockEffect> effects,
        CancellationToken cancellationToken)
    {
        var ids = lines.Where(l => l.SourceLineId is not null).Select(l => l.SourceLineId!.Value).Distinct().ToList();
        if (ids.Count == 0) return Result.Success();
        var reservations = await db.StockReservations.Where(r => ids.Contains(r.Id)).ToDictionaryAsync(r => r.Id, cancellationToken);
        var consumed = await ConsumedAsync(ids, cancellationToken);
        foreach (var group in lines.Where(l => l.SourceLineId is not null).GroupBy(l => l.SourceLineId!.Value))
        {
            if (!reservations.TryGetValue(group.Key, out var reservation)) return CommonErrors.ReferenceNotFound(nameof(StockReservation), "sourceLineId");
            if (!reservation.IsOpen) return InventoryErrors.ReservationNotOpen;
            if (group.Any(l => l.ItemId != reservation.ItemId || (reservation.StockLotId is { } lot && l.StockLotId != lot))
                || reservation.WarehouseId != movement.WarehouseId)
                return InventoryErrors.ReservationMismatch;
            var quantity = group.Sum(l => l.Quantity);
            var remaining = reservation.Quantity - consumed.GetValueOrDefault(reservation.Id);
            if (quantity > remaining) return InventoryErrors.ReservationExceeded;
            effects.Add(new StockEffect(reservation.WarehouseId, reservation.ItemId, reservation.StockLotId, 0, -quantity));
            if (quantity == remaining) reservation.MarkConsumed();
            db.LockForUpdate(reservation);
        }
        return Result.Success();
    }

    /// <summary>Đã tiêu thụ của giữ chỗ = dòng xuất đã ghi sổ (chưa bị đảo) trỏ tới giữ chỗ.</summary>
    public async Task<Dictionary<Guid, decimal>> ConsumedAsync(IReadOnlyCollection<Guid> reservationIds, CancellationToken cancellationToken)
    {
        var ids = reservationIds.Select(i => (Guid?)i).ToList();
        return await (from l in db.StockMovementLines.AsNoTracking()
                      join m in db.StockMovements.AsNoTracking() on l.StockMovementId equals m.Id
                      where ids.Contains(l.SourceLineId) && m.Type == StockMovementType.Issue && m.Status == StockMovementStatus.Posted
                      group l.Quantity by l.SourceLineId!.Value into g
                      select new { g.Key, Sum = g.Sum() }).ToDictionaryAsync(x => x.Key, x => x.Sum, cancellationToken);
    }

    /// <summary>Hoàn trả trỏ dòng xuất gốc: cùng vật tư/lô, tổng hoàn trả không vượt số đã xuất.</summary>
    private async Task<Result> CheckReturnsAsync(List<StockMovementLine> lines, CancellationToken cancellationToken)
    {
        foreach (var returns in lines.Where(l => l.SourceLineId is not null).GroupBy(l => l.SourceLineId!.Value))
        {
            var sourceId = returns.Key;
            var source = await (from l in db.StockMovementLines.AsNoTracking()
                                join m in db.StockMovements.AsNoTracking() on l.StockMovementId equals m.Id
                                where l.Id == sourceId && m.Type == StockMovementType.Issue && m.Status == StockMovementStatus.Posted
                                select l).FirstOrDefaultAsync(cancellationToken);
            if (source is null || returns.Any(l => l.ItemId != source.ItemId || l.StockLotId != source.StockLotId)) return InventoryErrors.ReturnSourceInvalid;
            var returned = await (from l in db.StockMovementLines.AsNoTracking()
                                  join m in db.StockMovements.AsNoTracking() on l.StockMovementId equals m.Id
                                  where l.SourceLineId == sourceId && m.Type == StockMovementType.Return && m.Status == StockMovementStatus.Posted
                                  select l.Quantity).SumAsync(cancellationToken);
            if (returned + returns.Sum(l => l.Quantity) > source.Quantity) return InventoryErrors.ReturnExceeded;
        }
        return Result.Success();
    }

    /// <summary>Một số sê-ri chỉ tồn ở một nơi (FR-INV-004).</summary>
    private async Task<Result> CheckSerialsAsync(List<StockMovementLine> lines, CancellationToken cancellationToken)
    {
        var lotIds = lines.Where(l => l.StockLotId is not null).Select(l => l.StockLotId!.Value).Distinct().ToList();
        if (lotIds.Count == 0) return Result.Success();
        var itemIds = lines.Select(l => l.ItemId).Distinct().ToList();
        var serialItems = await db.Items.AsNoTracking().Where(i => itemIds.Contains(i.Id) && i.TrackingType == ItemTrackingType.Serial).Select(i => i.Id)
            .ToListAsync(cancellationToken);
        foreach (var serial in lines.Where(l => serialItems.Contains(l.ItemId) && l.StockLotId is not null).GroupBy(l => l.StockLotId!.Value))
        {
            var lotId = serial.Key;
            var added = serial.Sum(l => l.Quantity);
            if (added <= 0) continue; // điều chỉnh giảm
            var inStock = await db.StockBalances.AsNoTracking().Where(b => b.StockLotId == lotId).SumAsync(b => b.PhysicalQuantity, cancellationToken);
            if (inStock + added > 1) return InventoryErrors.SerialInStock;
            // Khóa dòng lô: hai lệnh nhận cùng sê-ri vào hai kho khác nhau (khác dòng số dư) không cùng thành công.
            if (await db.StockLots.FirstOrDefaultAsync(l => l.Id == lotId, cancellationToken) is { } lot) db.LockForUpdate(lot);
        }
        return Result.Success();
    }
}
