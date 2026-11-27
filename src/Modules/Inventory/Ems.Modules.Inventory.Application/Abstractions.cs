using Ems.BuildingBlocks.Application.Exports;
using Ems.BuildingBlocks.Application;
using Ems.BuildingBlocks.Application.Persistence;
using Ems.BuildingBlocks.Application.Security;
using Ems.BuildingBlocks.Application.Workflow;
using Ems.Modules.Inventory.Application.Catalog;
using Ems.Modules.Inventory.Application.Counts;
using Ems.Modules.Inventory.Application.Movements;
using Ems.Modules.Inventory.Application.Stock;
using Ems.Modules.Inventory.Contracts;
using Ems.Modules.Inventory.Domain;
using Ems.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Ems.Modules.Inventory.Application;

public interface IInventoryDbContext : IUnitOfWork
{
    DbSet<Item> Items { get; }
    DbSet<ItemUnitConversion> ItemUnitConversions { get; }
    DbSet<ItemWarehouseSetting> ItemWarehouseSettings { get; }
    DbSet<Warehouse> Warehouses { get; }
    DbSet<StockLot> StockLots { get; }
    DbSet<StockMovement> StockMovements { get; }
    DbSet<StockMovementLine> StockMovementLines { get; }
    DbSet<StockReservation> StockReservations { get; }
    DbSet<StockBalance> StockBalances { get; }
    DbSet<StockCount> StockCounts { get; }
    DbSet<StockCountLine> StockCountLines { get; }
}

/// <summary>
/// Mã quyền INV (ma trận sổ 06: WH "Xem tạo sửa trình" kho được giao, xuất dữ liệu theo quyền riêng; MAN "Xem; tạo đề nghị" đơn vị được giao;
/// AUD chỉ xem; LEAD báo cáo). Phạm vi kho: Company, Department (đơn vị quản lý kho), Assigned_Record (= Warehouse_ID) – FR-INV-002.
/// </summary>
public static class InventoryPermissions
{
    [PermissionInfo("Xem vật tư", "Xem danh mục vật tư, quy đổi đơn vị, cài đặt theo kho và lô hàng.")]
    public const string ItemRead = "INV.Item.Read";

    /// <summary>Danh mục vật tư, quy đổi, ngưỡng cảnh báo (FR-INV-001, 007).</summary>
    [PermissionInfo("Quản lý vật tư", "Tạo, sửa, ngừng vật tư; quy đổi đơn vị; tồn tối thiểu theo kho.")]
    public const string ItemManage = "INV.Item.Manage";

    [PermissionInfo("Xem kho", "Xem danh sách và chi tiết kho.")]
    public const string WarehouseRead = "INV.Warehouse.Read";
    [PermissionInfo("Quản lý kho", "Tạo, sửa, ngừng kho.")]
    public const string WarehouseManage = "INV.Warehouse.Manage";

    [PermissionInfo("Xem nhập xuất tồn", "Xem phiếu nhập/xuất, tồn khả dụng và phiếu kiểm kê trong phạm vi kho.")]
    public const string MovementRead = "INV.StockMovement.Read";

    /// <summary>Lập/sửa/hủy phiếu nháp.</summary>
    [PermissionInfo("Lập phiếu nhập xuất", "Tạo, sửa, hủy phiếu nhập/xuất kho nháp.")]
    public const string MovementCreate = "INV.StockMovement.Create";

    /// <summary>API-INV-05: ghi sổ phiếu (cập nhật tồn).</summary>
    [PermissionInfo("Ghi sổ phiếu nhập xuất", "Trình/ghi sổ phiếu nhập xuất kho.")]
    public const string MovementSubmit = "INV.StockMovement.Submit";

    /// <summary>Đảo chứng từ đã ghi sổ bằng chứng từ đối ứng (quyền riêng).</summary>
    [PermissionInfo("Đảo phiếu nhập xuất", "Lập phiếu đảo cho phiếu đã ghi sổ.", Sensitive = true)]
    public const string MovementReverse = "INV.StockMovement.Reverse";

    /// <summary>Đổi trạng thái chất lượng/cách ly lô (FR-INV-004, quyền riêng).</summary>
    [PermissionInfo("Đổi chất lượng lô hàng", "Chuyển lô hàng sang khả dụng, cách ly hoặc loại bỏ.")]
    public const string LotQuality = "INV.StockLot.Quality";

    [PermissionInfo("Xem giữ hàng", "Xem các phiếu giữ hàng trong phạm vi kho.")]
    public const string ReservationRead = "INV.StockReservation.Read";

