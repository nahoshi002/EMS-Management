using Ems.BuildingBlocks.Application.Errors;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Paging;
using Ems.BuildingBlocks.Application.Persistence;
using Ems.BuildingBlocks.Application.Security;
using Ems.BuildingBlocks.Application.Validation;
using Ems.Modules.Inventory.Contracts;
using Ems.Modules.Inventory.Domain;
using Ems.SharedKernel.Results;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace Ems.Modules.Inventory.Application.Movements;

// FR-INV-003 (nhận, cấp, hoàn trả, chuyển kho hai vế), FR-INV-004 (lô, hạn dùng, sê-ri), FR-INV-005 (giữ chỗ, khả dụng), BR-INV-01,
// API-INV-01..05, UAT-059..061, UAT-X-017.

[RequirePermission(InventoryPermissions.MovementRead)]
/// <summary>Search: theo số chứng từ hoặc mã/tên kho (kho xuất hoặc kho đến).</summary>
public sealed record ListStockMovementsQuery(PageRequest Page, StockMovementType? Type, StockMovementStatus? Status, Guid? WarehouseId, string? Search = null)
    : IQuery<PagedResult<StockMovementDto>>;

[RequirePermission(InventoryPermissions.MovementRead)]
public sealed record GetStockMovementQuery(Guid Id) : IQuery<StockMovementDetailDto>;

/// <summary>API-INV-02: phiếu nháp (không đổi tồn).</summary>
[RequirePermission(InventoryPermissions.MovementCreate)]
public sealed record CreateStockMovementCommand(string Type, Guid WarehouseId, Guid? DestinationWarehouseId, string Number, DateTimeOffset OccurredAt,
    IReadOnlyList<StockMovementLineInput> Lines) : ICommand<StockMovementDetailDto>;

/// <summary>API-INV-04: sửa phiếu nháp (If-Match), thay toàn bộ dòng.</summary>
[RequirePermission(InventoryPermissions.MovementCreate)]
public sealed record UpdateStockMovementCommand(Guid Id, byte[] RowVersion, Guid WarehouseId, Guid? DestinationWarehouseId, DateTimeOffset OccurredAt,
    IReadOnlyList<StockMovementLineInput> Lines) : ICommand<StockMovementDetailDto>;

/// <summary>API-INV-05: ghi sổ phiếu (chốt 2026-11-12: ghi ngay, không qua SYS – chỉ điều chỉnh kiểm kê qua SYS).</summary>
[RequirePermission(InventoryPermissions.MovementSubmit)]
public sealed record SubmitStockMovementCommand(Guid Id, byte[] RowVersion) : ICommand<StockMovementDetailDto>;

[RequirePermission(InventoryPermissions.MovementCreate)]
public sealed record CancelStockMovementCommand(Guid Id, byte[] RowVersion) : ICommand<StockMovementDetailDto>;

/// <summary>Đảo chứng từ đã ghi sổ bằng chứng từ đối ứng; lý do ghi Audit_Log.</summary>
[RequirePermission(InventoryPermissions.MovementReverse)]
public sealed record ReverseStockMovementCommand(Guid Id, byte[] RowVersion, string Reason) : ICommand<StockMovementDetailDto>;

internal sealed class MovementLinesValidator : AbstractValidator<IReadOnlyList<StockMovementLineInput>>
{
    public MovementLinesValidator()
    {
        RuleFor(x => x).NotEmpty().WithMessage(_ => Texts.T("Chứng từ cần ít nhất một dòng."));
        RuleForEach(x => x).ChildRules(l =>
        {
            l.RuleFor(x => x.ItemId).RequiredId();
            l.RuleFor(x => x.Quantity).GreaterThan(0);
            l.RuleFor(x => x.UnitPrice).GreaterThanOrEqualTo(0).When(x => x.UnitPrice is not null);
            l.RuleFor(x => x.Unit).MaximumLength(30);
            l.RuleFor(x => x.LotNumber).MaximumLength(100);
        });
    }
}

