using Ems.BuildingBlocks.Application.Errors;
using Ems.BuildingBlocks.Application.Persistence;
using Ems.BuildingBlocks.Application.Security;
using Ems.Modules.Inventory.Application.Movements;
using Ems.Modules.Inventory.Contracts;
using Ems.Modules.Inventory.Domain;
using Ems.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace Ems.Modules.Inventory.Application;

/// <summary>
/// Vật tư và nhập kho cho phân hệ khác qua Contracts. Nhận hàng PUR → phiếu nhập ghi sổ ngay (chốt 2026-11-12); hủy phiếu nhận → chứng từ đảo.
/// Quyền nghiệp vụ do phân hệ gọi kiểm tra (PUR.GoodsReceipt.Manage); INV kiểm tra kho đang dùng, không kiểm kê, vật tư, lô.
/// </summary>
internal sealed class InventoryModuleApi(IInventoryDbContext db, MovementPoster poster, StockLedger ledger, ICurrentUser currentUser) : IInventoryModuleApi
{
    public async Task<IReadOnlyDictionary<Guid, ItemInfo>> GetItemsAsync(IReadOnlyCollection<Guid> itemIds, CancellationToken cancellationToken = default)
    {
        if (itemIds.Count == 0) return new Dictionary<Guid, ItemInfo>();
        var ids = itemIds.Distinct().ToList();
        return await db.Items.AsNoTracking().Where(i => ids.Contains(i.Id))
            .ToDictionaryAsync(i => i.Id, i => new ItemInfo(i.Id, i.Code, i.Name, i.BaseUnit, i.TrackingType.ToString(), i.Status == ItemStatus.Active),
                cancellationToken);
    }

    public async Task<Result<Guid>> PostPurchaseReceiptAsync(PurchaseReceiptPosting posting, CancellationToken cancellationToken = default)
    {
        if (await db.StockMovements.AsNoTracking().AnyAsync(m => m.Id == posting.MovementId, cancellationToken)) return posting.MovementId; // gọi lại
        if (posting.Lines.Count == 0) return InventoryErrors.MovementEmpty;
        var warehouse = await db.Warehouses.AsNoTracking().FirstOrDefaultAsync(w => w.Id == posting.WarehouseId, cancellationToken);
        if (warehouse is null) return CommonErrors.ReferenceNotFound(nameof(Warehouse), "warehouseId");
        if (await db.StockMovements.AnyAsync(m => m.Number == posting.Number, cancellationToken)) return CommonErrors.DuplicateCode(nameof(StockMovement), posting.Number);

        var movement = StockMovement.CreateSystem(posting.MovementId, currentUser.CompanyId, StockMovementType.Receipt, warehouse.Id, null, posting.Number,
            posting.OccurredAt);
        var inputs = posting.Lines.Select(l => new StockMovementLineInput(l.ItemId, l.Quantity, null, null, l.LotNumber, l.ExpiryDate, l.UnitPrice,
            l.SourceLineId)).ToList();
        var lines = await poster.BuildLinesAsync(movement, inputs, cancellationToken);
        if (lines.IsFailure) return lines.Error;
        db.StockMovements.Add(movement);
        foreach (var line in lines.Value) db.StockMovementLines.Add(line);
        var posted = await poster.PostAsync(movement, lines.Value, cancellationToken);
        if (posted.IsFailure) return posted.Error;
        db.RecordAccess("Stock_Movement", movement.Id, "From_Goods_Receipt", new { lines = posting.Lines.Select(l => l.SourceLineId) });
        var saved = await ledger.SaveAsync(cancellationToken);
        return saved.IsFailure ? saved.Error : movement.Id;
    }

    public async Task<Result> ReversePurchaseReceiptAsync(Guid movementId, CancellationToken cancellationToken = default)
    {
        var movement = await db.StockMovements.FirstOrDefaultAsync(m => m.Id == movementId, cancellationToken);
        if (movement is null) return CommonErrors.NotFound(nameof(StockMovement));
        if (movement.Status == StockMovementStatus.Reversed) return Result.Success(); // đã đảo (gọi lại)
        var reversal = await poster.ReverseAsync(movement, Guid.NewGuid(), cancellationToken);
        if (reversal.IsFailure) return reversal.Error;
        db.RecordAccess("Stock_Movement", movement.Id, "Reverse", new { reason = "Hủy phiếu nhận hàng PUR", reversalId = reversal.Value.Id });
        return await ledger.SaveAsync(cancellationToken);
    }

    public Task<StockCountReconciliationDto> GetStockCountReconciliationAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken = default) =>
        Counts.StockCountReconciliation.BuildAsync(db, from, to, null, cancellationToken);

    public async Task<IReadOnlyList<ProjectConsumptionLine>> GetProjectConsumptionAsync(Guid projectId, CancellationToken cancellationToken = default)
    {
        var reservationIds = await db.StockReservations.AsNoTracking()
            .Where(r => r.SourceType == StockReservation.ProjectSource && r.SourceId == projectId).Select(r => (Guid?)r.Id).ToListAsync(cancellationToken);
        if (reservationIds.Count == 0) return [];
        // Chứng từ có tác động (đã ghi sổ, kể cả đã bị đảo – phần đảo nằm ở chứng từ đối ứng).
        var effective = db.StockMovements.AsNoTracking()
            .Where(m => m.Status == StockMovementStatus.Posted || m.Status == StockMovementStatus.Reversed);
        var issues = await (from l in db.StockMovementLines.AsNoTracking()
                            join m in effective on l.StockMovementId equals m.Id
                            where m.Type == StockMovementType.Issue && reservationIds.Contains(l.SourceLineId)
                            select l).ToListAsync(cancellationToken);
        var issueIds = issues.Select(l => (Guid?)l.Id).ToList();
        var returns = await (from l in db.StockMovementLines.AsNoTracking()
                             join m in effective on l.StockMovementId equals m.Id
                             where m.Type == StockMovementType.Return && issueIds.Contains(l.SourceLineId)
                             select l).ToListAsync(cancellationToken);
        var returnIds = returns.Select(l => (Guid?)l.Id).ToList();
        var reversals = await (from l in db.StockMovementLines.AsNoTracking()
                               join m in effective on l.StockMovementId equals m.Id
                               where m.Type == StockMovementType.Reversal && (issueIds.Contains(l.SourceLineId) || returnIds.Contains(l.SourceLineId))
                               select l).ToListAsync(cancellationToken);
        var reversedIssue = reversals.Where(r => issueIds.Contains(r.SourceLineId)).ToList();
        var reversedReturn = reversals.Where(r => returnIds.Contains(r.SourceLineId)).ToList();

        var itemIds = issues.Select(l => l.ItemId).Distinct().ToList();
        var items = await db.Items.AsNoTracking().Where(i => itemIds.Contains(i.Id)).ToDictionaryAsync(i => i.Id, cancellationToken);
        return itemIds.Select(id => new ProjectConsumptionLine(id, items[id].Code, items[id].BaseUnit,
                issues.Where(l => l.ItemId == id).Sum(l => l.Quantity) - reversedIssue.Where(l => l.ItemId == id).Sum(l => l.Quantity),
                returns.Where(l => l.ItemId == id).Sum(l => l.Quantity) - reversedReturn.Where(l => l.ItemId == id).Sum(l => l.Quantity)))
            .Where(l => l.IssuedQuantity != 0 || l.ReturnedQuantity != 0)
            .OrderBy(l => l.ItemCode).ToList();
    }
}
