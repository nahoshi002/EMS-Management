using Ems.BuildingBlocks.Application.Errors;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Paging;
using Ems.BuildingBlocks.Application.Persistence;
using Ems.BuildingBlocks.Application.Security;
using Ems.Modules.Inventory.Application.Movements;
using Ems.Modules.Inventory.Contracts;
using Ems.Modules.Inventory.Domain;
using Ems.Modules.Organization.Contracts;
using Ems.Modules.Projects.Contracts;
using Ems.SharedKernel.Results;
using Ems.SharedKernel.Time;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace Ems.Modules.Inventory.Application.Stock;

// FR-INV-005 (tách tồn vật lý, giữ chỗ, khả dụng), BR-INV-01, FR-INV-004 (gợi ý xuất lô hết hạn trước – thiết kế NAH M04), FR-INV-008 (giữ chỗ theo đơn vị).

/// <summary>Tồn theo vật tư tại kho: vật lý, không được dùng (lô hết hạn/cách ly), giữ chỗ, khả dụng; lô theo thứ tự gợi ý xuất (hạn dùng sớm trước).</summary>
[RequirePermission(InventoryPermissions.MovementRead)]
public sealed record GetStockAvailabilityQuery(Guid WarehouseId, Guid? ItemId) : IQuery<IReadOnlyList<StockItemAvailabilityDto>>;

[RequirePermission(InventoryPermissions.ReservationRead)]
public sealed record ListStockReservationsQuery(Guid? WarehouseId, Guid? DepartmentId, StockReservationStatus? Status)
    : IQuery<IReadOnlyList<StockReservationViewDto>>;

/// <summary>
/// Giữ chỗ cho đơn vị nhận (MAN "tạo đề nghị" phạm vi đơn vị; WH theo kho) hoặc cho dự án đang thực hiện (theo phạm vi kho – FR-PRJ-006).
/// Nêu đúng một nguồn.
/// </summary>
[RequirePermission(InventoryPermissions.ReservationManage)]
public sealed record CreateStockReservationCommand(Guid WarehouseId, Guid ItemId, Guid? StockLotId, decimal Quantity, string? Unit, Guid? DepartmentId,
    Guid? ProjectId = null) : ICommand<StockReservationViewDto>;

/// <summary>Trả phần giữ chỗ chưa xuất.</summary>
[RequirePermission(InventoryPermissions.ReservationManage)]
public sealed record ReleaseStockReservationCommand(Guid Id, byte[] RowVersion) : ICommand<StockReservationViewDto>;

internal sealed class CreateStockReservationValidator : AbstractValidator<CreateStockReservationCommand>
{
    public CreateStockReservationValidator()
    {
        RuleFor(x => x.Quantity).GreaterThan(0);
        RuleFor(x => x.Unit).MaximumLength(30);
    }
}

