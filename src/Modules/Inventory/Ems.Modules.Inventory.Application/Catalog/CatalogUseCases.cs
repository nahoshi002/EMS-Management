using Ems.BuildingBlocks.Application.Errors;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Paging;
using Ems.BuildingBlocks.Application.Persistence;
using Ems.BuildingBlocks.Application.Security;
using Ems.BuildingBlocks.Application.Validation;
using Ems.Modules.Inventory.Contracts;
using Ems.Modules.Inventory.Domain;
using Ems.Modules.Organization.Contracts;
using Ems.SharedKernel.Results;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace Ems.Modules.Inventory.Application.Catalog;

// FR-INV-001 (vật tư, đơn vị cơ sở, quy đổi), FR-INV-002 (kho theo đơn vị), FR-INV-004 (chất lượng lô), FR-INV-007 (ngưỡng theo vật tư kho).

[RequirePermission(InventoryPermissions.ItemRead)]
public sealed record ListItemsQuery(PageRequest Page, string? Search, ItemStatus? Status) : IQuery<PagedResult<ItemDto>>;

[RequirePermission(InventoryPermissions.ItemRead)]
public sealed record GetItemQuery(Guid Id) : IQuery<ItemDetailDto>;

[RequirePermission(InventoryPermissions.ItemManage)]
public sealed record CreateItemCommand(string Code, string Name, string BaseUnit, string TrackingType) : ICommand<ItemDetailDto>;

/// <summary>Mã không đổi; đơn vị cơ sở và cách theo dõi chỉ đổi khi vật tư chưa có chứng từ/giữ chỗ/số dư.</summary>
[RequirePermission(InventoryPermissions.ItemManage)]
public sealed record UpdateItemCommand(Guid Id, byte[] RowVersion, string Name, string BaseUnit, string TrackingType) : ICommand<ItemDetailDto>;

[RequirePermission(InventoryPermissions.ItemManage)]
public sealed record SetItemActiveCommand(Guid Id, byte[] RowVersion, bool Active) : ICommand<ItemDetailDto>;

[RequirePermission(InventoryPermissions.ItemManage)]
public sealed record AddUnitConversionCommand(Guid ItemId, string Unit, decimal Factor, DateOnly EffectiveFrom) : ICommand<ItemDetailDto>;

[RequirePermission(InventoryPermissions.ItemManage)]
public sealed record EndUnitConversionCommand(Guid Id, byte[] RowVersion, DateOnly LastDay) : ICommand<ItemDetailDto>;

[RequirePermission(InventoryPermissions.ItemRead)]
public sealed record ListItemWarehouseSettingsQuery(Guid? ItemId, Guid? WarehouseId) : IQuery<IReadOnlyList<ItemWarehouseSettingDto>>;

[RequirePermission(InventoryPermissions.ItemManage)]
public sealed record SaveItemWarehouseSettingCommand(Guid ItemId, Guid WarehouseId, decimal? MinQuantity, int? NearExpiryDays, int? SlowMovingDays)
    : ICommand<ItemWarehouseSettingDto>;

[RequirePermission(InventoryPermissions.WarehouseRead)]
/// <summary>Search: theo mã hoặc tên kho.</summary>
public sealed record ListWarehousesQuery(PageRequest Page, WarehouseStatus? Status, Guid? DepartmentId, string? Search = null)
    : IQuery<PagedResult<WarehouseDto>>;

[RequirePermission(InventoryPermissions.WarehouseRead)]
public sealed record GetWarehouseQuery(Guid Id) : IQuery<WarehouseDto>;

[RequirePermission(InventoryPermissions.WarehouseManage)]
public sealed record CreateWarehouseCommand(Guid DepartmentId, string Code, string Name) : ICommand<WarehouseDto>;

[RequirePermission(InventoryPermissions.WarehouseManage)]
public sealed record UpdateWarehouseCommand(Guid Id, byte[] RowVersion, Guid DepartmentId, string Name) : ICommand<WarehouseDto>;

/// <summary>Ngừng dùng kho còn tồn/giữ chỗ bị chặn.</summary>
[RequirePermission(InventoryPermissions.WarehouseManage)]
public sealed record SetWarehouseActiveCommand(Guid Id, byte[] RowVersion, bool Active) : ICommand<WarehouseDto>;

