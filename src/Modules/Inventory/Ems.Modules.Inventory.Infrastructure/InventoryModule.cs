using Ems.BuildingBlocks.Infrastructure.DataCorrection;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Infrastructure;
using Ems.BuildingBlocks.Infrastructure.Persistence;
using Ems.BuildingBlocks.Web.Http;
using Ems.BuildingBlocks.Web.Modules;
using Ems.Modules.Inventory.Application;
using Ems.Modules.Inventory.Application.Catalog;
using Ems.Modules.Inventory.Application.Counts;
using Ems.Modules.Inventory.Application.Movements;
using Ems.Modules.Inventory.Application.Reports;
using Ems.Modules.Inventory.Application.Stock;
using Ems.Modules.Inventory.Contracts;
using Ems.Modules.Inventory.Domain;
using Ems.Modules.Platform.Contracts;
using Ems.SharedKernel.Results;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Ems.Modules.Inventory.Infrastructure
{
    /// <summary>INV · Vật tư và kho. Endpoint theo danh mục API-INV (sổ 06) và các tài nguyên đi kèm.</summary>
    public sealed class InventoryModule : IModule
    {
        private const string Prefix = ModuleExtensions.ApiPrefix;

        public string Code => "INV";

        public void AddServices(IServiceCollection services, IConfiguration configuration)
        {
            services.AddEmsDbContext<Persistence.InventoryDbContext>(configuration, Persistence.InventoryDbContext.SchemaName);
            services.AddDataCorrection<Persistence.InventoryDbContext>(); // công cụ quản trị dữ liệu (ADR-0009)
            services.AddScoped<IInventoryDbContext>(sp => sp.GetRequiredService<Persistence.InventoryDbContext>());
            services.AddInventoryApplication();
            services.AddScoped<Ems.BuildingBlocks.Infrastructure.Outbox.IOutboxMessageHandler, StockCountReservationShortageHandler>();
        }

        public void MapEndpoints(IEndpointRouteBuilder api)
        {
            var items = api.MapResource("Item", "INV");
            items.MapGet("/", async ([AsParameters] ItemListParameters p, ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new ListItemsQuery(p.ToPageRequest(), p.Search, p.Status), ct)).ToOk(http))
                .WithSummary("UI-INV-01 · Danh mục vật tư (tìm theo mã, tên)");
            items.MapGet("/{id:guid}", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new GetItemQuery(id), ct)).ToOkWithETag(http))
                .WithSummary("Chi tiết vật tư và quy đổi đơn vị");
            items.MapPost("/", async (SaveItemRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new CreateItemCommand(b.Code, b.Name, b.BaseUnit, b.TrackingType), ct)).ToCreated(http, x => $"{Prefix}/Item/{x.Item.Id}"))
                .WithSummary("FR-INV-001 · Tạo vật tư: đơn vị cơ sở, theo dõi lượng/lô/sê-ri");
            items.MapPatch("/{id:guid}", (Guid id, SaveItemRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                    sender.SendVersionedAsync(http, v => new UpdateItemCommand(id, v, b.Name, b.BaseUnit, b.TrackingType), ct))
                .WithSummary("Sửa vật tư (If-Match); mã không đổi; đơn vị cơ sở/cách theo dõi chỉ đổi khi chưa có giao dịch");
            items.MapPost("/{id:guid}/Deactivate", (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                    sender.SendVersionedAsync(http, v => new SetItemActiveCommand(id, v, false), ct))
                .WithSummary("Ngừng dùng vật tư cho chứng từ mới (If-Match)");
            items.MapPost("/{id:guid}/Activate", (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                    sender.SendVersionedAsync(http, v => new SetItemActiveCommand(id, v, true), ct))
                .WithSummary("Dùng lại vật tư (If-Match)");
            items.MapPost("/{id:guid}/Unit_Conversion", async (Guid id, AddUnitConversionRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new AddUnitConversionCommand(id, b.Unit, b.Factor, b.EffectiveFrom), ct)).ToOk(http))
                .WithSummary("FR-INV-001 · Thêm quy đổi đơn vị (hệ số dương, có hiệu lực)");
            items.MapGet("/{id:guid}/Stock_Lot", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new ListStockLotsQuery(id), ct)).ToOk(http))
                .WithSummary("FR-INV-004 · Lô/sê-ri của vật tư (hạn dùng sớm trước)");

            var conversions = api.MapResource("Item_Unit_Conversion", "INV");
            conversions.MapPost("/{id:guid}/End", (Guid id, EndUnitConversionRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                    sender.SendVersionedAsync(http, v => new EndUnitConversionCommand(id, v, b.LastDay), ct))
                .WithSummary("Kết thúc hiệu lực quy đổi (If-Match) – chứng từ đã ghi không bị quy đổi lại");

            var settings = api.MapResource("Item_Warehouse_Setting", "INV");
            settings.MapGet("/", async ([FromQuery(Name = "Item_ID")] Guid? itemId, [FromQuery(Name = "Warehouse_ID")] Guid? warehouseId, ISender sender,
                    HttpContext http, CancellationToken ct) => (await sender.Send(new ListItemWarehouseSettingsQuery(itemId, warehouseId), ct)).ToOk(http))
                .WithSummary("FR-INV-007 · Ngưỡng cảnh báo theo vật tư kho");
            settings.MapPut("/", async (SaveItemWarehouseSettingRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new SaveItemWarehouseSettingCommand(b.ItemId, b.WarehouseId, b.MinQuantity, b.NearExpiryDays, b.SlowMovingDays), ct))
                    .ToOk(http))
                .WithSummary("FR-INV-007 · Đặt ngưỡng tối thiểu, cận hạn, tồn lâu (trống = không cảnh báo)");

            var warehouses = api.MapResource("Warehouse", "INV");
            warehouses.MapGet("/", async ([AsParameters] WarehouseListParameters p, ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new ListWarehousesQuery(p.ToPageRequest(), p.Status, p.DepartmentId, p.Search), ct)).ToOk(http))
                .WithSummary("FR-INV-002 · Danh sách kho");
            warehouses.MapGet("/{id:guid}", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new GetWarehouseQuery(id), ct)).ToOkWithETag(http))
                .WithSummary("Chi tiết kho");
            warehouses.MapPost("/", async (SaveWarehouseRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new CreateWarehouseCommand(b.DepartmentId, b.Code, b.Name), ct)).ToCreated(http, x => $"{Prefix}/Warehouse/{x.Id}"))
                .WithSummary("FR-INV-002 · Tạo kho thuộc đơn vị quản lý");
            warehouses.MapPatch("/{id:guid}", (Guid id, SaveWarehouseRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                    sender.SendVersionedAsync(http, v => new UpdateWarehouseCommand(id, v, b.DepartmentId, b.Name), ct))
                .WithSummary("Sửa kho (If-Match); mã không đổi");
            warehouses.MapPost("/{id:guid}/Deactivate", (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                    sender.SendVersionedAsync(http, v => new SetWarehouseActiveCommand(id, v, false), ct))
                .WithSummary("Ngừng dùng kho đã hết tồn và giữ chỗ (If-Match)");
            warehouses.MapPost("/{id:guid}/Activate", (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                    sender.SendVersionedAsync(http, v => new SetWarehouseActiveCommand(id, v, true), ct))
                .WithSummary("Dùng lại kho (If-Match)");

            var lots = api.MapResource("Stock_Lot", "INV");
            lots.MapPost("/{id:guid}/Quality", (Guid id, SetLotQualityRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                    sender.SendVersionedAsync(http, v => new SetLotQualityCommand(id, v, b.QualityStatus, b.Reason), ct))
                .WithSummary("FR-INV-004 · Cách ly/không đạt/dùng được (If-Match, lý do ghi Audit_Log)");

            var movements = api.MapResource("Stock_Movement", "INV");
            movements.MapGet("/", async ([AsParameters] MovementListParameters p, ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new ListStockMovementsQuery(p.ToPageRequest(), p.Type, p.Status, p.WarehouseId, p.Search), ct)).ToOk(http))
                .WithSummary("API-INV-01 · Chứng từ kho trong phạm vi kho được giao");
            movements.MapPost("/", async (CreateStockMovementRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new CreateStockMovementCommand(b.Type, b.WarehouseId, b.DestinationWarehouseId, b.Number, b.OccurredAt, b.Lines), ct))
                    .ToCreated(http, x => $"{Prefix}/Stock_Movement/{x.Movement.Id}"))
                .WithSummary("API-INV-02 · Phiếu nháp nhận/xuất/hoàn trả/chuyển kho (không đổi tồn)");
            movements.MapGet("/Report", async ([FromQuery(Name = "From")] DateOnly from, [FromQuery(Name = "To")] DateOnly to,
                    [FromQuery(Name = "Warehouse_ID")] Guid? warehouseId, [FromQuery(Name = "Format")] string? format,
                    [FromQuery(Name = "Section")] string? section, ISender sender, HttpContext http, CancellationToken ct) =>
                {
                    if (!ReportFiles.TryParse(format, out var file)) return ReportFiles.Invalid(http);
                    var result = await sender.Send(new GetStockReportQuery(from, to, warehouseId), ct);
                    if (result.IsFailure) return ProblemFactory.ToResult(http, result.Error);
                    if (file is null) return Results.Ok(result.Value);
                    if (file == Ems.BuildingBlocks.Application.Exports.ExportFormat.Csv)
                        return Results.File(StockReportCsv.Write(result.Value, section), "text/csv; charset=utf-8", "nhap-xuat-ton.csv");

                    // xlsx/pdf: tên đơn vị, kho qua bộ tra tên của tệp xuất (thiếu bộ tra → giữ mã).
                    var lookups = http.RequestServices.GetServices<Ems.BuildingBlocks.Application.Exports.IExportNameLookup>().ToList();
                    async Task<IReadOnlyDictionary<Guid, string>> NamesAsync(string kind, IReadOnlyCollection<Guid> ids) =>
                        ids.Count > 0 && lookups.FirstOrDefault(l => l.Kind == kind) is { } lookup
                            ? await lookup.NamesAsync(ids, ct)
                            : new Dictionary<Guid, string>();
                    var departments = await NamesAsync(Ems.BuildingBlocks.Application.Exports.RefKinds.Department,
                        result.Value.Consumption.Select(x => x.DepartmentId).OfType<Guid>().Distinct().ToList());
                    string? warehouse = null;
                    if (warehouseId is { } w)
                        warehouse = (await NamesAsync(Ems.BuildingBlocks.Application.Exports.RefKinds.Warehouse, [w])).GetValueOrDefault(w) ?? w.ToString();
                    return ReportFiles.File(http, file.Value, () => StockReportCsv.Write(result.Value, section),
                        () => StockReportDocument.Build(result.Value, departments, warehouse), $"nhap-xuat-ton-{from:yyyyMMdd}-{to:yyyyMMdd}");
                })
                .Produces<StockReportDto>()
                .WithSummary("API-INV-06 · Nhập xuất tồn (đầu + nhập − xuất = cuối) và tiêu hao theo đơn vị (Format=csv|xlsx|pdf, Section=Consumption cho csv)");
            movements.MapGet("/{id:guid}", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new GetStockMovementQuery(id), ct)).ToOkWithETag(http))
                .WithSummary("API-INV-03 · Chi tiết chứng từ (dòng theo đơn vị cơ sở)");
            movements.MapPatch("/{id:guid}", (Guid id, UpdateStockMovementRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                    sender.SendVersionedAsync(http, v => new UpdateStockMovementCommand(id, v, b.WarehouseId, b.DestinationWarehouseId, b.OccurredAt, b.Lines), ct))
                .WithSummary("API-INV-04 · Sửa phiếu nháp (If-Match)");
            movements.MapPost("/{id:guid}/Submit", (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                    sender.SendVersionedAsync(http, v => new SubmitStockMovementCommand(id, v), ct))
                .WithSummary("API-INV-05 · Ghi sổ phiếu (If-Match): cập nhật tồn cùng giao dịch; vượt khả dụng/xung đột → 409");
            movements.MapPost("/{id:guid}/Cancel", (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                    sender.SendVersionedAsync(http, v => new CancelStockMovementCommand(id, v), ct))
                .WithSummary("Hủy phiếu nháp (If-Match)");
            movements.MapPost("/{id:guid}/Reverse", (Guid id, ReverseStockMovementRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                    sender.SendVersionedAsync(http, v => new ReverseStockMovementCommand(id, v, b.Reason), ct))
                .WithSummary("Đảo chứng từ đã ghi sổ bằng chứng từ đối ứng (If-Match, quyền riêng)");

            var balances = api.MapResource("Stock_Balance", "INV");
            balances.MapGet("/", async ([FromQuery(Name = "Warehouse_ID")] Guid warehouseId, [FromQuery(Name = "Item_ID")] Guid? itemId, ISender sender,
                    HttpContext http, CancellationToken ct) => (await sender.Send(new GetStockAvailabilityQuery(warehouseId, itemId), ct)).ToOk(http))
                .WithSummary("FR-INV-005 · Tồn vật lý, giữ chỗ, không được dùng, khả dụng; lô gợi ý xuất trước");
            balances.MapGet("/Alerts", async ([FromQuery(Name = "Reference_Date")] DateOnly? referenceDate, [FromQuery(Name = "Warehouse_ID")] Guid? warehouseId,
                    ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new GetStockAlertsQuery(referenceDate, warehouseId), ct)).ToOk(http))
                .WithSummary("FR-INV-007 · Cảnh báo dưới tối thiểu, cận hạn, hết hạn, tồn lâu (ghi ngày tham chiếu)");

            var reservations = api.MapResource("Stock_Reservation", "INV");
            reservations.MapGet("/", async ([FromQuery(Name = "Warehouse_ID")] Guid? warehouseId, [FromQuery(Name = "Department_ID")] Guid? departmentId,
                    [FromQuery(Name = "Status")] StockReservationStatus? status, ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new ListStockReservationsQuery(warehouseId, departmentId, status), ct)).ToOk(http))
                .WithSummary("FR-INV-005 · Giữ chỗ (đã xuất, còn giữ)");
            reservations.MapPost("/", async (CreateStockReservationRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new CreateStockReservationCommand(b.WarehouseId, b.ItemId, b.StockLotId, b.Quantity, b.Unit, b.DepartmentId,
                        b.ProjectId), ct)).ToCreated(http, _ => $"{Prefix}/Stock_Reservation"))
                .WithSummary("FR-INV-005 · Giữ chỗ cho đơn vị nhận hoặc dự án đang thực hiện (409 vượt tồn khả dụng)");
            reservations.MapPost("/{id:guid}/Release", (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                    sender.SendVersionedAsync(http, v => new ReleaseStockReservationCommand(id, v), ct))
                .WithSummary("Trả phần giữ chỗ chưa xuất (If-Match)");

            var counts = api.MapResource("Stock_Count", "INV");
            counts.MapGet("/", async ([FromQuery(Name = "Warehouse_ID")] Guid? warehouseId, [FromQuery(Name = "Status")] StockCountStatus? status,
                    ISender sender, HttpContext http, CancellationToken ct) => (await sender.Send(new ListStockCountsQuery(warehouseId, status), ct)).ToOk(http))
                .WithSummary("FR-INV-006 · Đợt kiểm kê");
            counts.MapPost("/", async (CreateStockCountRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new CreateStockCountCommand(b.WarehouseId, b.Number, b.CountDate), ct))
                    .ToCreated(http, x => $"{Prefix}/Stock_Count/{x.Count.Id}"))
                .WithSummary("WF09 · Lập đợt, chụp tồn; kho cắt số liệu tới khi đợt kết thúc");
            counts.MapGet("/{id:guid}", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new GetStockCountQuery(id), ct)).ToOkWithETag(http))
                .WithSummary("Chi tiết: số hệ thống, số đếm, chênh lệch, chứng từ điều chỉnh");
            counts.MapPatch("/{id:guid}", (Guid id, RecordStockCountRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                    sender.SendVersionedAsync(http, v => new RecordStockCountCommand(id, v, b.Lines), ct))
                .WithSummary("Ghi số đếm, nguyên nhân chênh lệch, dòng phát sinh (If-Match)");
            counts.MapPost("/{id:guid}/Submit", async (Guid id, SubmitStockCountRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                {
                    var result = await sender.Send(new SubmitStockCountCommand(id, b.ResultDocumentId), ct);
                    if (result.IsFailure) return ProblemFactory.ToResult(http, result.Error);
                    return result.Value.Workflow is { } instance
                        ? Results.Accepted($"{Prefix}/Workflow_Instance/{instance.Id}", result.Value)
                        : Results.Ok(result.Value);
                })
                .Produces<StockCountSubmissionDto>(StatusCodes.Status202Accepted)
                .Produces<StockCountSubmissionDto>()
                .WithSummary("FR-INV-006 · Trình duyệt điều chỉnh qua SYS (202); duyệt → chứng từ điều chỉnh. Không chênh lệch → đóng thẳng (200, C9); " +
                             "trình lại sau lỗi ghi điều chỉnh (A9)");
            counts.MapGet("/Reconciliation", async ([FromQuery(Name = "From")] DateOnly from, [FromQuery(Name = "To")] DateOnly to,
                    [FromQuery(Name = "Warehouse_ID")] Guid? warehouseId, ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new GetStockCountReconciliationQuery(from, to, warehouseId), ct)).ToOk(http))
                .WithSummary("C9 · Đối chiếu giá trị chênh lệch kiểm kê đã ghi điều chỉnh trong kỳ cho Tài chính (không tự ghi chứng từ)");
            counts.MapPost("/{id:guid}/Cancel", (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                    sender.SendVersionedAsync(http, v => new CancelStockCountCommand(id, v), ct))
                .WithSummary("Hủy đợt đang đếm hoặc ghi điều chỉnh lỗi (If-Match) – không điều chỉnh tồn");
        }
    }

    /// <summary>Worker: B9 – báo giữ chỗ vượt tồn sau điều chỉnh kiểm kê (ngoài giao dịch nghiệp vụ, quy tắc 8).</summary>
    public sealed class StockCountReservationShortageHandler(CountShortageNotifier notifier)
        : Ems.BuildingBlocks.Infrastructure.Outbox.IOutboxMessageHandler
    {
        public string EventType => nameof(StockCountReservationShortage);

        public async Task<Ems.BuildingBlocks.Infrastructure.Outbox.OutboxHandleResult> HandleAsync(
            Ems.BuildingBlocks.Infrastructure.Outbox.ClaimedOutboxEvent message, CancellationToken cancellationToken)
        {
            var shortage = message.ReadData<StockCountReservationShortage>();
            if (shortage is null) return Ems.BuildingBlocks.Infrastructure.Outbox.OutboxHandleResult.Failed;
            await notifier.NotifyAsync(shortage, cancellationToken);
            return Ems.BuildingBlocks.Infrastructure.Outbox.OutboxHandleResult.Done;
        }
    }

    internal sealed class ItemListParameters : PageQueryParameters
    {
        [FromQuery(Name = "Status")] public ItemStatus? Status { get; set; }
    }

    internal sealed class WarehouseListParameters : PageQueryParameters
    {
        [FromQuery(Name = "Status")] public WarehouseStatus? Status { get; set; }
        [FromQuery(Name = "Department_ID")] public Guid? DepartmentId { get; set; }
    }

    internal sealed class MovementListParameters : PageQueryParameters
    {
        [FromQuery(Name = "Type")] public StockMovementType? Type { get; set; }
        [FromQuery(Name = "Status")] public StockMovementStatus? Status { get; set; }
        [FromQuery(Name = "Warehouse_ID")] public Guid? WarehouseId { get; set; }
    }
}

