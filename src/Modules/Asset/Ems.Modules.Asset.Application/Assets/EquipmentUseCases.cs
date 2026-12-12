using Ems.BuildingBlocks.Application.Errors;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Paging;
using Ems.BuildingBlocks.Application.Persistence;
using Ems.BuildingBlocks.Application.Security;
using Ems.BuildingBlocks.Application.Validation;
using Ems.Modules.Asset.Contracts;
using Ems.Modules.Asset.Domain;
using Ems.Modules.Inventory.Contracts;
using Ems.SharedKernel.Results;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace Ems.Modules.Asset.Application.Assets;

// API-AST-01..04 · FR-AST-001 (mã duy nhất, sê-ri trùng kiểm tra trước ghi nhận mới), CL07 (Equipment_Change_Technical_Status).
// Vị trí, người quản lý theo FR-AST-001 lấy từ bàn giao hiện hành (Equipment_Assignment) – sổ 06 không có cột riêng.

// ---- Equipment_Type ----

[RequirePermission(AssetPermissions.EquipmentType.Read)]
public sealed record ListEquipmentTypesQuery(PageRequest Page, string? Search, EquipmentTypePolicyStatus? Status) : IQuery<PagedResult<EquipmentTypeDto>>;

[RequirePermission(AssetPermissions.EquipmentType.Read)]
public sealed record GetEquipmentTypeQuery(Guid Id) : IQuery<EquipmentTypeDto>;

[RequirePermission(AssetPermissions.EquipmentType.Manage)]
public sealed record CreateEquipmentTypeCommand(string Code, string Name) : ICommand<EquipmentTypeDto>;

[RequirePermission(AssetPermissions.EquipmentType.Manage)]
public sealed record UpdateEquipmentTypeCommand(Guid Id, byte[] RowVersion, string Code, string Name) : ICommand<EquipmentTypeDto>;

[RequirePermission(AssetPermissions.EquipmentType.Manage)]
public sealed record ChangeEquipmentTypeStatusCommand(Guid Id, byte[] RowVersion, EquipmentTypePolicyStatus Status) : ICommand<EquipmentTypeDto>;

internal sealed class SaveEquipmentTypeValidator : AbstractValidator<CreateEquipmentTypeCommand>
{
    public SaveEquipmentTypeValidator()
    {
        RuleFor(x => x.Code).RequiredText(30);
        RuleFor(x => x.Name).RequiredText(200);
    }
}