internal sealed class CreateStockMovementValidator : AbstractValidator<CreateStockMovementCommand>
{
    public CreateStockMovementValidator()
    {
        RuleFor(x => x.Type).Must(t => Enum.TryParse<StockMovementType>(t, false, out var type)
                                       && type is StockMovementType.Receipt or StockMovementType.Issue or StockMovementType.Return or StockMovementType.Transfer)
            .WithMessage(_ => Texts.T("Loại: Receipt, Issue, Return, Transfer (điều chỉnh qua kiểm kê, đảo qua Reverse)."));
        RuleFor(x => x.WarehouseId).RequiredId();
        RuleFor(x => x.Number).RequiredText(50);
        RuleFor(x => x.Lines).SetValidator(new MovementLinesValidator());
    }
}

internal sealed class UpdateStockMovementValidator : AbstractValidator<UpdateStockMovementCommand>
{
    public UpdateStockMovementValidator()
    {
        RuleFor(x => x.WarehouseId).RequiredId();
        RuleFor(x => x.Lines).SetValidator(new MovementLinesValidator());
    }
}

internal sealed class ReverseStockMovementValidator : AbstractValidator<ReverseStockMovementCommand>
{
    public ReverseStockMovementValidator() => RuleFor(x => x.Reason).RequiredText(500);
}

