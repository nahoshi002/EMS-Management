using System.Globalization;
using Ems.BuildingBlocks.Application.Imports;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Security;
using Ems.Modules.Inventory.Contracts;
using Ems.Modules.Inventory.Domain;
using Ems.SharedKernel.Results;
using Ems.SharedKernel.Time;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace Ems.Modules.Inventory.Application.Reports;

// API-INV-06, FR-INV-008 (nhập xuất tồn và tiêu hao theo đơn vị; tồn đầu + nhập − xuất = tồn cuối cùng đơn vị cơ sở – UAT-064),
// FR-INV-007 (cảnh báo tối thiểu, cận hạn, tồn lâu theo ngưỡng vật tư kho; báo cáo ghi rõ ngày tham chiếu – UAT-063).

/// <summary>Kỳ [From, To] theo ngày giờ Việt Nam (tính cả ngày To), theo phạm vi kho của quyền báo cáo.</summary>
[RequirePermission(InventoryPermissions.ReportRead)]
public sealed record GetStockReportQuery(DateOnly From, DateOnly To, Guid? WarehouseId) : IQuery<StockReportDto>;

[RequirePermission(InventoryPermissions.ReportRead)]
public sealed record GetStockAlertsQuery(DateOnly? ReferenceDate, Guid? WarehouseId) : IQuery<StockAlertReportDto>;

internal sealed class GetStockReportValidator : AbstractValidator<GetStockReportQuery>
{
    public GetStockReportValidator() => RuleFor(x => x.To).GreaterThanOrEqualTo(x => x.From).WithMessage(_ => Texts.T("To phải không trước From."));
}