    /// <summary>Giữ chỗ/trả giữ chỗ cho đơn vị (MAN "tạo đề nghị" theo phạm vi đơn vị).</summary>
    [PermissionInfo("Giữ / nhả hàng", "Tạo và nhả phiếu giữ hàng.")]
    public const string ReservationManage = "INV.StockReservation.Manage";

    [PermissionInfo("Kiểm kê kho", "Tạo, ghi số đếm, hủy đợt kiểm kê.")]
    public const string CountManage = "INV.StockCount.Manage";
    [PermissionInfo("Trình kết quả kiểm kê", "Trình kết quả kiểm kê để ghi sổ chênh lệch.")]
    public const string CountSubmit = "INV.StockCount.Submit";

    /// <summary>API-INV-06, FR-INV-007/008: nhập xuất tồn, tiêu hao, cảnh báo.</summary>
    [PermissionInfo("Xem báo cáo kho", "Báo cáo tồn kho và cảnh báo (hết hạn, sắp hết hạn, dưới tồn tối thiểu) trong phạm vi kho.")]
    public const string ReportRead = "INV.Report.Read";
}

internal sealed class InventoryPermissionProvider : IPermissionDefinitionProvider
{
    public IEnumerable<PermissionDefinition> GetDefinitions() =>
        typeof(InventoryPermissions).GetFields().Select(f => PermissionDefinition.FromCode((string)f.GetValue(null)!));
}

/// <summary>Phạm vi kho của một quyền: null = mọi kho (Company).</summary>
internal sealed record WarehouseScope(IReadOnlySet<Guid> Departments, IReadOnlySet<Guid> Warehouses)
{
    public bool Allows(Warehouse warehouse) => Departments.Contains(warehouse.DepartmentId) || Warehouses.Contains(warehouse.Id);
}

/// <summary>FR-INV-002: người chỉ có quyền kho A không thao tác kho B (UAT-058).</summary>
internal sealed class InvAccess(IPermissionService permissions)
{
    public async Task<WarehouseScope?> ScopeAsync(string permissionCode, CancellationToken cancellationToken)
    {
        var scopes = await permissions.GetScopesAsync(permissionCode, cancellationToken);
        if (scopes.Any(s => s.ScopeType == ScopeTypes.Company)) return null;
        return new WarehouseScope(
            scopes.Where(s => s.ScopeType == ScopeTypes.Department && s.ScopeId is not null).Select(s => s.ScopeId!.Value).ToHashSet(),
            scopes.Where(s => s.ScopeType == ScopeTypes.AssignedRecord && s.ScopeId is not null).Select(s => s.ScopeId!.Value).ToHashSet());
    }

    public async Task<bool> CanUseAsync(string permissionCode, Warehouse warehouse, CancellationToken cancellationToken) =>
        await ScopeAsync(permissionCode, cancellationToken) is not { } scope || scope.Allows(warehouse);

    /// <summary>Kho trong phạm vi (null = mọi kho).</summary>
    public async Task<IReadOnlySet<Guid>?> WarehouseIdsAsync(IInventoryDbContext db, string permissionCode, CancellationToken cancellationToken)
    {
        if (await ScopeAsync(permissionCode, cancellationToken) is not { } scope) return null;
        var departments = scope.Departments.ToList();
        var assigned = scope.Warehouses.ToList();
        return (await db.Warehouses.AsNoTracking().Where(w => departments.Contains(w.DepartmentId) || assigned.Contains(w.Id)).Select(w => w.Id)
            .ToListAsync(cancellationToken)).ToHashSet();
    }

    /// <summary>Phạm vi đơn vị của quyền (null = toàn công ty) – giữ chỗ cho đơn vị.</summary>
    public async Task<IReadOnlySet<Guid>?> DepartmentsAsync(string permissionCode, CancellationToken cancellationToken) =>
        await ScopeAsync(permissionCode, cancellationToken) is { } scope ? scope.Departments : null;
}

/// <summary>Một tác động lên số dư: chênh lệch tồn vật lý và giữ chỗ tại kho × vật tư × lô.</summary>
internal sealed record StockEffect(Guid WarehouseId, Guid ItemId, Guid? LotId, decimal Physical, decimal Reserved, bool RequireUsableLot = false);