internal sealed class StockHandlers(
    IInventoryDbContext db,
    ICurrentUser currentUser,
    InvAccess access,
    StockLedger ledger,
    MovementPoster poster,
    IOrganizationModuleApi organization,
    IProjectModuleApi projects,
    TimeProvider clock) :
    IQueryHandler<GetStockAvailabilityQuery, IReadOnlyList<StockItemAvailabilityDto>>,
    IQueryHandler<ListStockReservationsQuery, IReadOnlyList<StockReservationViewDto>>,
    ICommandHandler<CreateStockReservationCommand, StockReservationViewDto>,
    ICommandHandler<ReleaseStockReservationCommand, StockReservationViewDto>
{
    public async Task<Result<IReadOnlyList<StockItemAvailabilityDto>>> Handle(GetStockAvailabilityQuery query, CancellationToken cancellationToken)
    {
        var warehouse = await db.Warehouses.AsNoTracking().FirstOrDefaultAsync(w => w.Id == query.WarehouseId, cancellationToken);
        if (warehouse is null || !await access.CanUseAsync(InventoryPermissions.MovementRead, warehouse, cancellationToken))
            return CommonErrors.NotFound(nameof(Warehouse));
        var today = clock.GetLocalToday();
        var rows = await db.StockBalances.AsNoTracking().Where(b => b.WarehouseId == warehouse.Id)
            .WhereIf(query.ItemId is not null, b => b.ItemId == query.ItemId).ToListAsync(cancellationToken);
        var itemIds = rows.Select(r => r.ItemId).Distinct().ToList();
        var items = await db.Items.AsNoTracking().Where(i => itemIds.Contains(i.Id)).ToDictionaryAsync(i => i.Id, cancellationToken);
        var lotIds = rows.Select(r => r.StockLotId).OfType<Guid>().Distinct().ToList();
        var lots = await db.StockLots.AsNoTracking().Where(l => lotIds.Contains(l.Id)).ToDictionaryAsync(l => l.Id, cancellationToken);

        var result = new List<StockItemAvailabilityDto>();
        foreach (var group in rows.GroupBy(r => r.ItemId).OrderBy(g => items[g.Key].Code))
        {
            var item = items[group.Key];
            bool Usable(StockBalance b) => b.StockLotId is not { } id || lots[id].IsUsableOn(today);
            // Gợi ý xuất: lô dùng được, còn tồn chưa giữ, hạn dùng sớm trước (lô không hạn sau cùng).
            var order = group.Where(b => Usable(b) && b.PhysicalQuantity - b.ReservedQuantity > 0 && b.StockLotId is not null)
                .OrderBy(b => lots[b.StockLotId!.Value].ExpiryDate ?? DateOnly.MaxValue).ThenBy(b => lots[b.StockLotId!.Value].Number)
                .Select((b, i) => (b.Id, Order: i + 1)).ToDictionary(x => x.Id, x => x.Order);
            var lotViews = group.Where(b => b.PhysicalQuantity != 0 || b.ReservedQuantity != 0)
                .Select(b =>
                {
                    var lot = b.StockLotId is { } id ? lots[id] : null;
                    return new StockBalanceViewDto(b.WarehouseId, b.ItemId, item.Code, b.StockLotId, lot?.Number, lot?.ExpiryDate, lot?.QualityStatus.ToString(),
                        b.PhysicalQuantity, b.ReservedQuantity, Usable(b), order.TryGetValue(b.Id, out var o) ? o : null);
                })
                .OrderBy(v => v.IssueOrder ?? int.MaxValue).ThenBy(v => v.LotNumber).ToList();
            var physical = group.Sum(b => b.PhysicalQuantity);
            var unusable = group.Where(b => !Usable(b)).Sum(b => b.PhysicalQuantity);
            var reserved = group.Sum(b => b.ReservedQuantity);
            result.Add(new StockItemAvailabilityDto(warehouse.Id, item.Id, item.Code, item.BaseUnit, physical, unusable, reserved,
                physical - unusable - reserved, lotViews));
        }
        return result;
    }

    public async Task<Result<IReadOnlyList<StockReservationViewDto>>> Handle(ListStockReservationsQuery query, CancellationToken cancellationToken)
    {
        var scope = await access.ScopeAsync(InventoryPermissions.ReservationRead, cancellationToken);
        var reservations = await db.StockReservations.AsNoTracking()
            .WhereIf(query.WarehouseId is not null, r => r.WarehouseId == query.WarehouseId)
            .WhereIf(query.DepartmentId is not null, r => r.SourceType == StockReservation.DepartmentSource && r.SourceId == query.DepartmentId)
            .WhereIf(query.Status is not null, r => r.Status == query.Status)
            .OrderByDescending(r => r.CreatedAt).Take(1000).ToListAsync(cancellationToken);
        if (scope is not null)
        {
            var warehouseIds = reservations.Select(r => r.WarehouseId).Distinct().ToList();
            var warehouses = await db.Warehouses.AsNoTracking().Where(w => warehouseIds.Contains(w.Id)).ToDictionaryAsync(w => w.Id, cancellationToken);
            reservations = reservations.Where(r => scope.Allows(warehouses[r.WarehouseId])
                                                   || (r.SourceType == StockReservation.DepartmentSource && scope.Departments.Contains(r.SourceId))).ToList();
        }
        var consumed = await poster.ConsumedAsync(reservations.Select(r => r.Id).ToList(), cancellationToken);
        return reservations.Select(r => View(r, consumed.GetValueOrDefault(r.Id))).ToList();
    }

    public async Task<Result<StockReservationViewDto>> Handle(CreateStockReservationCommand command, CancellationToken cancellationToken)
    {
        if (command.DepartmentId is null == command.ProjectId is null) return InventoryErrors.ReservationSourceNotAllowed;
        var warehouse = await db.Warehouses.AsNoTracking().FirstOrDefaultAsync(w => w.Id == command.WarehouseId, cancellationToken);
        if (warehouse is null) return CommonErrors.ReferenceNotFound(nameof(Warehouse), "warehouseId");
        if (await access.ScopeAsync(InventoryPermissions.ReservationManage, cancellationToken) is { } scope
            && !(command.DepartmentId is { } scopedDepartment && scope.Departments.Contains(scopedDepartment)) && !scope.Allows(warehouse))
            return command.DepartmentId is null
                ? CommonErrors.ReferenceNotFound(nameof(Warehouse), "warehouseId") // dự án: theo phạm vi kho
                : CommonErrors.ReferenceNotFound("Department", "departmentId"); // UAT-058: chỉ giữ chỗ cho đơn vị/kho được giao
        if (!warehouse.IsActive) return InventoryErrors.WarehouseInactive;
        string sourceType;
        Guid sourceId;
        if (command.DepartmentId is { } departmentId)
        {
            if (!await organization.DepartmentExistsAsync(departmentId, cancellationToken)) return CommonErrors.ReferenceNotFound("Department", "departmentId");
            (sourceType, sourceId) = (StockReservation.DepartmentSource, departmentId);
        }
        else
        {
            var project = await projects.GetProjectAsync(command.ProjectId!.Value, cancellationToken);
            if (project is null) return CommonErrors.ReferenceNotFound("Project", "projectId");
            if (!project.IsActive) return InventoryErrors.ProjectNotActive;
            (sourceType, sourceId) = (StockReservation.ProjectSource, project.Id);
        }
        var item = await db.Items.AsNoTracking().FirstOrDefaultAsync(i => i.Id == command.ItemId, cancellationToken);
        if (item is null) return CommonErrors.ReferenceNotFound(nameof(Item), "itemId");
        if (!item.IsActive) return InventoryErrors.ItemInactive;
        var today = clock.GetLocalToday();
        var factor = await poster.FactorAsync(item, command.Unit, today, cancellationToken);
        if (factor.IsFailure) return factor.Error;
        if (command.StockLotId is { } lotId)
        {
            if (!item.UsesLots) return InventoryErrors.LotNotAllowed;
            var lot = await db.StockLots.AsNoTracking().FirstOrDefaultAsync(l => l.Id == lotId, cancellationToken);
            if (lot is null || lot.ItemId != item.Id) return InventoryErrors.LotMismatch;
            if (!lot.IsUsableOn(today)) return InventoryErrors.LotNotUsable;
        }

        var quantity = Math.Round(command.Quantity * factor.Value, 4, MidpointRounding.AwayFromZero);
        var reservation = StockReservation.Create(currentUser.CompanyId, warehouse.Id, item.Id, command.StockLotId, quantity, sourceType, sourceId);
        db.StockReservations.Add(reservation);
        var applied = await ledger.ApplyAsync([new StockEffect(warehouse.Id, item.Id, command.StockLotId, 0, quantity)], today, true, cancellationToken);
        if (applied.IsFailure) return applied.Error; // vượt tồn khả dụng (FR-INV-005)
        var saved = await ledger.SaveAsync(cancellationToken);
        if (saved.IsFailure) return saved.Error;
        return View(reservation, 0);
    }

    public async Task<Result<StockReservationViewDto>> Handle(ReleaseStockReservationCommand command, CancellationToken cancellationToken)
    {
        var reservation = await db.StockReservations.FirstOrDefaultAsync(r => r.Id == command.Id, cancellationToken);
        if (reservation is null) return CommonErrors.NotFound(nameof(StockReservation));
        var warehouse = await db.Warehouses.AsNoTracking().FirstAsync(w => w.Id == reservation.WarehouseId, cancellationToken);
        if (await access.ScopeAsync(InventoryPermissions.ReservationManage, cancellationToken) is { } scope
            && !scope.Departments.Contains(reservation.SourceId) && !scope.Allows(warehouse))
            return CommonErrors.NotFound(nameof(StockReservation));
        var version = db.CheckAndTrackVersion(reservation, command.RowVersion);
        if (version.IsFailure) return version.Error;
        if (!reservation.IsOpen) return InventoryErrors.ReservationNotOpen;

        var consumed = (await poster.ConsumedAsync([reservation.Id], cancellationToken)).GetValueOrDefault(reservation.Id);
        reservation.Release();
        var applied = await ledger.ApplyAsync([new StockEffect(reservation.WarehouseId, reservation.ItemId, reservation.StockLotId, 0,
            -(reservation.Quantity - consumed))], clock.GetLocalToday(), true, cancellationToken);
        if (applied.IsFailure) return applied.Error;
        var saved = await ledger.SaveAsync(cancellationToken);
        if (saved.IsFailure) return saved.Error;
        return View(reservation, consumed);
    }

    private static StockReservationViewDto View(StockReservation reservation, decimal consumed) =>
        new(reservation.ToDto(), consumed, reservation.IsOpen ? reservation.Quantity - consumed : 0);
}
