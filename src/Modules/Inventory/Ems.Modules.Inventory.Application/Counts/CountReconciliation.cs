using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Security;
using Ems.Modules.Inventory.Contracts;
using Ems.Modules.Inventory.Domain;
using Ems.SharedKernel.Results;
using Ems.SharedKernel.Time;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace Ems.Modules.Inventory.Application.Counts;

// C9 (chốt 2026-12-12): chênh lệch kiểm kê → sự kiện StockCountAdjustmentPosted + báo cáo đối chiếu cho Tài chính; INV không tự ghi chứng từ kế toán.

/// <summary>Đối chiếu giá trị chênh lệch kiểm kê đã ghi điều chỉnh trong kỳ [From, To] (ngày giờ Việt Nam), theo phạm vi kho của quyền báo cáo.</summary>
[RequirePermission(InventoryPermissions.ReportRead)]
public sealed record GetStockCountReconciliationQuery(DateOnly From, DateOnly To, Guid? WarehouseId) : IQuery<StockCountReconciliationDto>;

internal sealed class GetStockCountReconciliationValidator : AbstractValidator<GetStockCountReconciliationQuery>
{
    public GetStockCountReconciliationValidator() =>
        RuleFor(x => x.To).GreaterThanOrEqualTo(x => x.From).WithMessage(_ => Texts.T("To phải không trước From."));
}

internal sealed class StockCountReconciliationHandler(IInventoryDbContext db, InvAccess access)
    : IQueryHandler<GetStockCountReconciliationQuery, StockCountReconciliationDto>
{
    public async Task<Result<StockCountReconciliationDto>> Handle(GetStockCountReconciliationQuery query, CancellationToken cancellationToken)
    {
        var scope = await access.WarehouseIdsAsync(db, InventoryPermissions.ReportRead, cancellationToken);
        var warehouses = scope?.ToList();
        if (query.WarehouseId is { } w) warehouses = warehouses is null ? [w] : warehouses.Where(x => x == w).ToList();
        return await StockCountReconciliation.BuildAsync(db, query.From, query.To, warehouses, cancellationToken);
    }
}

internal static class StockCountReconciliation
{
    /// <param name="warehouseIds">null = mọi kho của công ty hiện hành.</param>
    public static async Task<StockCountReconciliationDto> BuildAsync(IInventoryDbContext db, DateOnly from, DateOnly to,
        IReadOnlyCollection<Guid>? warehouseIds, CancellationToken cancellationToken)
    {
        var start = EmsTime.StartOfLocalDayUtc(from);
        var end = EmsTime.StartOfLocalDayUtc(to.AddDays(1));
        var rows = await (from ml in db.StockMovementLines.AsNoTracking()
                          join m in db.StockMovements.AsNoTracking() on ml.StockMovementId equals m.Id
                          join cl in db.StockCountLines.AsNoTracking() on ml.SourceLineId equals cl.Id
                          join c in db.StockCounts.AsNoTracking() on cl.StockCountId equals c.Id
                          where m.Type == StockMovementType.Adjustment && m.Status == StockMovementStatus.Posted
                                && c.Status == StockCountStatus.Posted && m.OccurredAt >= start && m.OccurredAt < end
                                && (warehouseIds == null || warehouseIds.Contains(c.WarehouseId))
                          select new { Count = c, Movement = m, Line = ml }).ToListAsync(cancellationToken);

        var itemIds = rows.Select(r => r.Line.ItemId).Distinct().ToList();
        var items = await db.Items.AsNoTracking().Where(i => itemIds.Contains(i.Id)).ToDictionaryAsync(i => i.Id, cancellationToken);
        var lotIds = rows.Select(r => r.Line.StockLotId).OfType<Guid>().Distinct().ToList();
        var lots = await db.StockLots.AsNoTracking().Where(l => lotIds.Contains(l.Id)).ToDictionaryAsync(l => l.Id, l => l.Number, cancellationToken);
        var whIds = rows.Select(r => r.Count.WarehouseId).Distinct().ToList();
        var codes = await db.Warehouses.AsNoTracking().Where(x => whIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.Code, cancellationToken);

        var counts = rows.GroupBy(r => (r.Count.Id, r.Movement.Id)).Select(g =>
            {
                var count = g.First().Count;
                var movement = g.First().Movement;
                var lines = g.Select(r => new StockCountVarianceLineDto(r.Line.ItemId, items[r.Line.ItemId].Code, items[r.Line.ItemId].BaseUnit,
                        r.Line.StockLotId, r.Line.StockLotId is { } lot ? lots[lot] : null, r.Line.Quantity, r.Line.UnitPrice,
                        r.Line.UnitPrice is { } p ? CountValuation.Value(r.Line.Quantity, p) : null))
                    .OrderBy(l => l.ItemCode).ThenBy(l => l.LotNumber).ToList();
                var increase = lines.Where(l => l.Value > 0).Sum(l => l.Value!.Value);
                var decrease = -lines.Where(l => l.Value < 0).Sum(l => l.Value!.Value);
                return new StockCountReconciliationRowDto(count.Id, count.Number, count.CountDate, count.WarehouseId, codes[count.WarehouseId],
                    movement.Id, movement.Number, movement.OccurredAt, increase, decrease, increase - decrease, lines.Any(l => l.Value is null), lines);
            })
            .OrderBy(r => r.PostedAt).ThenBy(r => r.Number).ToList();
        return new StockCountReconciliationDto(from, to, counts, counts.Sum(c => c.IncreaseValue), counts.Sum(c => c.DecreaseValue),
            counts.Sum(c => c.NetValue));
    }
}