/// <summary>Vế của chứng từ: kho chịu tác động và dấu (+ nhập, − xuất). Đảo = vế của chứng từ gốc đổi dấu.</summary>
internal static class MovementLegs
{
    public static IReadOnlyList<(Guid WarehouseId, int Sign)> Of(StockMovementType type, Guid warehouseId, Guid? destinationId) => type switch
    {
        StockMovementType.Receipt or StockMovementType.Return or StockMovementType.Adjustment => [(warehouseId, 1)],
        StockMovementType.Issue => [(warehouseId, -1)],
        StockMovementType.Transfer => [(warehouseId, -1), (destinationId!.Value, 1)],
        _ => throw new InvalidOperationException($"Loại {type} không có vế trực tiếp."),
    };

    public static IReadOnlyList<(Guid WarehouseId, int Sign)> Reversed(StockMovementType originalType, Guid warehouseId, Guid? destinationId) =>
        Of(originalType, warehouseId, destinationId).Select(l => (l.WarehouseId, -l.Sign)).ToList();
}

/// <summary>
/// Sổ kho (BR-INV-01, FR-INV-005, CL Stock_Movement_Post). Mọi thay đổi số dư khóa MỌI dòng số dư của vật tư tại kho (Row_Version), nên hai lệnh
/// đồng thời trên cùng vật tư – kho không cùng thành công: lệnh sau nhận 409 (UAT-X-017). Tồn khả dụng = tồn vật lý của lô dùng được − giữ chỗ.
/// Mặc định chặn tồn âm; lệnh làm khả dụng âm hơn bị chặn.
/// </summary>
internal sealed class StockLedger(IInventoryDbContext db, ICurrentUser currentUser)
{
    /// <summary>
    /// WF09: kho có đợt kiểm kê mở (đã cắt số liệu) không ghi sổ chứng từ khác. Lập đợt kiểm kê khóa mọi dòng số dư + dòng Warehouse; ghi sổ chạm dòng
    /// số dư có sẵn (xung đột với đợt kiểm kê) hoặc tạo dòng mới thì khóa Warehouse (xem <see cref="ApplyAsync"/>) → không lọt chứng từ vào kho đã cắt số liệu.
    /// </summary>
    public async Task<Result> CheckNotCountingAsync(IEnumerable<Guid> warehouseIds, CancellationToken cancellationToken)
    {
        var ids = warehouseIds.Distinct().ToList();
        return await db.StockCounts.AnyAsync(c => ids.Contains(c.WarehouseId)
                                                  && (c.Status == StockCountStatus.Counting || c.Status == StockCountStatus.Submitted), cancellationToken)
            ? InventoryErrors.WarehouseCounting
            : Result.Success();
    }

    /// <param name="enforceAvailability">false chỉ cho điều chỉnh kiểm kê (số đếm thực tế): vẫn chặn tồn vật lý âm.</param>
    public async Task<Result> ApplyAsync(IReadOnlyList<StockEffect> effects, DateOnly date, bool enforceAvailability, CancellationToken cancellationToken)
    {
        foreach (var group in effects.GroupBy(e => (e.WarehouseId, e.ItemId)))
        {
            var (warehouseId, itemId) = group.Key;
            var rows = await db.StockBalances.Where(b => b.WarehouseId == warehouseId && b.ItemId == itemId).ToListAsync(cancellationToken);
            rows.AddRange(db.StockBalances.Local.Where(b => b.WarehouseId == warehouseId && b.ItemId == itemId && !rows.Contains(b)));
            var lotIds = rows.Select(r => r.StockLotId).Concat(group.Select(e => e.LotId)).OfType<Guid>().Distinct().ToList();
            var lots = await db.StockLots.AsNoTracking().Where(l => lotIds.Contains(l.Id)).ToDictionaryAsync(l => l.Id, cancellationToken);
            foreach (var added in db.StockLots.Local.Where(l => lotIds.Contains(l.Id))) lots[added.Id] = added; // lô mới tạo cùng chứng từ

            bool Usable(Guid? lotId) => lotId is not { } id || lots[id].IsUsableOn(date);
            decimal Available() => rows.Sum(r => Usable(r.StockLotId) ? r.PhysicalQuantity : 0) - rows.Sum(r => r.ReservedQuantity);

            var availableBefore = Available();
            var rowBefore = rows.ToDictionary(r => r, r => r.PhysicalQuantity - r.ReservedQuantity);
            foreach (var row in rows) db.LockForUpdate(row);

            foreach (var effect in group)
            {
                if (effect.RequireUsableLot && !Usable(effect.LotId)) return InventoryErrors.LotNotUsable;
                var row = rows.FirstOrDefault(r => r.StockLotId == effect.LotId);
                if (row is null)
                {
                    row = StockBalance.Create(currentUser.CompanyId, warehouseId, itemId, effect.LotId);
                    db.StockBalances.Add(row);
                    // Dòng số dư mới chưa có trong ảnh chụp kiểm kê: khóa kho để xung đột với lệnh lập đợt kiểm kê song song.
                    if (await db.Warehouses.FirstOrDefaultAsync(w => w.Id == warehouseId, cancellationToken) is { } warehouse) db.LockForUpdate(warehouse);
                    rows.Add(row);
                    rowBefore[row] = 0;
                }
                row.Apply(effect.Physical, effect.Reserved);
            }

            if (rows.Any(r => r.PhysicalQuantity < 0 || r.ReservedQuantity < 0)) return InventoryErrors.StockInsufficient;
            if (!enforceAvailability) continue;
            // Theo từng lô: không xuất phần đã giữ cho chính lô đó. Dòng lô trống của vật tư theo lô chỉ mang giữ chỗ chưa chỉ định lô (tồn vật lý 0)
            // → kiểm bằng khả dụng tổng bên dưới (vật tư theo lượng chỉ có dòng này nên hai kiểm tra trùng nhau).
            if (rows.Any(r => r.StockLotId is not null && r.PhysicalQuantity - r.ReservedQuantity < 0
                              && r.PhysicalQuantity - r.ReservedQuantity < rowBefore[r]))
                return InventoryErrors.StockInsufficient;
            var availableAfter = Available();
            if (availableAfter < 0 && availableAfter < availableBefore) return InventoryErrors.StockInsufficient;
        }
        return Result.Success();
    }