internal sealed class EquipmentTypeHandlers(IAssetDbContext db, ICurrentUser currentUser) :
    IQueryHandler<ListEquipmentTypesQuery, PagedResult<EquipmentTypeDto>>,
    IQueryHandler<GetEquipmentTypeQuery, EquipmentTypeDto>,
    ICommandHandler<CreateEquipmentTypeCommand, EquipmentTypeDto>,
    ICommandHandler<UpdateEquipmentTypeCommand, EquipmentTypeDto>,
    ICommandHandler<ChangeEquipmentTypeStatusCommand, EquipmentTypeDto>
{
    private static readonly SortMap<EquipmentType> Sort = new SortMap<EquipmentType>()
        .Add("code", t => t.Code).Add("name", t => t.Name).Add("status", t => t.PolicyStatus).Default("code");

    public Task<Result<PagedResult<EquipmentTypeDto>>> Handle(ListEquipmentTypesQuery query, CancellationToken cancellationToken)
    {
        var search = query.Search?.Trim();
        return db.EquipmentTypes.AsNoTracking()
            .WhereIf(!string.IsNullOrEmpty(search), t => t.Code.Contains(search!) || t.Name.Contains(search!))
            .WhereIf(query.Status.HasValue, t => t.PolicyStatus == query.Status)
            .ToPageAsync(query.Page, Sort, EquipmentTypeMappings.Projection, cancellationToken);
    }

    public async Task<Result<EquipmentTypeDto>> Handle(GetEquipmentTypeQuery query, CancellationToken cancellationToken)
    {
        var type = await db.EquipmentTypes.AsNoTracking().Where(t => t.Id == query.Id).Select(EquipmentTypeMappings.Projection)
            .FirstOrDefaultAsync(cancellationToken);
        return type is null ? CommonErrors.NotFound(nameof(EquipmentType)) : type;
    }

    public async Task<Result<EquipmentTypeDto>> Handle(CreateEquipmentTypeCommand command, CancellationToken cancellationToken)
    {
        var code = command.Code.Trim();
        if (await db.EquipmentTypes.AnyAsync(t => t.Code == code, cancellationToken)) return CommonErrors.DuplicateCode(nameof(EquipmentType), code);

        var type = EquipmentType.Create(currentUser.CompanyId, code, command.Name);
        db.EquipmentTypes.Add(type);
        await db.SaveChangesAsync(cancellationToken);
        return type.ToDto();
    }

    public async Task<Result<EquipmentTypeDto>> Handle(UpdateEquipmentTypeCommand command, CancellationToken cancellationToken)
    {
        var type = await db.EquipmentTypes.FirstOrDefaultAsync(t => t.Id == command.Id, cancellationToken);
        if (type is null) return CommonErrors.NotFound(nameof(EquipmentType));
        var version = db.CheckAndTrackVersion(type, command.RowVersion);
        if (version.IsFailure) return version.Error;

        var code = command.Code.Trim();
        if (await db.EquipmentTypes.AnyAsync(t => t.Code == code && t.Id != command.Id, cancellationToken))
            return CommonErrors.DuplicateCode(nameof(EquipmentType), code);

        type.Update(code, command.Name);
        await db.SaveChangesAsync(cancellationToken);
        return type.ToDto();
    }

    public async Task<Result<EquipmentTypeDto>> Handle(ChangeEquipmentTypeStatusCommand command, CancellationToken cancellationToken)
    {
        var type = await db.EquipmentTypes.FirstOrDefaultAsync(t => t.Id == command.Id, cancellationToken);
        if (type is null) return CommonErrors.NotFound(nameof(EquipmentType));
        var version = db.CheckAndTrackVersion(type, command.RowVersion);
        if (version.IsFailure) return version.Error;

        type.ChangeStatus(command.Status);
        await db.SaveChangesAsync(cancellationToken);
        return type.ToDto();
    }
}

// ---- Equipment ----

/// <summary>API-AST-01. <paramref name="DepartmentId"/> = đơn vị đang giữ (bàn giao đã nhận, còn hiệu lực lúc truy vấn).</summary>
[RequirePermission(AssetPermissions.Equipment.Read)]
public sealed record ListEquipmentQuery(PageRequest Page, string? Search, Guid? TypeId, EquipmentLifecycleStatus? LifecycleStatus,
    EquipmentTechnicalStatus? TechnicalStatus, Guid? DepartmentId, bool NotOperational = false) : IQuery<PagedResult<EquipmentDto>>;

[RequirePermission(AssetPermissions.Equipment.Read)]
public sealed record GetEquipmentQuery(Guid Id) : IQuery<EquipmentDto>;

[RequirePermission(AssetPermissions.Equipment.Create)]
public sealed record CreateEquipmentCommand(Guid TypeId, string Code, string Name, string? Model, string? SerialNumber, Guid? ItemId = null)
    : ICommand<EquipmentDto>;

[RequirePermission(AssetPermissions.Equipment.Update)]
public sealed record UpdateEquipmentCommand(Guid Id, byte[] RowVersion, Guid TypeId, string Code, string Name, string? Model,
    string? SerialNumber, Guid? ItemId = null) : ICommand<EquipmentDto>;

/// <summary>CL07: đổi tình trạng kỹ thuật trực tiếp. Về Operational khi còn báo hỏng/bảo trì dang dở bị chặn (FR-AST-005).</summary>
[RequirePermission(AssetPermissions.Equipment.TechnicalStatus)]
public sealed record ChangeTechnicalStatusCommand(Guid Id, byte[] RowVersion, EquipmentTechnicalStatus Status) : ICommand<EquipmentDto>;

internal sealed class CreateEquipmentValidator : AbstractValidator<CreateEquipmentCommand>
{
    public CreateEquipmentValidator()
    {
        RuleFor(x => x.TypeId).RequiredId();
        RuleFor(x => x.Code).RequiredText(30);
        RuleFor(x => x.Name).RequiredText(200);
        RuleFor(x => x.Model).OptionalText(100);
        RuleFor(x => x.SerialNumber).OptionalText(150);
    }
}