internal sealed class StockReportHandlers(IInventoryDbContext db, InvAccess access, TimeProvider clock) :
    IQueryHandler<GetStockReportQuery, StockReportDto>,
    IQueryHandler<GetStockAlertsQuery, StockAlertReportDto>
{
    private sealed record Effect(Guid WarehouseId, Guid ItemId, DateTimeOffset At, decimal Quantity, decimal Value);

    public async Task<Result<StockReportDto>> Handle(GetStockReportQuery query, CancellationToken cancellationToken)
    {
        var warehouses = await WarehousesAsync(query.WarehouseId, cancellationToken);
        var from = EmsTime.StartOfLocalDayUtc(query.From);
        var to = EmsTime.StartOfLocalDayUtc(query.To.AddDays(1));
        var now = clock.GetUtcNow();

        // Chỉ chứng từ chạm kho trong phạm vi (kho nguồn hoặc kho đích); dòng lấy bằng phép nối trong SQL (không đẩy danh sách id lớn vào IN).
        var scope = warehouses.Keys.ToList();
        var effective = db.StockMovements.AsNoTracking()
            .Where(m => (m.Status == StockMovementStatus.Posted || m.Status == StockMovementStatus.Reversed) && m.OccurredAt < to
                        && (scope.Contains(m.WarehouseId) || (m.DestinationWarehouseId != null && scope.Contains(m.DestinationWarehouseId.Value))));
        var movements = await effective.ToDictionaryAsync(m => m.Id, cancellationToken);
        var lines = await (from l in db.StockMovementLines.AsNoTracking()
                           join m in effective on l.StockMovementId equals m.Id
                           where l.Quantity != 0
                           select l).ToListAsync(cancellationToken);
        var originals = await OriginalsAsync(lines.Where(l => movements[l.StockMovementId].Type == StockMovementType.Reversal), cancellationToken);

        var effects = new List<Effect>();
        foreach (var line in lines)
        {
            var movement = movements[line.StockMovementId];
            var legs = movement.Type == StockMovementType.Reversal
                ? MovementLegs.Reversed(originals[line.SourceLineId!.Value].Type, movement.WarehouseId, movement.DestinationWarehouseId)
                : MovementLegs.Of(movement.Type, movement.WarehouseId, movement.DestinationWarehouseId);
            foreach (var (warehouseId, sign) in legs)
            {
                // Giá trị nhập theo đơn giá nhập; đảo phiếu nhập trừ lại đúng giá trị đó (đơn giá được chép sang dòng đảo).
                var receiptValue = Math.Round(line.Quantity * (line.UnitPrice ?? 0), 4, MidpointRounding.AwayFromZero);
                var value = movement.Type == StockMovementType.Receipt ? receiptValue
                    : movement.Type == StockMovementType.Reversal && originals[line.SourceLineId!.Value].Type == StockMovementType.Receipt ? -receiptValue
                    : 0;
                effects.Add(new Effect(warehouseId, line.ItemId, movement.OccurredAt, sign * line.Quantity, value));
            }
        }
        effects = effects.Where(e => warehouses.ContainsKey(e.WarehouseId)).ToList();

        var itemIds = effects.Select(e => e.ItemId).Distinct().ToList();
        var items = await db.Items.AsNoTracking().Where(i => itemIds.Contains(i.Id)).ToDictionaryAsync(i => i.Id, cancellationToken);
        Dictionary<(Guid, Guid), decimal>? current = null;
        if (to > now)
        {
            current =(await db.StockBalances.AsNoTracking().Where(b => scope.Contains(b.WarehouseId)).ToListAsync(cancellationToken))
                .GroupBy(b => (b.WarehouseId, b.ItemId)).ToDictionary(g => g.Key, g => g.Sum(b => b.PhysicalQuantity));
        }

        var rows = effects.GroupBy(e => (e.WarehouseId, e.ItemId)).Select(g =>
            {
                var opening = g.Where(e => e.At < from).Sum(e => e.Quantity);
                var period = g.Where(e => e.At >= from).ToList();
                var inbound = period.Where(e => e.Quantity > 0).Sum(e => e.Quantity);
                var outbound = -period.Where(e => e.Quantity < 0).Sum(e => e.Quantity);
                var item = items[g.Key.ItemId];
                return new StockLedgerRowDto(g.Key.WarehouseId, warehouses[g.Key.WarehouseId].Code, item.Id, item.Code, item.BaseUnit, opening, inbound,
                    outbound, opening + inbound - outbound, period.Sum(e => e.Value), current?.GetValueOrDefault(g.Key));
            })
            .OrderBy(r => r.WarehouseCode).ThenBy(r => r.ItemCode).ToList();

        return new StockReportDto(query.From, query.To, now, rows, await ConsumptionAsync(movements, lines, originals, warehouses, items, from, cancellationToken));
    }

    /// <summary>
    /// Tiêu hao theo đơn vị nhận: xuất cấp trỏ giữ chỗ nguồn Department (chốt 2026-11-12) trừ hoàn trả và phần bị đảo trong kỳ.
    /// Xuất không trỏ giữ chỗ đơn vị (kể cả xuất cho dự án – xem chi phí dự án ở PRJ, FR-PRJ-006) vào nhóm "không gắn đơn vị".
    /// </summary>
    private async Task<IReadOnlyList<ConsumptionRowDto>> ConsumptionAsync(Dictionary<Guid, StockMovement> movements, List<StockMovementLine> lines,
        Dictionary<Guid, StockMovement> originals, Dictionary<Guid, Warehouse> warehouses, Dictionary<Guid, Item> items, DateTimeOffset from,
        CancellationToken cancellationToken)
    {
        var inPeriod = lines.Where(l => movements[l.StockMovementId].OccurredAt >= from && warehouses.ContainsKey(movements[l.StockMovementId].WarehouseId))
            .ToList();
        // Dòng xuất gốc của hoàn trả/đảo (có thể ngoài kỳ) → giữ chỗ → đơn vị.
        var issueLineIds = inPeriod.Where(l => movements[l.StockMovementId].Type is StockMovementType.Return or StockMovementType.Reversal)
            .Select(l => l.SourceLineId).OfType<Guid>().ToList();
        var issueLines = await db.StockMovementLines.AsNoTracking().Where(l => issueLineIds.Contains(l.Id)).ToDictionaryAsync(l => l.Id, cancellationToken);
        // Đảo phiếu hoàn trả: dòng hoàn trả gốc → dòng xuất của nó.
        var secondLevel = issueLines.Values.Select(l => l.SourceLineId).OfType<Guid>().Where(id => !issueLines.ContainsKey(id)).ToList();
        foreach (var line in await db.StockMovementLines.AsNoTracking().Where(l => secondLevel.Contains(l.Id)).ToListAsync(cancellationToken))
            issueLines[line.Id] = line;
        var reservationIds = inPeriod.Concat(issueLines.Values).Select(l => l.SourceLineId).OfType<Guid>().Distinct().ToList();
        var departments = await db.StockReservations.AsNoTracking()
            .Where(r => reservationIds.Contains(r.Id) && r.SourceType == StockReservation.DepartmentSource)
            .ToDictionaryAsync(r => r.Id, r => r.SourceId, cancellationToken);
        Guid? DepartmentOfIssue(StockMovementLine issue) => issue.SourceLineId is { } r && departments.TryGetValue(r, out var d) ? d : null;

        var rows = new Dictionary<(Guid?, Guid), (decimal Issued, decimal Returned)>();
        void Add(Guid? department, Guid item, decimal issued, decimal returned)
        {
            var key = (department, item);
            var current = rows.GetValueOrDefault(key);
            rows[key] = (current.Issued + issued, current.Returned + returned);
        }
        foreach (var line in inPeriod)
        {
            var movement = movements[line.StockMovementId];
            switch (movement.Type)
            {
                case StockMovementType.Issue:
                    Add(DepartmentOfIssue(line), line.ItemId, line.Quantity, 0);
                    break;
                case StockMovementType.Return when line.SourceLineId is { } issueId && issueLines.TryGetValue(issueId, out var issue):
                    Add(DepartmentOfIssue(issue), line.ItemId, 0, line.Quantity);
                    break;
                case StockMovementType.Return:
                    Add(null, line.ItemId, 0, line.Quantity);
                    break;
                case StockMovementType.Reversal when originals.TryGetValue(line.SourceLineId!.Value, out var original):
                    var source = issueLines.GetValueOrDefault(line.SourceLineId!.Value);
                    if (original.Type == StockMovementType.Issue && source is not null) Add(DepartmentOfIssue(source), line.ItemId, -line.Quantity, 0);
                    else if (original.Type == StockMovementType.Return && source is not null)
                        Add(source.SourceLineId is { } i && issueLines.TryGetValue(i, out var returnedIssue) ? DepartmentOfIssue(returnedIssue) : null,
                            line.ItemId, 0, -line.Quantity);
                    break;
            }
        }
        return rows.Where(r => r.Value.Issued != 0 || r.Value.Returned != 0)
            .Select(r => new ConsumptionRowDto(r.Key.Item1, r.Key.Item2, items.TryGetValue(r.Key.Item2, out var item) ? item.Code : "", item?.BaseUnit ?? "",
                r.Value.Issued, r.Value.Returned, r.Value.Issued - r.Value.Returned))
            .OrderBy(r => r.DepartmentId).ThenBy(r => r.ItemCode).ToList();
    }

    public async Task<Result<StockAlertReportDto>> Handle(GetStockAlertsQuery query, CancellationToken cancellationToken)
    {
        var reference = query.ReferenceDate ?? clock.GetLocalToday();
        var warehouses = await WarehousesAsync(query.WarehouseId, cancellationToken);
        var scope = warehouses.Keys.ToList();
        var balances = await db.StockBalances.AsNoTracking().Where(b => scope.Contains(b.WarehouseId)).ToListAsync(cancellationToken);
        var settings = await db.ItemWarehouseSettings.AsNoTracking().Where(s => scope.Contains(s.WarehouseId))
            .ToDictionaryAsync(s => (s.WarehouseId, s.ItemId), cancellationToken);
        var itemIds = balances.Select(b => b.ItemId).Concat(settings.Keys.Select(k => k.ItemId)).Distinct().ToList();
        var items = await db.Items.AsNoTracking().Where(i => itemIds.Contains(i.Id)).ToDictionaryAsync(i => i.Id, cancellationToken);
        var lotIds = balances.Select(b => b.StockLotId).OfType<Guid>().Distinct().ToList();
        var lots = await db.StockLots.AsNoTracking().Where(l => lotIds.Contains(l.Id)).ToDictionaryAsync(l => l.Id, cancellationToken);

        var alerts = new List<StockAlertDto>();
        foreach (var balance in balances.Where(b => b.PhysicalQuantity > 0 && b.StockLotId is not null))
        {
            var lot = lots[balance.StockLotId!.Value];
            if (lot.ExpiryDate is not { } expiry) continue;
            var code = items[balance.ItemId].Code;
            if (lot.IsExpiredOn(reference))
                alerts.Add(new StockAlertDto("Expired", balance.WarehouseId, balance.ItemId, code, lot.Id, lot.Number, balance.PhysicalQuantity,
                    $"Hết hạn {expiry:yyyy-MM-dd}"));
            else if (settings.GetValueOrDefault((balance.WarehouseId, balance.ItemId))?.NearExpiryDays is { } days && expiry <= reference.AddDays(days))
                alerts.Add(new StockAlertDto("Near_Expiry", balance.WarehouseId, balance.ItemId, code, lot.Id, lot.Number, balance.PhysicalQuantity,
                    $"Hạn {expiry:yyyy-MM-dd}, ngưỡng {days} ngày"));
        }

        var lastOutbound = await LastActivityAsync(scope, cancellationToken);
        var balancesOf = balances.ToLookup(b => (b.WarehouseId, b.ItemId));
        foreach (var ((warehouseId, itemId), setting) in settings)
        {
            var rows = balancesOf[(warehouseId, itemId)].ToList();
            var code = items[itemId].Code;
            var physical = rows.Sum(b => b.PhysicalQuantity);
            if (setting.MinQuantity is { } min)
            {
                var available = rows.Sum(b => b.StockLotId is not { } id || lots[id].IsUsableOn(reference) ? b.PhysicalQuantity : 0) - rows.Sum(b => b.ReservedQuantity);
                if (available < min)
                    alerts.Add(new StockAlertDto("Below_Minimum", warehouseId, itemId, code, null, null, available, $"Khả dụng {available:0.####} < tối thiểu {min:0.####}"));
            }
            if (setting.SlowMovingDays is { } slow && physical > 0
                && lastOutbound.GetValueOrDefault((warehouseId, itemId)) is { } last && last < reference.AddDays(-slow))
                alerts.Add(new StockAlertDto("Slow_Moving", warehouseId, itemId, code, null, null, physical,
                    $"Phát sinh xuất/nhập gần nhất {last:yyyy-MM-dd}, ngưỡng {slow} ngày"));
        }
        return new StockAlertReportDto(reference, alerts.OrderBy(a => a.Kind).ThenBy(a => a.ItemCode).ToList());
    }

    /// <summary>Ngày gần nhất có xuất (cấp/chuyển đi) của vật tư tại kho; chưa từng xuất → ngày nhập gần nhất.</summary>
    private async Task<Dictionary<(Guid, Guid), DateOnly>> LastActivityAsync(List<Guid> warehouses, CancellationToken cancellationToken)
    {
        // Gom MAX ngay trong SQL theo (kho, vật tư, xuất/nhập) – trước đây nạp toàn bộ lịch sử dòng phiếu vào bộ nhớ.
        var source = await (from l in db.StockMovementLines.AsNoTracking()
                            join m in db.StockMovements.AsNoTracking() on l.StockMovementId equals m.Id
                            where warehouses.Contains(m.WarehouseId) && l.Quantity != 0
                                  && (m.Status == StockMovementStatus.Posted || m.Status == StockMovementStatus.Reversed)
                            group m.OccurredAt by new { m.WarehouseId, l.ItemId, Outbound = m.Type == StockMovementType.Issue || m.Type == StockMovementType.Transfer } into g
                            select new { g.Key.WarehouseId, g.Key.ItemId, g.Key.Outbound, Last = g.Max() }).ToListAsync(cancellationToken);
        // Kho đích của phiếu chuyển: là phát sinh nhập (hàng chỉ nhận qua chuyển kho vẫn được xét tồn lâu).
        var destination = await (from l in db.StockMovementLines.AsNoTracking()
                                 join m in db.StockMovements.AsNoTracking() on l.StockMovementId equals m.Id
                                 where m.DestinationWarehouseId != null && warehouses.Contains(m.DestinationWarehouseId.Value) && l.Quantity != 0
                                       && m.Type == StockMovementType.Transfer
                                       && (m.Status == StockMovementStatus.Posted || m.Status == StockMovementStatus.Reversed)
                                 group m.OccurredAt by new { WarehouseId = m.DestinationWarehouseId!.Value, l.ItemId } into g
                                 select new { g.Key.WarehouseId, g.Key.ItemId, Outbound = false, Last = g.Max() }).ToListAsync(cancellationToken);
        return source.Concat(destination).GroupBy(r => (r.WarehouseId, r.ItemId)).ToDictionary(g => g.Key, g =>
        {
            var outbound = g.Where(r => r.Outbound).ToList();
            return EmsTime.ToLocalDate((outbound.Count > 0 ? outbound : g.ToList()).Max(r => r.Last));
        });
    }

    private async Task<Dictionary<Guid, StockMovement>> OriginalsAsync(IEnumerable<StockMovementLine> reversalLines, CancellationToken cancellationToken)
    {
        var sourceIds = reversalLines.Select(l => l.SourceLineId).OfType<Guid>().Distinct().ToList();
        return await (from l in db.StockMovementLines.AsNoTracking()
                      join m in db.StockMovements.AsNoTracking() on l.StockMovementId equals m.Id
                      where sourceIds.Contains(l.Id)
                      select new { l.Id, Movement = m }).ToDictionaryAsync(x => x.Id, x => x.Movement, cancellationToken);
    }

    private async Task<Dictionary<Guid, Warehouse>> WarehousesAsync(Guid? warehouseId, CancellationToken cancellationToken)
    {
        var scope = (await access.WarehouseIdsAsync(db, InventoryPermissions.ReportRead, cancellationToken))?.ToList();
        return await db.Warehouses.AsNoTracking()
            .Where(w => (scope == null || scope.Contains(w.Id)) && (warehouseId == null || w.Id == warehouseId))
            .ToDictionaryAsync(w => w.Id, cancellationToken);
    }
}