namespace Ems.Modules.Inventory.Infrastructure.Persistence
{
    /// <summary>Schema Inventory (INV): vật tư, kho, lô, chứng từ, giữ chỗ, số dư, kiểm kê (+ 3 bảng mở rộng).</summary>
    public sealed class InventoryDbContext(DbContextOptions<InventoryDbContext> options, EmsDbContextServices services)
        : EmsDbContext(options, services), IInventoryDbContext
    {
        public const string SchemaName = "Inventory";

        public override string Schema => SchemaName;

        public DbSet<Item> Items => Set<Item>();
        public DbSet<ItemUnitConversion> ItemUnitConversions => Set<ItemUnitConversion>();
        public DbSet<ItemWarehouseSetting> ItemWarehouseSettings => Set<ItemWarehouseSetting>();
        public DbSet<Warehouse> Warehouses => Set<Warehouse>();
        public DbSet<StockLot> StockLots => Set<StockLot>();
        public DbSet<StockMovement> StockMovements => Set<StockMovement>();
        public DbSet<StockMovementLine> StockMovementLines => Set<StockMovementLine>();
        public DbSet<StockReservation> StockReservations => Set<StockReservation>();
        public DbSet<StockBalance> StockBalances => Set<StockBalance>();
        public DbSet<StockCount> StockCounts => Set<StockCount>();
        public DbSet<StockCountLine> StockCountLines => Set<StockCountLine>();
        public DbSet<StockCountPostingError> StockCountPostingErrors => Set<StockCountPostingError>();

        public void DiscardChanges() => ChangeTracker.Clear();

        protected override void ConfigureModel(ModelBuilder modelBuilder) => modelBuilder.ApplyConfigurationsFromAssembly(typeof(InventoryDbContext).Assembly);
    }