internal sealed class UpdateEquipmentValidator : AbstractValidator<UpdateEquipmentCommand>
{
    public UpdateEquipmentValidator()
    {
        RuleFor(x => x.TypeId).RequiredId();
        RuleFor(x => x.Code).RequiredText(30);
        RuleFor(x => x.Name).RequiredText(200);
        RuleFor(x => x.Model).OptionalText(100);
        RuleFor(x => x.SerialNumber).OptionalText(150);
    }
}

/// <summary>Bộ lọc danh sách thiết bị dùng chung cho API-AST-01 và xuất dữ liệu (FR-SYS-006).</summary>
internal static class EquipmentListFilter
{
    public static IQueryable<Equipment> Apply(IQueryable<Equipment> source, IAssetDbContext db, DateTimeOffset now, string? search, Guid? typeId,
        EquipmentLifecycleStatus? lifecycle, EquipmentTechnicalStatus? technical, Guid? departmentId)
    {
        search = search?.Trim();
        var held = db.EquipmentAssignments.Where(a => a.Status == EquipmentAssignmentStatus.Active && a.DepartmentId == departmentId
                                                      && a.StartAt <= now && (a.EndAt == null || a.EndAt > now)).Select(a => a.EquipmentId);
        return source
            .WhereIf(!string.IsNullOrEmpty(search), e => e.Code.Contains(search!) || e.Name.Contains(search!)
                                                         || (e.SerialNumber != null && e.SerialNumber.Contains(search!)))
            .WhereIf(typeId.HasValue, e => e.TypeId == typeId)
            .WhereIf(lifecycle.HasValue, e => e.LifecycleStatus == lifecycle)
            .WhereIf(technical.HasValue, e => e.TechnicalStatus == technical)
            .WhereIf(departmentId.HasValue, e => held.Contains(e.Id));
    }
}

internal sealed class EquipmentQueryHandlers(IAssetDbContext db, AssetAccess access, TimeProvider clock) :
    IQueryHandler<ListEquipmentQuery, PagedResult<EquipmentDto>>,
    IQueryHandler<GetEquipmentQuery, EquipmentDto>
{
    /// <summary>Dùng chung với bộ xuất (lọc theo cột, ADR-0011).</summary>
    internal static readonly SortMap<Equipment> Sort = new SortMap<Equipment>()
        .Add("code", e => e.Code).Add("name", e => e.Name).Add("technicalStatus", e => e.TechnicalStatus)
        .Add("lifecycleStatus", e => e.LifecycleStatus).Add("createdAt", e => e.CreatedAt).Default("code");

    public async Task<Result<PagedResult<EquipmentDto>>> Handle(ListEquipmentQuery query, CancellationToken cancellationToken)
    {
        var visible = await access.VisibleAsync(AssetPermissions.Equipment.Read, cancellationToken);
        return await EquipmentListFilter.Apply(visible.AsNoTracking(), db, clock.GetUtcNow(), query.Search, query.TypeId, query.LifecycleStatus,
                query.TechnicalStatus, query.DepartmentId)
            // Thẻ trang chủ AST.Equipment_Not_Operational: thiết bị đang dùng mà tình trạng kỹ thuật khác Operational.
            .WhereIf(query.NotOperational, e => e.LifecycleStatus == EquipmentLifecycleStatus.Active && e.TechnicalStatus != EquipmentTechnicalStatus.Operational)
            .ToPageAsync(query.Page, Sort, EquipmentMappings.Projection, cancellationToken);
    }

    public async Task<Result<EquipmentDto>> Handle(GetEquipmentQuery query, CancellationToken cancellationToken)
    {
        var equipment = await (await access.VisibleAsync(AssetPermissions.Equipment.Read, cancellationToken)).AsNoTracking()
            .Where(e => e.Id == query.Id).Select(EquipmentMappings.Projection).FirstOrDefaultAsync(cancellationToken);
        return equipment is null ? CommonErrors.NotFound(nameof(Equipment)) : equipment;
    }
}