[RequirePermission(InventoryPermissions.ItemRead)]
public sealed record ListStockLotsQuery(Guid ItemId) : IQuery<IReadOnlyList<StockLotDto>>;

/// <summary>FR-INV-004: cách ly/không đạt → không cấp sử dụng thông thường; lý do ghi Audit_Log.</summary>
[RequirePermission(InventoryPermissions.LotQuality)]
public sealed record SetLotQualityCommand(Guid Id, byte[] RowVersion, string QualityStatus, string Reason) : ICommand<StockLotDto>;

internal sealed class SaveItemValidator : AbstractValidator<CreateItemCommand>
{
    public SaveItemValidator()
    {
        RuleFor(x => x.Code).RequiredText(30);
        RuleFor(x => x.Name).RequiredText(200);
        RuleFor(x => x.BaseUnit).RequiredText(30);
        RuleFor(x => x.TrackingType).IsEnumName(typeof(ItemTrackingType), caseSensitive: true).WithMessage(_ => Texts.T("Quantity, Lot hoặc Serial."));
    }
}

internal sealed class UpdateItemValidator : AbstractValidator<UpdateItemCommand>
{
    public UpdateItemValidator()
    {
        RuleFor(x => x.Name).RequiredText(200);
        RuleFor(x => x.BaseUnit).RequiredText(30);
        RuleFor(x => x.TrackingType).IsEnumName(typeof(ItemTrackingType), caseSensitive: true).WithMessage(_ => Texts.T("Quantity, Lot hoặc Serial."));
    }
}

internal sealed class AddUnitConversionValidator : AbstractValidator<AddUnitConversionCommand>
{
    public AddUnitConversionValidator()
    {
        RuleFor(x => x.Unit).RequiredText(30);
        RuleFor(x => x.Factor).GreaterThan(0).WithMessage(_ => Texts.T("Hệ số quy đổi phải dương (FR-INV-001)."));
    }
}

internal sealed class SaveWarehouseValidator : AbstractValidator<CreateWarehouseCommand>
{
    public SaveWarehouseValidator()
    {
        RuleFor(x => x.DepartmentId).RequiredId();
        RuleFor(x => x.Code).RequiredText(30);
        RuleFor(x => x.Name).RequiredText(200);
    }
}

internal sealed class SetLotQualityValidator : AbstractValidator<SetLotQualityCommand>
{
    public SetLotQualityValidator()
    {
        RuleFor(x => x.QualityStatus).IsEnumName(typeof(StockLotQualityStatus), caseSensitive: true).WithMessage(_ => Texts.T("Available, Quarantine hoặc Rejected."));
        RuleFor(x => x.Reason).RequiredText(500);
    }
}