public static class StockReportCsv
{
    private static string D(decimal value) => value.ToString("0.####", CultureInfo.InvariantCulture);

    /// <summary><paramref name="section"/>: Ledger (mặc định – nhập xuất tồn), Consumption (tiêu hao theo đơn vị).</summary>
    public static byte[] Write(StockReportDto report, string? section) => section?.ToLowerInvariant() switch
    {
        "consumption" => Csv.Write(new[] { new[] { "Ky", "Department_ID", "Item_Code", "Item_Base_Unit", "Da_Xuat", "Hoan_Tra", "Tieu_Hao" } }
            .Concat(report.Consumption.Select(r => new[]
            {
                $"{report.From:yyyy-MM-dd}..{report.To:yyyy-MM-dd}", r.DepartmentId?.ToString() ?? "(không gắn đơn vị)", r.ItemCode, r.BaseUnit,
                D(r.Issued), D(r.Returned), D(r.Net),
            }))),
        _ => Csv.Write(new[] { new[] { "Ky", "Warehouse_Code", "Item_Code", "Item_Base_Unit", "Ton_Dau", "Nhap", "Xuat", "Ton_Cuoi", "Gia_Tri_Nhap", "Ton_Hien_Tai" } }
            .Concat(report.Rows.Select(r => new[]
            {
                $"{report.From:yyyy-MM-dd}..{report.To:yyyy-MM-dd}", r.WarehouseCode, r.ItemCode, r.BaseUnit, D(r.Opening), D(r.Inbound), D(r.Outbound),
                D(r.Closing), D(r.InboundValue), r.CurrentPhysical is { } c ? D(c) : "",
            }))),
    };
}