internal sealed class EquipmentCommandHandlers(IAssetDbContext db, ICurrentUser currentUser, AssetAccess access, IInventoryModuleApi inventory) :
    ICommandHandler<CreateEquipmentCommand, EquipmentDto>,
    ICommandHandler<UpdateEquipmentCommand, EquipmentDto>,
    ICommandHandler<ChangeTechnicalStatusCommand, EquipmentDto>
{
    public async Task<Result<EquipmentDto>> Handle(CreateEquipmentCommand command, CancellationToken cancellationToken)
    {
        var check = await CheckAsync(null, command.TypeId, command.Code, command.Model, command.SerialNumber, command.ItemId, cancellationToken);
        if (check.IsFailure) return check.Error;

        var equipment = Equipment.Create(currentUser.CompanyId, command.TypeId, command.Code, command.Name, command.Model, command.SerialNumber,
            command.ItemId); // BR-INV-02: trước đây Item_ID đã kiểm tra nhưng không được lưu
        db.Equipment.Add(equipment);
        await db.SaveChangesAsync(cancellationToken);
        return equipment.ToDto();
    }

    public async Task<Result<EquipmentDto>> Handle(UpdateEquipmentCommand command, CancellationToken cancellationToken)
    {
        var equipment = await access.FindAsync(AssetPermissions.Equipment.Update, command.Id, cancellationToken);
        if (equipment is null) return CommonErrors.NotFound(nameof(Equipment));
        var version = db.CheckAndTrackVersion(equipment, command.RowVersion);
        if (version.IsFailure) return version.Error;

        var check = await CheckAsync(command.Id, command.TypeId, command.Code, command.Model, command.SerialNumber, command.ItemId, cancellationToken,
            typeChanged: command.TypeId != equipment.TypeId);
        if (check.IsFailure) return check.Error;

        equipment.Update(command.TypeId, command.Code, command.Name, command.Model, command.SerialNumber);
        await db.SaveChangesAsync(cancellationToken);
        return equipment.ToDto();
    }

    public async Task<Result<EquipmentDto>> Handle(ChangeTechnicalStatusCommand command, CancellationToken cancellationToken)
    {
        var equipment = await access.FindAsync(AssetPermissions.Equipment.TechnicalStatus, command.Id, cancellationToken);
        if (equipment is null) return CommonErrors.NotFound(nameof(Equipment));
        var version = db.CheckAndTrackVersion(equipment, command.RowVersion);
        if (version.IsFailure) return version.Error;

        if (command.Status == EquipmentTechnicalStatus.Operational
            && await db.MaintenanceRequests.AnyAsync(r => r.EquipmentId == equipment.Id
                                                          && (r.Status == MaintenanceRequestStatus.In_Progress
                                                              || (r.Status == MaintenanceRequestStatus.Open && r.Type == MaintenanceRequestType.Breakdown)),
                cancellationToken))
            return AssetErrors.EquipmentHasOpenMaintenance;

        equipment.ChangeTechnicalStatusManually(command.Status); // B7
        await db.SaveChangesAsync(cancellationToken);
        return equipment.ToDto();
    }

    private async Task<Result> CheckAsync(Guid? id, Guid typeId, string code, string? model, string? serial, Guid? itemId,
        CancellationToken cancellationToken, bool typeChanged = true)
    {
        // BR-INV-02: thiết bị liên kết vật tư INV (tồn tại, đang dùng) – kiểm tra qua Contracts.
        if (itemId is { } item && !((await inventory.GetItemsAsync([item], cancellationToken)).TryGetValue(item, out var info) && info.IsActive))
            return CommonErrors.ReferenceNotFound("Item", "itemId");

        var type = await db.EquipmentTypes.AsNoTracking().FirstOrDefaultAsync(t => t.Id == typeId, cancellationToken);
        if (type is null) return CommonErrors.ReferenceNotFound(nameof(EquipmentType), "typeId");
        if (typeChanged && !type.IsActive) return AssetErrors.EquipmentTypeInactive;

        var trimmedCode = code.Trim();
        if (await db.Equipment.AnyAsync(e => e.Code == trimmedCode && e.Id != id, cancellationToken))
            return CommonErrors.DuplicateCode(nameof(Equipment), trimmedCode);

        // FR-AST-001: sê-ri trùng (cùng model) phải được phát hiện trước khi ghi nhận mới.
        var trimmedSerial = string.IsNullOrWhiteSpace(serial) ? null : serial.Trim();
        var trimmedModel = string.IsNullOrWhiteSpace(model) ? null : model.Trim();
        if (trimmedSerial is not null
            && await db.Equipment.AnyAsync(e => e.SerialNumber == trimmedSerial && e.Model == trimmedModel && e.Id != id, cancellationToken))
            return AssetErrors.SerialDuplicate;

        return Result.Success();
    }
}