internal sealed class StockMovementHandlers(
    IInventoryDbContext db,
    ICurrentUser currentUser,
    InvAccess access,
    StockLedger ledger,
    MovementPoster poster) :
    IQueryHandler<ListStockMovementsQuery, PagedResult<StockMovementDto>>,
    IQueryHandler<GetStockMovementQuery, StockMovementDetailDto>,
    ICommandHandler<CreateStockMovementCommand, StockMovementDetailDto>,
    ICommandHandler<UpdateStockMovementCommand, StockMovementDetailDto>,
    ICommandHandler<SubmitStockMovementCommand, StockMovementDetailDto>,
    ICommandHandler<CancelStockMovementCommand, StockMovementDetailDto>,
    ICommandHandler<ReverseStockMovementCommand, StockMovementDetailDto>
{
    private static readonly SortMap<StockMovement> Sort = new SortMap<StockMovement>().Add("number", m => m.Number)
        .Add("occurredAt", m => m.OccurredAt).Add("createdAt", m => m.CreatedAt).Default("-occurredAt");

    public async Task<Result<PagedResult<StockMovementDto>>> Handle(ListStockMovementsQuery query, CancellationToken cancellationToken)
    {
        var warehouses = await access.WarehouseIdsAsync(db, InventoryPermissions.MovementRead, cancellationToken);
        var ids = warehouses?.ToList();
        return await db.StockMovements.AsNoTracking()
            .WhereIf(ids is not null, m => ids!.Contains(m.WarehouseId) || (m.DestinationWarehouseId != null && ids!.Contains(m.DestinationWarehouseId.Value)))
            .WhereIf(query.Type is not null, m => m.Type == query.Type)
            .WhereIf(query.Status is not null, m => m.Status == query.Status)
            .WhereIf(query.WarehouseId is not null, m => m.WarehouseId == query.WarehouseId || m.DestinationWarehouseId == query.WarehouseId)
            .WhereIf(!string.IsNullOrWhiteSpace(query.Search), m => m.Number.Contains(query.Search!.Trim())
                || db.Warehouses.Any(w => (w.Id == m.WarehouseId || w.Id == m.DestinationWarehouseId)
                    && (w.Code.Contains(query.Search!.Trim()) || w.Name.Contains(query.Search!.Trim()))))
            .ToPageAsync(query.Page, Sort, StockMovementMappings.Projection, cancellationToken);
    }

    public async Task<Result<StockMovementDetailDto>> Handle(GetStockMovementQuery query, CancellationToken cancellationToken)
    {
        var movement = await db.StockMovements.AsNoTracking().FirstOrDefaultAsync(m => m.Id == query.Id, cancellationToken);
        if (movement is null || !await CanSeeAsync(InventoryPermissions.MovementRead, movement, cancellationToken))
            return CommonErrors.NotFound(nameof(StockMovement));
        return await MovementDetails.BuildAsync(db, movement, cancellationToken);
    }

    public async Task<Result<StockMovementDetailDto>> Handle(CreateStockMovementCommand command, CancellationToken cancellationToken)
    {
        var type = Enum.Parse<StockMovementType>(command.Type);
        var check = await CheckWarehousesAsync(command.WarehouseId, command.DestinationWarehouseId, cancellationToken);
        if (check.IsFailure) return check.Error;
        var number = command.Number.Trim();
        if (await db.StockMovements.AnyAsync(m => m.Number == number, cancellationToken)) return CommonErrors.DuplicateCode(nameof(StockMovement), number);

        var movement = StockMovement.CreateDraft(currentUser.CompanyId, type, command.WarehouseId, command.DestinationWarehouseId, number, command.OccurredAt);
        var lines = await poster.BuildLinesAsync(movement, command.Lines, cancellationToken);
        if (lines.IsFailure) return lines.Error;
        db.StockMovements.Add(movement);
        foreach (var line in lines.Value) db.StockMovementLines.Add(line);
        await db.SaveChangesAsync(cancellationToken);
        return await MovementDetails.BuildAsync(db, movement, cancellationToken);
    }

    public async Task<Result<StockMovementDetailDto>> Handle(UpdateStockMovementCommand command, CancellationToken cancellationToken)
    {
        var loaded = await LoadDraftAsync(command.Id, command.RowVersion, InventoryPermissions.MovementCreate, cancellationToken);
        if (loaded.IsFailure) return loaded.Error;
        var movement = loaded.Value;
        var check = await CheckWarehousesAsync(command.WarehouseId, command.DestinationWarehouseId, cancellationToken);
        if (check.IsFailure) return check.Error;
        movement.Set(command.WarehouseId, command.DestinationWarehouseId, command.OccurredAt);
        var lines = await poster.BuildLinesAsync(movement, command.Lines, cancellationToken);
        if (lines.IsFailure) return lines.Error;
        foreach (var old in await db.StockMovementLines.Where(l => l.StockMovementId == movement.Id && l.Quantity != 0).ToListAsync(cancellationToken))
            old.Remove();
        foreach (var line in lines.Value) db.StockMovementLines.Add(line);
        db.LockForUpdate(movement);
        await db.SaveChangesAsync(cancellationToken);
        return await MovementDetails.BuildAsync(db, movement, cancellationToken);
    }

    public async Task<Result<StockMovementDetailDto>> Handle(SubmitStockMovementCommand command, CancellationToken cancellationToken)
    {
        var loaded = await LoadDraftAsync(command.Id, command.RowVersion, InventoryPermissions.MovementSubmit, cancellationToken);
        if (loaded.IsFailure) return loaded.Error;
        var movement = loaded.Value;
        var lines = await db.StockMovementLines.Where(l => l.StockMovementId == movement.Id).ToListAsync(cancellationToken);
        var posted = await poster.PostAsync(movement, lines, cancellationToken);
        if (posted.IsFailure) return posted.Error;
        var saved = await ledger.SaveAsync(cancellationToken);
        if (saved.IsFailure) return saved.Error;
        return await MovementDetails.BuildAsync(db, movement, cancellationToken);
    }

    public async Task<Result<StockMovementDetailDto>> Handle(CancelStockMovementCommand command, CancellationToken cancellationToken)
    {
        var loaded = await LoadDraftAsync(command.Id, command.RowVersion, InventoryPermissions.MovementCreate, cancellationToken);
        if (loaded.IsFailure) return loaded.Error;
        loaded.Value.Cancel();
        await db.SaveChangesAsync(cancellationToken);
        return await MovementDetails.BuildAsync(db, loaded.Value, cancellationToken);
    }

    public async Task<Result<StockMovementDetailDto>> Handle(ReverseStockMovementCommand command, CancellationToken cancellationToken)
    {
        var movement = await db.StockMovements.FirstOrDefaultAsync(m => m.Id == command.Id, cancellationToken);
        if (movement is null || !await CanSeeAsync(InventoryPermissions.MovementReverse, movement, cancellationToken))
            return CommonErrors.NotFound(nameof(StockMovement));
        var version = db.CheckAndTrackVersion(movement, command.RowVersion);
        if (version.IsFailure) return version.Error;
        var reversal = await poster.ReverseAsync(movement, Guid.NewGuid(), cancellationToken);
        if (reversal.IsFailure) return reversal.Error;
        db.RecordAccess("Stock_Movement", movement.Id, "Reverse", new { reason = command.Reason.Trim(), reversalId = reversal.Value.Id });
        var saved = await ledger.SaveAsync(cancellationToken);
        if (saved.IsFailure) return saved.Error;
        return await MovementDetails.BuildAsync(db, reversal.Value, cancellationToken);
    }

    /// <summary>Kho nguồn trong phạm vi quyền, đang dùng; kho đích (chuyển kho) tồn tại, đang dùng.</summary>
    private async Task<Result> CheckWarehousesAsync(Guid warehouseId, Guid? destinationId, CancellationToken cancellationToken)
    {
        var warehouse = await db.Warehouses.AsNoTracking().FirstOrDefaultAsync(w => w.Id == warehouseId, cancellationToken);
        if (warehouse is null || !await access.CanUseAsync(InventoryPermissions.MovementCreate, warehouse, cancellationToken))
            return CommonErrors.ReferenceNotFound(nameof(Warehouse), "warehouseId");
        if (!warehouse.IsActive) return InventoryErrors.WarehouseInactive;
        if (destinationId is { } d)
        {
            var destination = await db.Warehouses.AsNoTracking().FirstOrDefaultAsync(w => w.Id == d, cancellationToken);
            if (destination is null) return CommonErrors.ReferenceNotFound(nameof(Warehouse), "destinationWarehouseId");
            if (!destination.IsActive) return InventoryErrors.WarehouseInactive;
        }
        return Result.Success();
    }

    private async Task<Result<StockMovement>> LoadDraftAsync(Guid id, byte[] rowVersion, string permission, CancellationToken cancellationToken)
    {
        var movement = await db.StockMovements.FirstOrDefaultAsync(m => m.Id == id, cancellationToken);
        if (movement is null || !await CanSeeAsync(permission, movement, cancellationToken)) return CommonErrors.NotFound(nameof(StockMovement));
        var version = db.CheckAndTrackVersion(movement, rowVersion);
        if (version.IsFailure) return version.Error;
        return movement.IsDraft ? movement : InventoryErrors.MovementNotDraft;
    }

    /// <summary>Thao tác/xem theo kho nguồn (UAT-058); xem thêm theo kho đích của phiếu chuyển.</summary>
    private async Task<bool> CanSeeAsync(string permission, StockMovement movement, CancellationToken cancellationToken)
    {
        if (await access.ScopeAsync(permission, cancellationToken) is not { } scope) return true;
        var ids = new List<Guid> { movement.WarehouseId };
        if (permission == InventoryPermissions.MovementRead && movement.DestinationWarehouseId is { } d) ids.Add(d);
        var warehouses = await db.Warehouses.AsNoTracking().Where(w => ids.Contains(w.Id)).ToListAsync(cancellationToken);
        return warehouses.Any(scope.Allows);
    }
}

internal static class MovementDetails
{
    public static async Task<StockMovementDetailDto> BuildAsync(IInventoryDbContext db, StockMovement movement, CancellationToken cancellationToken)
    {
        var lines = await db.StockMovementLines.AsNoTracking().Where(l => l.StockMovementId == movement.Id && l.Quantity != 0).OrderBy(l => l.CreatedAt)
            .Select(StockMovementLineMappings.Projection).ToListAsync(cancellationToken);
        Guid? reversal = null;
        if (movement.Status == StockMovementStatus.Reversed && lines.Count > 0)
        {
            var first = (Guid?)lines[0].Id;
            reversal = await (from l in db.StockMovementLines.AsNoTracking()
                              join m in db.StockMovements.AsNoTracking() on l.StockMovementId equals m.Id
                              where l.SourceLineId == first && m.Type == StockMovementType.Reversal
                              select (Guid?)m.Id).FirstOrDefaultAsync(cancellationToken);
        }
        return new StockMovementDetailDto(movement.ToDto(), lines, reversal);
    }
}