    /// <summary>Lệnh song song đã đổi cùng số dư (hoặc cùng tạo dòng số dư mới) → 409 nghiệp vụ, không ghi lệch một phía (FR-INV-003).</summary>
    public async Task<Result> SaveAsync(CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return Result.Success();
        }
        catch (DbUpdateConcurrencyException ex) when (ex.Entries.Any(e => e.Entity is StockBalance or Warehouse or StockLot))
        {
            return InventoryErrors.StockChangedConcurrently;
        }
        catch (UniqueConstraintViolationException ex) when (ex.ConstraintName?.Contains("Stock_Balance", StringComparison.OrdinalIgnoreCase) == true)
        {
            return InventoryErrors.StockChangedConcurrently;
        }
    }
}

/// <summary>Hồ sơ INV làm nguồn liên kết đa loại (SYS Workflow_Instance).</summary>
internal sealed class InventoryResourceAccess(string type, string permission, Func<IInventoryDbContext, Guid, Task<bool>> exists, IInventoryDbContext db,
    IPermissionService permissions) : IResourceAccessProvider
{
    public string ResourceType => type;

    public Task<bool> ExistsAsync(Guid resourceId, CancellationToken cancellationToken = default) => exists(db, resourceId);

    public async Task<bool> CanReadAsync(Guid resourceId, CancellationToken cancellationToken = default) =>
        await permissions.HasPermissionAsync(permission, cancellationToken) && await exists(db, resourceId);
}

public static class DependencyInjection
{
    public static IServiceCollection AddInventoryApplication(this IServiceCollection services)
    {
        services.AddScoped<Ems.BuildingBlocks.Application.Dashboard.IDashboardContributor, InventoryDashboard>();
        services.AddModuleApplication(typeof(DependencyInjection).Assembly);
        services.AddScoped<InvAccess>();
        services.AddScoped<StockLedger>();
        services.AddScoped<MovementPoster>();
        services.AddScoped<IInventoryModuleApi, InventoryModuleApi>();

        services.AddScoped<CountWorkflow>();
        services.AddScoped<IWorkflowResourceProvider>(sp => sp.GetRequiredService<CountWorkflow>());
        services.AddScoped<IWorkflowOutcomeHandler>(sp => sp.GetRequiredService<CountWorkflow>());
        services.AddScoped<IResourceAccessProvider>(sp => new InventoryResourceAccess(CountWorkflow.Type, InventoryPermissions.CountManage,
            (db, id) => db.StockCounts.AnyAsync(c => c.Id == id), sp.GetRequiredService<IInventoryDbContext>(), sp.GetRequiredService<IPermissionService>()));
        AddExports(services);
        return services;
    }