    public sealed class InventoryDbContextDesignTimeFactory : DesignTimeDbContextFactoryBase<InventoryDbContext>
    {
        protected override string Schema => InventoryDbContext.SchemaName;

        protected override InventoryDbContext Create(DbContextOptions<InventoryDbContext> options, EmsDbContextServices services) => new(options, services);
    }

    internal sealed partial class StockLotConfiguration
    {
        // FR-INV-004: số lô (số sê-ri) duy nhất theo vật tư.
        partial void ConfigureCustom(EntityTypeBuilder<StockLot> builder) => builder.HasCompanyUniqueIndex(nameof(StockLot.ItemId), nameof(StockLot.Number));
    }

    internal sealed partial class StockMovementConfiguration
    {
        partial void ConfigureCustom(EntityTypeBuilder<StockMovement> builder) => builder.HasCompanyUniqueIndex(nameof(StockMovement.Number));
    }

    internal sealed partial class StockCountConfiguration
    {
        partial void ConfigureCustom(EntityTypeBuilder<StockCount> builder) => builder.HasCompanyUniqueIndex(nameof(StockCount.Number));
    }

    internal sealed partial class StockBalanceConfiguration
    {
        // Một dòng số dư mỗi kho × vật tư × lô (kể cả lô trống: bỏ bộ lọc IS NOT NULL mặc định) – hai lệnh cùng tạo dòng mới → một bên 409.
        partial void ConfigureCustom(EntityTypeBuilder<StockBalance> builder) =>
            builder.HasCompanyUniqueIndex(nameof(StockBalance.WarehouseId), nameof(StockBalance.ItemId), nameof(StockBalance.StockLotId)).HasFilter(null);
    }

    internal sealed partial class ItemWarehouseSettingConfiguration
    {
        partial void ConfigureCustom(EntityTypeBuilder<ItemWarehouseSetting> builder) =>
            builder.HasCompanyUniqueIndex(nameof(ItemWarehouseSetting.ItemId), nameof(ItemWarehouseSetting.WarehouseId));
    }

    internal sealed partial class StockMovementLineConfiguration
    {
        // Truy vết nguồn: giữ chỗ (xuất), dòng xuất (hoàn trả), dòng gốc (đảo), dòng nhận hàng PUR.
        partial void ConfigureCustom(EntityTypeBuilder<StockMovementLine> builder) => builder.HasIndex(x => x.SourceLineId);
    }
}