internal sealed class CatalogHandlers(IInventoryDbContext db, ICurrentUser currentUser, IOrganizationModuleApi organization) :
    IQueryHandler<ListItemsQuery, PagedResult<ItemDto>>,
    IQueryHandler<GetItemQuery, ItemDetailDto>,
    ICommandHandler<CreateItemCommand, ItemDetailDto>,
    ICommandHandler<UpdateItemCommand, ItemDetailDto>,
    ICommandHandler<SetItemActiveCommand, ItemDetailDto>,
    ICommandHandler<AddUnitConversionCommand, ItemDetailDto>,
    ICommandHandler<EndUnitConversionCommand, ItemDetailDto>,
    IQueryHandler<ListItemWarehouseSettingsQuery, IReadOnlyList<ItemWarehouseSettingDto>>,
    ICommandHandler<SaveItemWarehouseSettingCommand, ItemWarehouseSettingDto>,
    IQueryHandler<ListWarehousesQuery, PagedResult<WarehouseDto>>,
    IQueryHandler<GetWarehouseQuery, WarehouseDto>,
    ICommandHandler<CreateWarehouseCommand, WarehouseDto>,
    ICommandHandler<UpdateWarehouseCommand, WarehouseDto>,
    ICommandHandler<SetWarehouseActiveCommand, WarehouseDto>,
    IQueryHandler<ListStockLotsQuery, IReadOnlyList<StockLotDto>>,
    ICommandHandler<SetLotQualityCommand, StockLotDto>
{
    private static readonly SortMap<Item> ItemSort = new SortMap<Item>().Add("code", i => i.Code).Add("name", i => i.Name).Default("code");
    private static readonly SortMap<Warehouse> WarehouseSort = new SortMap<Warehouse>().Add("code", w => w.Code).Add("name", w => w.Name).Default("code");

    public async Task<Result<PagedResult<ItemDto>>> Handle(ListItemsQuery query, CancellationToken cancellationToken)
    {
        var search = query.Search?.Trim();
        return await db.Items.AsNoTracking()
            .WhereIf(!string.IsNullOrEmpty(search), i => i.Code.Contains(search!) || i.Name.Contains(search!))
            .WhereIf(query.Status is not null, i => i.Status == query.Status)
            .ToPageAsync(query.Page, ItemSort, ItemMappings.Projection, cancellationToken);
    }

    public async Task<Result<ItemDetailDto>> Handle(GetItemQuery query, CancellationToken cancellationToken)
    {
        var item = await db.Items.AsNoTracking().FirstOrDefaultAsync(i => i.Id == query.Id, cancellationToken);
        return item is null ? CommonErrors.NotFound(nameof(Item)) : await DetailAsync(item, cancellationToken);
    }

    public async Task<Result<ItemDetailDto>> Handle(CreateItemCommand command, CancellationToken cancellationToken)
    {
        var code = command.Code.Trim();
        if (await db.Items.AnyAsync(i => i.Code == code, cancellationToken)) return CommonErrors.DuplicateCode(nameof(Item), code);
        var item = Item.Create(currentUser.CompanyId, code, command.Name, command.BaseUnit, Enum.Parse<ItemTrackingType>(command.TrackingType));
        db.Items.Add(item);
        await db.SaveChangesAsync(cancellationToken);
        return await DetailAsync(item, cancellationToken);
    }

    public async Task<Result<ItemDetailDto>> Handle(UpdateItemCommand command, CancellationToken cancellationToken)
    {
        var item = await db.Items.FirstOrDefaultAsync(i => i.Id == command.Id, cancellationToken);
        if (item is null) return CommonErrors.NotFound(nameof(Item));
        var version = db.CheckAndTrackVersion(item, command.RowVersion);
        if (version.IsFailure) return version.Error;
        var tracking = Enum.Parse<ItemTrackingType>(command.TrackingType);
        if ((tracking != item.TrackingType || !string.Equals(command.BaseUnit.Trim(), item.BaseUnit, StringComparison.Ordinal))
            && await InUseAsync(item.Id, cancellationToken))
            return InventoryErrors.ItemInUse;
        item.Update(command.Name, command.BaseUnit, tracking);
        await db.SaveChangesAsync(cancellationToken);
        return await DetailAsync(item, cancellationToken);
    }

    public async Task<Result<ItemDetailDto>> Handle(SetItemActiveCommand command, CancellationToken cancellationToken)
    {
        var item = await db.Items.FirstOrDefaultAsync(i => i.Id == command.Id, cancellationToken);
        if (item is null) return CommonErrors.NotFound(nameof(Item));
        var version = db.CheckAndTrackVersion(item, command.RowVersion);
        if (version.IsFailure) return version.Error;
        if (command.Active) item.Activate(); else item.Deactivate();
        await db.SaveChangesAsync(cancellationToken);
        return await DetailAsync(item, cancellationToken);
    }

    public async Task<Result<ItemDetailDto>> Handle(AddUnitConversionCommand command, CancellationToken cancellationToken)
    {
        var item = await db.Items.FirstOrDefaultAsync(i => i.Id == command.ItemId, cancellationToken);
        if (item is null) return CommonErrors.NotFound(nameof(Item));
        var unit = command.Unit.Trim();
        if (item.IsBaseUnit(unit)) return Error.Validation("unit", "Đơn vị cơ sở không cần quy đổi.");
        var existing = await db.ItemUnitConversions.AsNoTracking().Where(c => c.ItemId == item.Id && c.Unit == unit).ToListAsync(cancellationToken);
        if (existing.Any(c => c.EffectiveTo is null || c.EffectiveTo >= command.EffectiveFrom)) return InventoryErrors.ConversionOverlap;
        db.ItemUnitConversions.Add(ItemUnitConversion.Create(currentUser.CompanyId, item.Id, unit, command.Factor, command.EffectiveFrom));
        db.LockForUpdate(item); // hai quy đổi song song cùng đơn vị không cùng được thêm
        await db.SaveChangesAsync(cancellationToken);
        return await DetailAsync(item, cancellationToken);
    }

    public async Task<Result<ItemDetailDto>> Handle(EndUnitConversionCommand command, CancellationToken cancellationToken)
    {
        var conversion = await db.ItemUnitConversions.FirstOrDefaultAsync(c => c.Id == command.Id, cancellationToken);
        if (conversion is null) return CommonErrors.NotFound(nameof(ItemUnitConversion));
        var version = db.CheckAndTrackVersion(conversion, command.RowVersion);
        if (version.IsFailure) return version.Error;
        conversion.End(command.LastDay); // dòng chứng từ đã lưu theo đơn vị cơ sở: không bị quy đổi lại
        await db.SaveChangesAsync(cancellationToken);
        var item = await db.Items.AsNoTracking().FirstAsync(i => i.Id == conversion.ItemId, cancellationToken);
        return await DetailAsync(item, cancellationToken);
    }

    public async Task<Result<IReadOnlyList<ItemWarehouseSettingDto>>> Handle(ListItemWarehouseSettingsQuery query, CancellationToken cancellationToken) =>
        Result.Success<IReadOnlyList<ItemWarehouseSettingDto>>(await db.ItemWarehouseSettings.AsNoTracking()
            .WhereIf(query.ItemId is not null, s => s.ItemId == query.ItemId)
            .WhereIf(query.WarehouseId is not null, s => s.WarehouseId == query.WarehouseId)
            .Select(ItemWarehouseSettingMappings.Projection).ToListAsync(cancellationToken));

    public async Task<Result<ItemWarehouseSettingDto>> Handle(SaveItemWarehouseSettingCommand command, CancellationToken cancellationToken)
    {
        if (!await db.Items.AnyAsync(i => i.Id == command.ItemId, cancellationToken)) return CommonErrors.ReferenceNotFound(nameof(Item), "itemId");
        if (!await db.Warehouses.AnyAsync(w => w.Id == command.WarehouseId, cancellationToken))
            return CommonErrors.ReferenceNotFound(nameof(Warehouse), "warehouseId");
        var setting = await db.ItemWarehouseSettings.FirstOrDefaultAsync(s => s.ItemId == command.ItemId && s.WarehouseId == command.WarehouseId,
            cancellationToken);
        if (setting is null)
        {
            setting = ItemWarehouseSetting.Create(currentUser.CompanyId, command.ItemId, command.WarehouseId);
            db.ItemWarehouseSettings.Add(setting);
        }
        setting.Set(command.MinQuantity, command.NearExpiryDays, command.SlowMovingDays);
        await db.SaveChangesAsync(cancellationToken);
        return setting.ToDto();
    }

    public async Task<Result<PagedResult<WarehouseDto>>> Handle(ListWarehousesQuery query, CancellationToken cancellationToken) =>
        await db.Warehouses.AsNoTracking()
            .WhereIf(query.Status is not null, w => w.Status == query.Status)
            .WhereIf(query.DepartmentId is not null, w => w.DepartmentId == query.DepartmentId)
            .WhereIf(!string.IsNullOrWhiteSpace(query.Search), w => w.Code.Contains(query.Search!.Trim()) || w.Name.Contains(query.Search!.Trim()))
            .ToPageAsync(query.Page, WarehouseSort, WarehouseMappings.Projection, cancellationToken);

    public async Task<Result<WarehouseDto>> Handle(GetWarehouseQuery query, CancellationToken cancellationToken) =>
        await db.Warehouses.AsNoTracking().Where(w => w.Id == query.Id).Select(WarehouseMappings.Projection).FirstOrDefaultAsync(cancellationToken)
            is { } dto ? dto : CommonErrors.NotFound(nameof(Warehouse));

    public async Task<Result<WarehouseDto>> Handle(CreateWarehouseCommand command, CancellationToken cancellationToken)
    {
        var code = command.Code.Trim();
        if (await db.Warehouses.AnyAsync(w => w.Code == code, cancellationToken)) return CommonErrors.DuplicateCode(nameof(Warehouse), code);
        if (!await organization.DepartmentExistsAsync(command.DepartmentId, cancellationToken)) return CommonErrors.ReferenceNotFound("Department", "departmentId");
        var warehouse = Warehouse.Create(currentUser.CompanyId, command.DepartmentId, code, command.Name);
        db.Warehouses.Add(warehouse);
        await db.SaveChangesAsync(cancellationToken);
        return warehouse.ToDto();
    }

    public async Task<Result<WarehouseDto>> Handle(UpdateWarehouseCommand command, CancellationToken cancellationToken)
    {
        var warehouse = await db.Warehouses.FirstOrDefaultAsync(w => w.Id == command.Id, cancellationToken);
        if (warehouse is null) return CommonErrors.NotFound(nameof(Warehouse));
        var version = db.CheckAndTrackVersion(warehouse, command.RowVersion);
        if (version.IsFailure) return version.Error;
        if (command.DepartmentId != warehouse.DepartmentId && !await organization.DepartmentExistsAsync(command.DepartmentId, cancellationToken))
            return CommonErrors.ReferenceNotFound("Department", "departmentId");
        warehouse.Update(command.DepartmentId, command.Name);
        await db.SaveChangesAsync(cancellationToken);
        return warehouse.ToDto();
    }

    public async Task<Result<WarehouseDto>> Handle(SetWarehouseActiveCommand command, CancellationToken cancellationToken)
    {
        var warehouse = await db.Warehouses.FirstOrDefaultAsync(w => w.Id == command.Id, cancellationToken);
        if (warehouse is null) return CommonErrors.NotFound(nameof(Warehouse));
        var version = db.CheckAndTrackVersion(warehouse, command.RowVersion);
        if (version.IsFailure) return version.Error;
        if (command.Active) warehouse.Activate();
        else
        {
            if (await db.StockBalances.AnyAsync(b => b.WarehouseId == warehouse.Id && (b.PhysicalQuantity != 0 || b.ReservedQuantity != 0), cancellationToken))
                return Error.Conflict("INV_WAREHOUSE_NOT_EMPTY", "Kho còn tồn hoặc giữ chỗ: chuyển/xuất hết trước khi ngừng dùng.");
            warehouse.Deactivate();
        }
        await db.SaveChangesAsync(cancellationToken);
        return warehouse.ToDto();
    }

    public async Task<Result<IReadOnlyList<StockLotDto>>> Handle(ListStockLotsQuery query, CancellationToken cancellationToken) =>
        Result.Success<IReadOnlyList<StockLotDto>>(await db.StockLots.AsNoTracking().Where(l => l.ItemId == query.ItemId)
            .OrderBy(l => l.ExpiryDate == null).ThenBy(l => l.ExpiryDate).ThenBy(l => l.Number)
            .Select(StockLotMappings.Projection).ToListAsync(cancellationToken));

    public async Task<Result<StockLotDto>> Handle(SetLotQualityCommand command, CancellationToken cancellationToken)
    {
        var lot = await db.StockLots.FirstOrDefaultAsync(l => l.Id == command.Id, cancellationToken);
        if (lot is null) return CommonErrors.NotFound(nameof(StockLot));
        var version = db.CheckAndTrackVersion(lot, command.RowVersion);
        if (version.IsFailure) return version.Error;
        var before = lot.QualityStatus;
        lot.SetQuality(Enum.Parse<StockLotQualityStatus>(command.QualityStatus));
        db.RecordAccess("Stock_Lot", lot.Id, "Set_Quality", new { before = before.ToString(), after = command.QualityStatus, reason = command.Reason.Trim() });
        await db.SaveChangesAsync(cancellationToken);
        return lot.ToDto();
    }

    private async Task<bool> InUseAsync(Guid itemId, CancellationToken cancellationToken) =>
        await db.StockMovementLines.AnyAsync(l => l.ItemId == itemId, cancellationToken)
        || await db.StockReservations.AnyAsync(r => r.ItemId == itemId, cancellationToken)
        || await db.StockBalances.AnyAsync(b => b.ItemId == itemId, cancellationToken);

    private async Task<ItemDetailDto> DetailAsync(Item item, CancellationToken cancellationToken)
    {
        var conversions = await db.ItemUnitConversions.AsNoTracking().Where(c => c.ItemId == item.Id).OrderBy(c => c.Unit).ThenBy(c => c.EffectiveFrom)
            .Select(ItemUnitConversionMappings.Projection).ToListAsync(cancellationToken);
        return new ItemDetailDto(item.ToDto(), conversions, await InUseAsync(item.Id, cancellationToken));
    }
}