    /// <summary>
    /// Xuất danh sách xlsx (quyết định 2026-11-23): gọi lại chính truy vấn danh sách (cùng quyền, phạm vi, bộ lọc như màn hình). Tên bộ lọc = tham số API danh sách.
    /// Cột kho/vật tư/đơn vị/dự án là cột tham chiếu: ID được thay bằng "Mã – Tên" qua bộ tra tên (IExportNameLookup).
    /// </summary>
    private static void AddExports(IServiceCollection services)
    {
        // Tên hiển thị "Mã – Tên" cho cột tham chiếu của các tệp xuất (mọi phân hệ).
        services.AddExportNameLookup<IInventoryDbContext>(RefKinds.Warehouse, async (db, ids, ct) =>
            (await db.Warehouses.AsNoTracking().Where(w => ids.Contains(w.Id)).Select(w => new { w.Id, w.Code, w.Name }).ToListAsync(ct))
            .ToDictionary(w => w.Id, w => $"{w.Code} – {w.Name}"));
        services.AddExportNameLookup<IInventoryDbContext>(RefKinds.Item, async (db, ids, ct) =>
            (await db.Items.AsNoTracking().Where(i => ids.Contains(i.Id)).Select(i => new { i.Id, i.Code, i.Name }).ToListAsync(ct))
            .ToDictionary(i => i.Id, i => $"{i.Code} – {i.Name}"));

        services.AddListExport<ItemDto>("Item", InventoryPermissions.ItemRead, ["Search", "Status"],
            (f, page) =>
            {
                var status = f.Enum<ItemStatus>("Status");
                if (status.IsFailure) return status.Error;
                return ListExports.Paged(new ListItemsQuery(page, f.Text("Search"), status.Value));
            },
            ListExports.Col<ItemDto>("Mã", r => r.Code),
            ListExports.Col<ItemDto>("Tên", r => r.Name),
            ListExports.Col<ItemDto>("Đơn vị cơ sở", r => r.BaseUnit),
            ListExports.Col<ItemDto>("Theo dõi", r => r.TrackingType switch
            {
                "Quantity" => "Số lượng",
                "Lot" => "Lô",
                "Serial" => "Sê-ri",
                _ => r.TrackingType,
            }),
            ListExports.Col<ItemDto>("Trạng thái", r => StatusLabels.Of(r.Status)));

        services.AddListExport<WarehouseDto>("Warehouse", InventoryPermissions.WarehouseRead, ["Search", "Status", "Department_ID"],
            (f, page) =>
            {
                var status = f.Enum<WarehouseStatus>("Status");
                if (status.IsFailure) return status.Error;
                var department = f.Guid("Department_ID");
                if (department.IsFailure) return department.Error;
                return ListExports.Paged(new ListWarehousesQuery(page, status.Value, department.Value, f.Text("Search")));
            },
            ListExports.Col<WarehouseDto>("Mã", r => r.Code),
            ListExports.Col<WarehouseDto>("Tên", r => r.Name),
            ListExports.Ref<WarehouseDto>("Đơn vị quản lý", r => r.DepartmentId, RefKinds.Department),
            ListExports.Col<WarehouseDto>("Trạng thái", r => StatusLabels.Of(r.Status)));

        services.AddListExport<StockMovementDto>("Stock_Movement", InventoryPermissions.MovementRead, ["Search", "Type", "Status", "Warehouse_ID"],
            (f, page) =>
            {
                var type = f.Enum<StockMovementType>("Type");
                if (type.IsFailure) return type.Error;
                var status = f.Enum<StockMovementStatus>("Status");
                if (status.IsFailure) return status.Error;
                var warehouse = f.Guid("Warehouse_ID");
                if (warehouse.IsFailure) return warehouse.Error;
                return ListExports.Paged(new ListStockMovementsQuery(page, type.Value, status.Value, warehouse.Value, f.Text("Search")));
            },
            ListExports.Col<StockMovementDto>("Số chứng từ", r => r.Number),
            ListExports.Col<StockMovementDto>("Loại chứng từ", r => r.Type switch
            {
                "Receipt" => "Nhập",
                "Issue" => "Xuất",
                "Return" => "Hoàn trả",
                "Transfer" => "Chuyển kho",
                "Adjustment" => "Điều chỉnh",
                "Reversal" => "Đảo",
                _ => r.Type,
            }),
            ListExports.Ref<StockMovementDto>("Kho", r => r.WarehouseId, RefKinds.Warehouse),
            ListExports.Ref<StockMovementDto>("Kho đến", r => r.DestinationWarehouseId, RefKinds.Warehouse),
            ListExports.Col<StockMovementDto>("Ngày chứng từ", r => r.OccurredAt, CellKind.DateTime),
            ListExports.Col<StockMovementDto>("Trạng thái", r => StatusLabels.Of(r.Status)));

        // Tồn kho xem theo từng kho: Warehouse_ID bắt buộc như API.
        services.AddArrayExport<StockItemAvailabilityDto>("Stock_Balance", InventoryPermissions.MovementRead, ["Warehouse_ID", "Item_ID"],
            f =>
            {
                var warehouse = f.Guid("Warehouse_ID");
                if (warehouse.IsFailure) return warehouse.Error;
                if (warehouse.Value is not { } warehouseId) return Error.Validation("Warehouse_ID", "Tham số Warehouse_ID là bắt buộc.");
                var item = f.Guid("Item_ID");
                if (item.IsFailure) return item.Error;
                return ListExports.Array(new GetStockAvailabilityQuery(warehouseId, item.Value));
            },
            ListExports.Ref<StockItemAvailabilityDto>("Kho", r => r.WarehouseId, RefKinds.Warehouse),
            ListExports.Col<StockItemAvailabilityDto>("Vật tư", r => r.ItemCode),
            ListExports.Col<StockItemAvailabilityDto>("Đơn vị cơ sở", r => r.BaseUnit),
            ListExports.Col<StockItemAvailabilityDto>("Tồn vật lý", r => r.PhysicalQuantity, CellKind.Number),
            ListExports.Col<StockItemAvailabilityDto>("Không dùng được", r => r.UnusableQuantity, CellKind.Number),
            ListExports.Col<StockItemAvailabilityDto>("Giữ chỗ", r => r.ReservedQuantity, CellKind.Number),
            ListExports.Col<StockItemAvailabilityDto>("Khả dụng", r => r.AvailableQuantity, CellKind.Number));

        services.AddArrayExport<StockReservationViewDto>("Stock_Reservation", InventoryPermissions.ReservationRead, ["Warehouse_ID", "Department_ID", "Status"],
            f =>
            {
                var warehouse = f.Guid("Warehouse_ID");
                if (warehouse.IsFailure) return warehouse.Error;
                var department = f.Guid("Department_ID");
                if (department.IsFailure) return department.Error;
                var status = f.Enum<StockReservationStatus>("Status");
                if (status.IsFailure) return status.Error;
                return ListExports.Array(new ListStockReservationsQuery(warehouse.Value, department.Value, status.Value));
            },
            ListExports.Ref<StockReservationViewDto>("Kho", r => r.Reservation.WarehouseId, RefKinds.Warehouse),
            ListExports.Ref<StockReservationViewDto>("Vật tư", r => r.Reservation.ItemId, RefKinds.Item),
            ListExports.Col<StockReservationViewDto>("Số lượng", r => r.Reservation.Quantity, CellKind.Number),
            ListExports.Col<StockReservationViewDto>("Đã xuất", r => r.ConsumedQuantity, CellKind.Number),
            ListExports.Col<StockReservationViewDto>("Còn giữ", r => r.OpenQuantity, CellKind.Number),
            ListExports.Ref<StockReservationViewDto>("Cho đơn vị", r => r.Reservation.SourceType == StockReservation.DepartmentSource ? r.Reservation.SourceId : null,
                RefKinds.Department),
            ListExports.Ref<StockReservationViewDto>("Cho dự án", r => r.Reservation.SourceType == StockReservation.ProjectSource ? r.Reservation.SourceId : null,
                RefKinds.Project),
            ListExports.Col<StockReservationViewDto>("Trạng thái", r => StatusLabels.Of(r.Reservation.Status)));

        services.AddArrayExport<StockCountDto>("Stock_Count", InventoryPermissions.MovementRead, ["Warehouse_ID", "Status"],
            f =>
            {
                var warehouse = f.Guid("Warehouse_ID");
                if (warehouse.IsFailure) return warehouse.Error;
                var status = f.Enum<StockCountStatus>("Status");
                if (status.IsFailure) return status.Error;
                return ListExports.Array(new ListStockCountsQuery(warehouse.Value, status.Value));
            },
            ListExports.Col<StockCountDto>("Số chứng từ", r => r.Number),
            ListExports.Ref<StockCountDto>("Kho", r => r.WarehouseId, RefKinds.Warehouse),
            ListExports.Col<StockCountDto>("Ngày kiểm kê", r => r.CountDate, CellKind.Date),
            ListExports.Col<StockCountDto>("Trạng thái", r => StatusLabels.Of(r.Status)));
    }
}
