using System.Text;
using Ems.BuildingBlocks.Application.Security;
using Ems.BuildingBlocks.Application.Workflow;
using Ems.Modules.Asset.Application.Assets;
using Ems.Modules.Finance.Application.Budgets;
using Ems.Modules.Finance.Contracts;
using Ems.Modules.Inventory.Application;
using Ems.Modules.Inventory.Application.Catalog;
using Ems.Modules.Inventory.Application.Counts;
using Ems.Modules.Inventory.Application.Movements;
using Ems.Modules.Inventory.Application.Reports;
using Ems.Modules.Inventory.Application.Stock;
using Ems.Modules.Inventory.Contracts;
using Ems.Modules.Inventory.Domain;
using Ems.Modules.Organization.Application.Departments;
using Ems.Modules.Purchase.Application;
using Ems.Modules.Purchase.Application.Orders;
using Ems.Modules.Purchase.Application.Requests;
using Ems.Modules.Purchase.Contracts;
using Ems.SharedKernel.Results;
using Ems.SharedKernel.Time;
using Ems.UnitTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Ems.UnitTests.Inventory;

/// <summary>
/// INV FR-INV-001..008, BR-INV-01, WF09, UAT-057..064, UAT-X-017 qua pipeline thật; nối PUR (nhận hàng → nhập kho) và AST (Item_ID).
/// Đồng hồ: 10/11/2026 10:00 giờ Việt Nam.
/// </summary>
public sealed class InventoryTests : IDisposable
{
    private readonly TestApp _app = new();
    private Guid _unit, _unit2, _whA, _whB, _gloves, _reagent, _monitor;

    private static byte[] V(string rowVersion) => Convert.FromBase64String(rowVersion);

    private static DateTimeOffset At(int month, int day) => new(2026, month, day, 2, 0, 0, TimeSpan.Zero);

    private async Task SeedAsync()
    {
        _unit = (await _app.Send(new CreateDepartmentCommand("KVT", "Khoa Vật tư", null, null, new DateOnly(2020, 1, 1), null, null))).Value.Id;
        await _app.ApproveAsync("Department", _unit);
        _unit2 = (await _app.Send(new CreateDepartmentCommand("KXN", "Khoa Xét nghiệm", null, null, new DateOnly(2020, 1, 1), null, null))).Value.Id;
        await _app.ApproveAsync("Department", _unit2);
        _whA = (await _app.Send(new CreateWarehouseCommand(_unit, "KHO-A", "Kho chính"))).Value.Id;
        _whB = (await _app.Send(new CreateWarehouseCommand(_unit2, "KHO-B", "Kho xét nghiệm"))).Value.Id;
        _gloves = (await _app.Send(new CreateItemCommand("GT", "Găng tay", "Đôi", "Quantity"))).Value.Item.Id;
        _reagent = (await _app.Send(new CreateItemCommand("TT", "Thuốc thử", "Lọ", "Lot"))).Value.Item.Id;
        _monitor = (await _app.Send(new CreateItemCommand("MON", "Máy theo dõi", "Cái", "Serial"))).Value.Item.Id;
    }

    private Task<Result<StockMovementDetailDto>> DraftAsync(string type, Guid warehouse, string number, params StockMovementLineInput[] lines) =>
        _app.Send(new CreateStockMovementCommand(type, warehouse, null, number, At(11, 10), lines));

    private async Task<Result<StockMovementDetailDto>> PostAsync(string type, Guid warehouse, string number, Guid? destination, DateTimeOffset at,
        params StockMovementLineInput[] lines)
    {
        var draft = await _app.Send(new CreateStockMovementCommand(type, warehouse, destination, number, at, lines));
        if (draft.IsFailure) return draft;
        return await _app.Send(new SubmitStockMovementCommand(draft.Value.Movement.Id, V(draft.Value.RowVersion)));
    }

    private Task<Result<StockMovementDetailDto>> PostAsync(string type, Guid warehouse, string number, params StockMovementLineInput[] lines) =>
        PostAsync(type, warehouse, number, null, At(11, 10), lines);

    private async Task<StockItemAvailabilityDto?> Stock(Guid warehouse, Guid item) =>
        (await _app.Send(new GetStockAvailabilityQuery(warehouse, item))).Value.SingleOrDefault();

    private async Task<decimal> Physical(Guid warehouse, Guid item) => (await Stock(warehouse, item))?.PhysicalQuantity ?? 0;

    /// <summary>Quy trình SYS một bước (người duyệt khác người lập).</summary>
    private async Task<Guid> ProcessAsync(string resourceType)
    {
        var approver = await _app.Sec(async db =>
        {
            var user = Ems.Modules.Security.Domain.Users.User.Create(_app.User.CompanyId, $"duyet-{resourceType}", Ems.Modules.Security.Domain.UserType.Service,
                null, null);
            db.Users.Add(user);
            await db.SaveChangesAsync();
            return user.Id;
        });
        var definition = (await _app.Send(new Ems.Modules.Platform.Application.Definitions.CreateWorkflowDefinitionCommand($"QT-{resourceType}",
            $"Duyệt {resourceType}", resourceType))).Value;
        var json = $$"""{ "steps": [ { "code": "DUYET", "order": 1, "approver": { "type": "Users", "userIds": ["{{approver}}"] } } ] }""";
        var draft = (await _app.Send(new Ems.Modules.Platform.Application.Definitions.CreateWorkflowVersionCommand(definition.Id, json,
            _app.Clock.Now.AddDays(-1)))).Value;
        await _app.Send(new Ems.Modules.Platform.Application.Definitions.ActivateWorkflowVersionCommand(draft.Id, V(draft.RowVersion)));
        return approver;
    }

    /// <summary>Người duyệt quyết định bước SYS đang chờ, rồi Worker áp kết quả qua Outbox (WF09 thật).</summary>
    private async Task Decide(Guid approver, Guid instanceId, Ems.Modules.Platform.Domain.WorkflowTaskDecision decision)
    {
        var author = _app.User.UserId;
        var task = await _app.Sys(db => db.WorkflowTasks.SingleAsync(t => t.WorkflowInstanceId == instanceId
                                                                          && t.Status == Ems.Modules.Platform.Domain.WorkflowTaskStatus.Pending));
        _app.User.UserId = approver;
        Assert.True((await _app.Send(new Ems.Modules.Platform.Application.Tasks.DecideWorkflowTaskCommand(task.Id, decision,
            decision == Ems.Modules.Platform.Domain.WorkflowTaskDecision.Approved ? null : "Đếm lại khu B"))).IsSuccess);
        _app.User.UserId = author;
        await _app.RunWorkflowOutboxAsync();
    }

    // ---- FR-INV-001 danh mục, quy đổi ----

    [Fact]
    public async Task FR_INV_001_UAT_057_conversion_is_positive_effective_and_never_reconverts_posted_lines()
    {
        await SeedAsync();
        Assert.Equal(ErrorType.Validation, (await _app.Send(new AddUnitConversionCommand(_gloves, "Hộp", 0, new DateOnly(2026, 1, 1)))).Error.Type);
        await _app.Send(new AddUnitConversionCommand(_gloves, "Hộp", 50, new DateOnly(2026, 1, 1)));
        Assert.Equal("INV_CONVERSION_OVERLAP", (await _app.Send(new AddUnitConversionCommand(_gloves, "Hộp", 40, new DateOnly(2026, 6, 1)))).Error.Code);

        var receipt = (await PostAsync("Receipt", _whA, "NK-01", new StockMovementLineInput(_gloves, 2, "Hộp", UnitPrice: 100_000))).Value;
        var line = Assert.Single(receipt.Lines);
        Assert.Equal((100m, 2000m), (line.Quantity, line.UnitPrice!.Value)); // lưu theo đơn vị cơ sở (sổ 06)
        Assert.Equal("INV_CONVERSION_MISSING", (await DraftAsync("Receipt", _whA, "NK-02", new StockMovementLineInput(_gloves, 1, "Thùng"))).Error.Code);

        // Đổi hệ số: kết thúc dòng cũ, thêm dòng mới – chứng từ đã ghi giữ nguyên.
        var item = (await _app.Send(new GetItemQuery(_gloves))).Value;
        var old = Assert.Single(item.Conversions);
        await _app.Send(new EndUnitConversionCommand(old.Id, V(old.RowVersion), new DateOnly(2026, 11, 10)));
        Assert.True((await _app.Send(new AddUnitConversionCommand(_gloves, "Hộp", 40, new DateOnly(2026, 11, 11)))).IsSuccess);
        Assert.Equal(100m, Assert.Single((await _app.Send(new GetStockMovementQuery(receipt.Movement.Id))).Value.Lines).Quantity);
        Assert.Equal(100m, await Physical(_whA, _gloves));

        item = (await _app.Send(new GetItemQuery(_gloves))).Value;
        Assert.True(item.InUse);
        Assert.Equal("INV_ITEM_IN_USE", (await _app.Send(new UpdateItemCommand(_gloves, V(item.RowVersion), "Găng tay", "Cái", "Quantity"))).Error.Code);
        Assert.Equal("ITEM_DUPLICATE_CODE", (await _app.Send(new CreateItemCommand("GT", "Trùng", "Đôi", "Quantity"))).Error.Code);
    }

    // ---- FR-INV-002 kho và quyền phụ trách ----

    [Fact]
    public async Task FR_INV_002_UAT_058_user_with_rights_on_warehouse_A_cannot_issue_from_warehouse_B()
    {
        await SeedAsync();
        await PostAsync("Receipt", _whA, "NK-A", new StockMovementLineInput(_gloves, 10));
        await PostAsync("Receipt", _whB, "NK-B", new StockMovementLineInput(_gloves, 10));
        var draftB = (await DraftAsync("Issue", _whB, "XK-B0", new StockMovementLineInput(_gloves, 1))).Value;

        var onlyA = new List<PermissionScope> { new(ScopeTypes.AssignedRecord, _whA) };
        _app.Permissions.Scopes[InventoryPermissions.MovementCreate] = onlyA;
        _app.Permissions.Scopes[InventoryPermissions.MovementSubmit] = onlyA;
        _app.Permissions.Scopes[InventoryPermissions.MovementRead] = onlyA;

        Assert.True((await DraftAsync("Issue", _whB, "XK-B1", new StockMovementLineInput(_gloves, 1))).IsFailure);
        Assert.Equal(ErrorType.NotFound, (await _app.Send(new SubmitStockMovementCommand(draftB.Movement.Id, V(draftB.RowVersion)))).Error.Type);
        Assert.True((await PostAsync("Issue", _whA, "XK-A1", new StockMovementLineInput(_gloves, 1))).IsSuccess);
        Assert.All((await _app.Send(new ListStockMovementsQuery(new Ems.BuildingBlocks.Application.Paging.PageRequest(), null, null, null))).Value.Items,
            m => Assert.Equal(_whA, m.WarehouseId));
        Assert.Equal(ErrorType.NotFound, (await _app.Send(new GetStockAvailabilityQuery(_whB, _gloves))).Error.Type); // không xem tồn kho B

        _app.Permissions.Scopes.Clear();
        Assert.Equal((9m, 10m), (await Physical(_whA, _gloves), await Physical(_whB, _gloves))); // kho B không bị xuất
    }

    // ---- FR-INV-003 nhập, xuất, chuyển ----

    [Fact]
    public async Task FR_INV_003_UAT_059_transfer_writes_both_legs_or_nothing_and_posted_documents_change_only_by_reversal()
    {
        await SeedAsync();
        var draft = (await DraftAsync("Receipt", _whA, "NK-NHAP", new StockMovementLineInput(_gloves, 5))).Value;
        Assert.Equal(0m, await Physical(_whA, _gloves)); // phiếu nháp không đổi tồn
        await _app.Send(new CancelStockMovementCommand(draft.Movement.Id, V(draft.RowVersion)));

        await PostAsync("Receipt", _whA, "NK-01", new StockMovementLineInput(_gloves, 10));
        var transfer = (await PostAsync("Transfer", _whA, "CK-01", _whB, At(11, 10), new StockMovementLineInput(_gloves, 4))).Value;
        Assert.Equal((6m, 4m), (await Physical(_whA, _gloves), await Physical(_whB, _gloves)));

        var tooMuch = await PostAsync("Transfer", _whA, "CK-02", _whB, At(11, 10), new StockMovementLineInput(_gloves, 20));
        Assert.Equal("INV_STOCK_INSUFFICIENT", tooMuch.Error.Code);
        Assert.Equal((6m, 4m), (await Physical(_whA, _gloves), await Physical(_whB, _gloves))); // không lệch một phía
        Assert.Equal("Draft", (await _app.Inv(db => db.StockMovements.SingleAsync(m => m.Number == "CK-02"))).Status.ToString());

        Assert.Equal("INV_MOVEMENT_NOT_DRAFT", (await _app.Send(new UpdateStockMovementCommand(transfer.Movement.Id, V(transfer.RowVersion), _whA, _whB,
            At(11, 10), [new StockMovementLineInput(_gloves, 1)]))).Error.Code);
        var reversal = (await _app.Send(new ReverseStockMovementCommand(transfer.Movement.Id, V(transfer.RowVersion), "Chuyển nhầm kho"))).Value;
        Assert.Equal(("Reversal", "Posted"), (reversal.Movement.Type, reversal.Movement.Status));
        Assert.Equal((10m, 0m), (await Physical(_whA, _gloves), await Physical(_whB, _gloves)));
        var original = (await _app.Send(new GetStockMovementQuery(transfer.Movement.Id))).Value;
        Assert.Equal(("Reversed", reversal.Movement.Id), (original.Movement.Status, original.ReversalId!.Value));
        Assert.True(await _app.Sys(db => db.AuditLogs.AnyAsync(a => a.Action == "Reverse" && a.BeforeAfter!.Contains("Chuyển nhầm kho"))));
        Assert.Equal("INV_MOVEMENT_NOT_REVERSIBLE", (await _app.Send(new ReverseStockMovementCommand(transfer.Movement.Id, V(original.RowVersion), "Lần 2")))
            .Error.Code);
    }

    // ---- FR-INV-004 lô, hạn dùng, sê-ri ----

    [Fact]
    public async Task FR_INV_004_UAT_060_expired_or_quarantined_lot_is_not_issued_and_serial_is_unique()
    {
        await SeedAsync();
        await PostAsync("Receipt", _whA, "NK-LO",
            new StockMovementLineInput(_reagent, 5, LotNumber: "L1", ExpiryDate: new DateOnly(2026, 11, 5)),
            new StockMovementLineInput(_reagent, 5, LotNumber: "L3", ExpiryDate: new DateOnly(2027, 1, 1)),
            new StockMovementLineInput(_reagent, 5, LotNumber: "L2", ExpiryDate: new DateOnly(2026, 12, 1)));
        var stock = (await Stock(_whA, _reagent))!;
        Assert.Equal((15m, 5m, 10m), (stock.PhysicalQuantity, stock.UnusableQuantity, stock.AvailableQuantity));
        Assert.Equal(["L2", "L3", "L1"], stock.Lots.Select(l => l.LotNumber!)); // gợi ý xuất lô hết hạn trước (NAH M04); lô quá hạn cuối, không có thứ tự
        Assert.Equal([1, 2], stock.Lots.Where(l => l.IssueOrder is not null).Select(l => l.IssueOrder!.Value));

        var l1 = stock.Lots.Single(l => l.LotNumber == "L1").StockLotId!.Value;
        Assert.Equal("INV_LOT_NOT_USABLE", (await PostAsync("Issue", _whA, "XK-L1", new StockMovementLineInput(_reagent, 1, StockLotId: l1))).Error.Code);
        var lot2 = await _app.Inv(db => db.StockLots.SingleAsync(l => l.Number == "L2"));
        Assert.True((await _app.Send(new SetLotQualityCommand(lot2.Id, lot2.RowVersion, "Quarantine", "Nghi nhiễm bẩn"))).IsSuccess);
        Assert.Equal("INV_LOT_NOT_USABLE", (await PostAsync("Issue", _whA, "XK-L2", new StockMovementLineInput(_reagent, 1, LotNumber: "L2"))).Error.Code);
        Assert.Equal(5m, (await Stock(_whA, _reagent))!.AvailableQuantity);
        Assert.True((await PostAsync("Issue", _whA, "XK-L3", new StockMovementLineInput(_reagent, 1, LotNumber: "L3"))).IsSuccess);

        Assert.Equal(ErrorType.Validation, (await DraftAsync("Issue", _whA, "X1", new StockMovementLineInput(_reagent, 1))).Error.Type); // thiếu lô
        Assert.Equal(ErrorType.Validation, (await DraftAsync("Receipt", _whA, "X2", new StockMovementLineInput(_gloves, 1, LotNumber: "L"))).Error.Type);
        Assert.Equal("INV_LOT_EXPIRY_CONFLICT",
            (await DraftAsync("Receipt", _whA, "X3", new StockMovementLineInput(_reagent, 1, LotNumber: "L3", ExpiryDate: new DateOnly(2027, 2, 1)))).Error.Code);

        Assert.True((await PostAsync("Receipt", _whA, "NK-SN1", new StockMovementLineInput(_monitor, 1, LotNumber: "SN-001"))).IsSuccess);
        Assert.Equal("INV_SERIAL_IN_STOCK", (await PostAsync("Receipt", _whB, "NK-SN2", new StockMovementLineInput(_monitor, 1, LotNumber: "SN-001")))
            .Error.Code);
        Assert.Equal(ErrorType.Validation, (await DraftAsync("Receipt", _whA, "NK-SN3", new StockMovementLineInput(_monitor, 2, LotNumber: "SN-002")))
            .Error.Type);
    }

    // ---- FR-INV-005 giữ chỗ, khả dụng ----

    [Fact]
    public async Task FR_INV_005_UAT_061_reservation_reduces_available_and_issue_against_it_consumes()
    {
        await SeedAsync();
        await PostAsync("Receipt", _whA, "NK-01", new StockMovementLineInput(_gloves, 10));
        var reservation = (await _app.Send(new CreateStockReservationCommand(_whA, _gloves, null, 6, null, _unit2))).Value;
        Assert.Equal((10m, 6m, 4m), ((await Stock(_whA, _gloves))!.PhysicalQuantity, (await Stock(_whA, _gloves))!.ReservedQuantity,
            (await Stock(_whA, _gloves))!.AvailableQuantity));
        Assert.Equal("INV_STOCK_INSUFFICIENT", (await _app.Send(new CreateStockReservationCommand(_whA, _gloves, null, 5, null, _unit))).Error.Code);
        Assert.Equal("INV_STOCK_INSUFFICIENT", (await PostAsync("Issue", _whA, "XK-01", new StockMovementLineInput(_gloves, 5))).Error.Code);
        Assert.True((await PostAsync("Issue", _whA, "XK-02", new StockMovementLineInput(_gloves, 4))).IsSuccess);

        Assert.Equal("INV_RESERVATION_EXCEEDED", (await PostAsync("Issue", _whA, "XK-03",
            new StockMovementLineInput(_gloves, 7, SourceLineId: reservation.Reservation.Id))).Error.Code);
        var issue = (await PostAsync("Issue", _whA, "XK-04", new StockMovementLineInput(_gloves, 6, SourceLineId: reservation.Reservation.Id))).Value;
        var view = Assert.Single((await _app.Send(new ListStockReservationsQuery(_whA, null, null))).Value);
        Assert.Equal(("Consumed", 6m, 0m), (view.Reservation.Status, view.ConsumedQuantity, view.OpenQuantity));
        Assert.Equal((0m, 0m), ((await Stock(_whA, _gloves))?.PhysicalQuantity ?? 0, (await Stock(_whA, _gloves))?.ReservedQuantity ?? 0));

        // Đảo phiếu xuất: hàng về kho, giữ chỗ mở lại; trả giữ chỗ → khả dụng đủ.
        await _app.Send(new ReverseStockMovementCommand(issue.Movement.Id, V(issue.RowVersion), "Xuất nhầm"));
        view = Assert.Single((await _app.Send(new ListStockReservationsQuery(_whA, null, null))).Value);
        Assert.Equal(("Open", 6m), (view.Reservation.Status, view.OpenQuantity));
        Assert.Equal(0m, (await Stock(_whA, _gloves))!.AvailableQuantity);
        await _app.Send(new ReleaseStockReservationCommand(view.Reservation.Id, V(view.RowVersion)));
        Assert.Equal((6m, 0m, 6m), ((await Stock(_whA, _gloves))!.PhysicalQuantity, (await Stock(_whA, _gloves))!.ReservedQuantity,
            (await Stock(_whA, _gloves))!.AvailableQuantity));
    }

    [Fact]
    public async Task UAT_X_017_two_concurrent_issues_cannot_both_take_the_remaining_stock()
    {
        await SeedAsync();
        await PostAsync("Receipt", _whA, "NK-01", new StockMovementLineInput(_gloves, 5));
        // Tồn khả dụng 5, hai lệnh xuất 4 cùng đọc trước khi lệnh kia ghi: mỗi lệnh khóa mọi dòng số dư của vật tư tại kho (Row_Version) nên trên SQL Server
        // lệnh ghi sau bị DbUpdateConcurrencyException → 409 INV_STOCK_CHANGED_CONCURRENTLY (kiểm tra thật khi chạy thử LocalDB; EF InMemory không sinh rowversion).
        await using var a = _app.CreateScope();
        await using var b = _app.CreateScope();
        var today = _app.Clock.GetLocalToday();
        Assert.True((await Issue(a.ServiceProvider)).IsSuccess && (await Issue(b.ServiceProvider)).IsSuccess);
        var dbA = (DbContext)a.ServiceProvider.GetRequiredService<IInventoryDbContext>();
        var locked = dbA.ChangeTracker.Entries<StockBalance>().Single();
        Assert.Equal(EntityState.Modified, locked.State);
        Assert.True(locked.Property(x => x.RowVersion).Metadata.IsConcurrencyToken);
        await dbA.SaveChangesAsync();

        await using var c = _app.CreateScope();
        Assert.Equal("INV_STOCK_INSUFFICIENT", (await Issue(c.ServiceProvider)).Error.Code); // đọc lại sau lệnh kia: không xuất vượt, tồn không âm
        Assert.Equal(1m, await Physical(_whA, _gloves));

        Task<Result> Issue(IServiceProvider sp) =>
            sp.GetRequiredService<StockLedger>().ApplyAsync([new StockEffect(_whA, _gloves, null, -4, 0, RequireUsableLot: true)], today, true, default);
    }

    // ---- FR-INV-006 kiểm kê ----

    [Fact]
    public async Task FR_INV_006_UAT_062_count_snapshots_freezes_warehouse_and_only_approved_adjustment_changes_stock()
    {
        await SeedAsync();
        var approver = await ProcessAsync("Stock_Count");
        await PostAsync("Receipt", _whA, "NK-01", new StockMovementLineInput(_gloves, 10),
            new StockMovementLineInput(_reagent, 5, LotNumber: "L2", ExpiryDate: new DateOnly(2026, 12, 1)));

        var count = (await _app.Send(new CreateStockCountCommand(_whA, "KK-01", new DateOnly(2026, 11, 10)))).Value;
        Assert.Equal([10m, 5m], count.Lines.Select(l => l.Line.SystemQuantity));
        Assert.Equal("INV_COUNT_OPEN_EXISTS", (await _app.Send(new CreateStockCountCommand(_whA, "KK-02", new DateOnly(2026, 11, 10)))).Error.Code);
        Assert.Equal("INV_WAREHOUSE_COUNTING", (await PostAsync("Receipt", _whA, "NK-02", new StockMovementLineInput(_gloves, 1))).Error.Code);
        Assert.True((await PostAsync("Receipt", _whB, "NK-03", new StockMovementLineInput(_gloves, 1))).IsSuccess); // kho khác không bị cắt

        var gloves = count.Lines.Single(l => l.ItemCode == "GT").Line.Id;
        var reagent = count.Lines.Single(l => l.ItemCode == "TT").Line.Id;
        count = (await _app.Send(new RecordStockCountCommand(count.Count.Id, V(count.RowVersion),
            [new StockCountLineInput(gloves, null, null, null, null, 8, null), new StockCountLineInput(reagent, null, null, null, null, 5, null)]))).Value;
        Assert.Equal("INV_COUNT_INCOMPLETE", (await _app.Send(new SubmitStockCountCommand(count.Count.Id, null))).Error.Code); // thiếu nguyên nhân
        count = (await _app.Send(new RecordStockCountCommand(count.Count.Id, V(count.RowVersion),
        [
            new StockCountLineInput(gloves, null, null, null, null, 8, "Hao hụt khi cấp lẻ"),
            new StockCountLineInput(null, _reagent, null, "L9", new DateOnly(2027, 3, 1), 2, "Lô thừa chưa nhập sổ"),
        ]))).Value;
        Assert.Equal([-2m, 0m, 2m], count.Lines.OrderBy(l => l.Difference).Select(l => l.Difference!.Value));

        var first = (await _app.Send(new SubmitStockCountCommand(count.Count.Id, null))).Value.Workflow!; // C9: kết quả trình kèm quy trình
        Assert.Equal("Submitted", (await _app.Send(new GetStockCountQuery(count.Count.Id))).Value.Count.Status);
        await Decide(approver, first.Id, Ems.Modules.Platform.Domain.WorkflowTaskDecision.Returned);
        Assert.Equal("Counting", (await _app.Send(new GetStockCountQuery(count.Count.Id))).Value.Count.Status);
        Assert.Equal(10m, await Physical(_whA, _gloves)); // chưa duyệt: tồn không đổi

        var second = (await _app.Send(new SubmitStockCountCommand(count.Count.Id, null))).Value.Workflow!;
        await Decide(approver, second.Id, Ems.Modules.Platform.Domain.WorkflowTaskDecision.Approved);
        var posted = (await _app.Send(new GetStockCountQuery(count.Count.Id))).Value;
        Assert.Equal("Posted", posted.Count.Status);
        var adjustment = (await _app.Send(new GetStockMovementQuery(posted.AdjustmentMovementId!.Value))).Value;
        Assert.Equal(("Adjustment", "Posted"), (adjustment.Movement.Type, adjustment.Movement.Status));
        Assert.Equal([-2m, 2m], adjustment.Lines.Select(l => l.Quantity).Order());
        Assert.Equal((8m, 7m), (await Physical(_whA, _gloves), await Physical(_whA, _reagent)));
        Assert.True((await PostAsync("Receipt", _whA, "NK-04", new StockMovementLineInput(_gloves, 1))).IsSuccess); // hết cắt số liệu
        Assert.Equal("INV_MOVEMENT_NOT_REVERSIBLE", (await _app.Send(new ReverseStockMovementCommand(adjustment.Movement.Id, V(adjustment.RowVersion),
            "Thử"))).Error.Code);
    }

    // ---- FR-INV-007 cảnh báo ----

    [Fact]
    public async Task FR_INV_007_UAT_063_alerts_follow_item_warehouse_thresholds_and_state_reference_date()
    {
        await SeedAsync();
        await PostAsync("Receipt", _whA, "NK-01", null, At(10, 1),
            new StockMovementLineInput(_reagent, 3, LotNumber: "L1", ExpiryDate: new DateOnly(2026, 11, 5)),
            new StockMovementLineInput(_reagent, 2, LotNumber: "L2", ExpiryDate: new DateOnly(2026, 12, 1)),
            new StockMovementLineInput(_reagent, 1, LotNumber: "L3", ExpiryDate: new DateOnly(2027, 6, 1)));
        await PostAsync("Receipt", _whA, "NK-02", null, At(11, 9), new StockMovementLineInput(_gloves, 1));
        var report = (await _app.Send(new GetStockAlertsQuery(null, _whA))).Value;
        Assert.Equal(new DateOnly(2026, 11, 10), report.ReferenceDate);
        Assert.Equal(["Expired"], report.Alerts.Select(a => a.Kind)); // chưa đặt ngưỡng: chỉ báo lô đã hết hạn

        await _app.Send(new SaveItemWarehouseSettingCommand(_reagent, _whA, 5, 30, 20));
        report = (await _app.Send(new GetStockAlertsQuery(new DateOnly(2026, 11, 10), _whA))).Value;
        Assert.Equal(["Below_Minimum", "Expired", "Near_Expiry", "Slow_Moving"], report.Alerts.Select(a => a.Kind));
        Assert.Equal("L2", report.Alerts.Single(a => a.Kind == "Near_Expiry").LotNumber);
        Assert.Equal(3m, report.Alerts.Single(a => a.Kind == "Below_Minimum").Quantity); // khả dụng = 2 + 1 (L1 hết hạn không tính)
        Assert.DoesNotContain(report.Alerts, a => a.ItemId == _gloves);
    }

    // ---- FR-INV-008, API-INV-06 báo cáo ----

    [Fact]
    public async Task FR_INV_008_UAT_064_opening_plus_in_minus_out_equals_closing_and_consumption_by_department()
    {
        await SeedAsync();
        await PostAsync("Receipt", _whA, "NK-01", null, At(11, 1), new StockMovementLineInput(_gloves, 10, UnitPrice: 2000));
        var reservation = (await _app.Send(new CreateStockReservationCommand(_whA, _gloves, null, 3, null, _unit2))).Value;
        var issue = (await PostAsync("Issue", _whA, "XK-01", null, At(11, 5),
            new StockMovementLineInput(_gloves, 3, SourceLineId: reservation.Reservation.Id))).Value;
        await PostAsync("Return", _whA, "HT-01", null, At(11, 6), new StockMovementLineInput(_gloves, 1, SourceLineId: issue.Lines.Single().Id));
        Assert.Equal("INV_RETURN_EXCEEDED", (await PostAsync("Return", _whA, "HT-02", null, At(11, 6),
            new StockMovementLineInput(_gloves, 3, SourceLineId: issue.Lines.Single().Id))).Error.Code);
        await PostAsync("Issue", _whA, "XK-02", null, At(11, 7), new StockMovementLineInput(_gloves, 2));

        var report = (await _app.Send(new GetStockReportQuery(new DateOnly(2026, 11, 3), new DateOnly(2026, 11, 10), null))).Value;
        var row = Assert.Single(report.Rows);
        Assert.Equal((10m, 1m, 5m, 6m), (row.Opening, row.Inbound, row.Outbound, row.Closing));
        Assert.Equal(row.Opening + row.Inbound - row.Outbound, row.Closing);
        Assert.Equal(6m, row.CurrentPhysical); // khớp số dư (cùng đơn vị cơ sở)

        var whole = Assert.Single((await _app.Send(new GetStockReportQuery(new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 10), null))).Value.Rows);
        Assert.Equal((0m, 11m, 5m, 6m, 20_000m), (whole.Opening, whole.Inbound, whole.Outbound, whole.Closing, whole.InboundValue));

        var unit = report.Consumption.Single(c => c.DepartmentId == _unit2);
        Assert.Equal((3m, 1m, 2m), (unit.Issued, unit.Returned, unit.Net));
        Assert.Equal(2m, report.Consumption.Single(c => c.DepartmentId is null).Net);

        var csv = Encoding.UTF8.GetString(StockReportCsv.Write(report, null));
        Assert.Contains("Ton_Dau", csv);
        Assert.Contains("KHO-A", csv);
        Assert.Contains("Tieu_Hao", Encoding.UTF8.GetString(StockReportCsv.Write(report, "Consumption")));
    }

    // ---- Nối PUR (FR-PUR-005, BR-INV-02) và AST ----

    [Fact]
    public async Task FR_PUR_005_goods_receipt_with_item_posts_stock_and_cancelling_it_reverses_the_receipt()
    {
        await SeedAsync();
        foreach (var type in new[] { "Purchase_Request", "Purchase_Order" }) await ProcessAsync(type);
        var budget = (await _app.Send(new CreateBudgetCommand("NS-KHO", _unit, null, new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31), "VND",
            [new BudgetLineInput("VTTH", 10_000_000, 0)]))).Value;
        await _app.ApproveAsync("Budget", budget.Budget.Id);
        var budgetLine = budget.Lines.Single().Id;
        var partner = (await _app.Send(new CreatePartnerCommand("NCC1", "Công ty A", "Supplier", null, null))).Value.Id;
        var supplier = (await _app.Send(new CreateSupplierCommand(partner))).Value.Supplier.Id;
        var request = (await _app.Send(new CreatePurchaseRequestCommand(_unit, null, "NC-01", "Bổ sung",
            [new PurchaseRequestLineInput(null, "Găng tay", 100, 200_000, budgetLine)]))).Value;
        await _app.ApproveAsync("Purchase_Request", request.Request.Id);
        var quotation = (await _app.Send(new CreateQuotationCommand(request.Request.Id, supplier, 200_000, "VND", null, null))).Value;
        await _app.Send(new SelectQuotationCommand(quotation.Id, "Duy nhất"));

        Assert.Equal(ErrorType.Validation, (await _app.Send(new CreatePurchaseOrderCommand("DM-X", supplier, request.Request.Id, "VND", null,
            [new PurchaseOrderLineInput("Găng tay", 100, 2000, budgetLine, Guid.NewGuid())]))).Error.Type);
        var order = (await _app.Send(new CreatePurchaseOrderCommand("DM-01", supplier, request.Request.Id, "VND", null,
            [new PurchaseOrderLineInput("Găng tay", 100, 2000, budgetLine, _gloves)]))).Value;
        await _app.Send(new SubmitPurchaseOrderCommand(order.Order.Id));
        await _app.ApproveAsync("Purchase_Order", order.Order.Id);
        var line = order.Lines.Single().Line.Id;

        var noWarehouse = (await _app.Send(new PostGoodsReceiptCommand(order.Order.Id, At(11, 10), [new GoodsReceiptLineInput(line, 60, 0)]))).Error;
        Assert.True(noWarehouse.Type == ErrorType.Validation && noWarehouse.FieldErrors!.ContainsKey("warehouseId"));
        Assert.Empty((await _app.Send(new ListGoodsReceiptsQuery(order.Order.Id))).Value); // không ghi phiếu nhận khi thiếu kho
        var receipt = (await _app.Send(new PostGoodsReceiptCommand(order.Order.Id, At(11, 10), [new GoodsReceiptLineInput(line, 60, 2)], _whA))).Value;
        Assert.NotNull(receipt.Receipt.StockMovementId);
        Assert.Equal(60m, await Physical(_whA, _gloves)); // chỉ phần nhận đạt nhập kho
        var stockReceipt = (await _app.Send(new GetStockMovementQuery(receipt.Receipt.StockMovementId!.Value))).Value;
        Assert.Equal(("Receipt", receipt.Lines.Single().Id, 2000m), (stockReceipt.Movement.Type, stockReceipt.Lines.Single().SourceLineId!.Value,
            stockReceipt.Lines.Single().UnitPrice!.Value));

        // Hàng đã cấp: hủy phiếu nhận bị chặn (đảo phiếu nhập làm tồn âm), phiếu nhận giữ nguyên.
        var issue = (await PostAsync("Issue", _whA, "XK-01", new StockMovementLineInput(_gloves, 10))).Value;
        Assert.Equal("INV_STOCK_INSUFFICIENT", (await _app.Send(new CancelGoodsReceiptCommand(receipt.Receipt.Id, V(receipt.RowVersion)))).Error.Code);
        Assert.Equal("Posted", (await _app.Send(new ListGoodsReceiptsQuery(order.Order.Id))).Value.Single().Receipt.Status);

        await _app.Send(new ReverseStockMovementCommand(issue.Movement.Id, V(issue.RowVersion), "Trả lại để hủy nhận"));
        var current = (await _app.Send(new ListGoodsReceiptsQuery(order.Order.Id))).Value.Single();
        Assert.True((await _app.Send(new CancelGoodsReceiptCommand(current.Receipt.Id, V(current.RowVersion)))).IsSuccess);
        Assert.Equal(0m, await Physical(_whA, _gloves));
        Assert.Equal("Reversed", (await _app.Send(new GetStockMovementQuery(stockReceipt.Movement.Id))).Value.Movement.Status);
    }

    [Fact]
    public async Task BR_INV_02_equipment_links_only_to_an_existing_active_item()
    {
        await SeedAsync();
        var type = (await _app.Send(new CreateEquipmentTypeCommand("MTD", "Máy theo dõi"))).Value.Id;
        Assert.True((await _app.Send(new CreateEquipmentCommand(type, "TB-01", "Monitor 1", "M1", "SN-001", _monitor))).IsSuccess);
        Assert.Equal("ITEM_REFERENCE_NOT_FOUND", (await _app.Send(new CreateEquipmentCommand(type, "TB-02", "Monitor 2", "M1", "SN-002", Guid.NewGuid())))
            .Error.Code);
    }

    // ---- Hồi quy sau rà soát 2026-11-12 ----

    [Fact]
    public async Task FR_INV_005_reservation_without_lot_for_lot_item_holds_stock_and_issue_from_a_lot_consumes_it()
    {
        await SeedAsync();
        await PostAsync("Receipt", _whA, "NK-01", new StockMovementLineInput(_reagent, 10, LotNumber: "L1", ExpiryDate: new DateOnly(2027, 1, 1)));
        var reservation = await _app.Send(new CreateStockReservationCommand(_whA, _reagent, null, 3, null, _unit2)); // giữ chưa chỉ định lô
        Assert.True(reservation.IsSuccess, reservation.IsFailure ? reservation.Error.Code : null);
        Assert.Equal(7m, (await Stock(_whA, _reagent))!.AvailableQuantity);
        Assert.Equal("INV_STOCK_INSUFFICIENT", (await PostAsync("Issue", _whA, "XK-01", new StockMovementLineInput(_reagent, 8, LotNumber: "L1"))).Error.Code);
        Assert.True((await PostAsync("Issue", _whA, "XK-02",
            new StockMovementLineInput(_reagent, 3, LotNumber: "L1", SourceLineId: reservation.Value.Reservation.Id))).IsSuccess);
        Assert.Equal((7m, 0m, 7m), ((await Stock(_whA, _reagent))!.PhysicalQuantity, (await Stock(_whA, _reagent))!.ReservedQuantity,
            (await Stock(_whA, _reagent))!.AvailableQuantity));
    }

    [Fact]
    public async Task FR_INV_004_backdating_an_issue_does_not_release_an_expired_lot()
    {
        await SeedAsync();
        await PostAsync("Receipt", _whA, "NK-01", null, At(11, 1), new StockMovementLineInput(_reagent, 5, LotNumber: "L1", ExpiryDate: new DateOnly(2026, 11, 8)));
        // Hôm nay 10/11 lô đã hết hạn; ghi ngày chứng từ 05/11 (khi lô còn hạn) vẫn bị chặn.
        Assert.Equal("INV_LOT_NOT_USABLE", (await PostAsync("Issue", _whA, "XK-01", null, At(11, 5),
            new StockMovementLineInput(_reagent, 1, LotNumber: "L1"))).Error.Code);
    }

    [Fact]
    public async Task API_INV_06_inbound_value_of_a_reversed_receipt_nets_to_zero_and_system_numbers_do_not_collide()
    {
        await SeedAsync();
        var receipt = (await PostAsync("Receipt", _whA, "NK-01", new StockMovementLineInput(_gloves, 10, UnitPrice: 2000))).Value;
        await PostAsync("Receipt", _whA, "DAO-NK-01", new StockMovementLineInput(_gloves, 1, UnitPrice: 2000)); // số người dùng trùng tiền tố đảo
        var reversal = await _app.Send(new ReverseStockMovementCommand(receipt.Movement.Id, V(receipt.RowVersion), "Nhập nhầm"));
        Assert.True(reversal.IsSuccess, reversal.IsFailure ? reversal.Error.Code : null);
        var row = Assert.Single((await _app.Send(new GetStockReportQuery(new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 10), null))).Value.Rows);
        Assert.Equal((1m, 2000m), (row.Closing, row.InboundValue)); // 10×2000 nhập, đảo −10×2000, còn phiếu 1×2000
    }

    // ---- Rà soát luồng nghiệp vụ 2026-12-11: A9, B9, B13, C8, C9 (WF09, SQ12) ----

    private async Task<StockCountDetailDto> Count(Guid id) => (await _app.Send(new GetStockCountQuery(id))).Value;

    private async Task<bool> WarehouseFrozen(Guid warehouse) =>
        (await _app.WithScope(sp => sp.GetRequiredService<StockLedger>().CheckNotCountingAsync([warehouse], default))).IsFailure;

    /// <summary>Đợt kiểm kê kho A có dòng phát sinh sê-ri SN-1 (thừa), rồi SN-1 được nhận vào kho B trong lúc chờ duyệt → ghi điều chỉnh lỗi.</summary>
    private async Task<(Guid Approver, Guid CountId)> FailedSerialCountAsync()
    {
        await SeedAsync();
        var approver = await ProcessAsync("Stock_Count");
        var count = (await _app.Send(new CreateStockCountCommand(_whA, "KK-SR", new DateOnly(2026, 11, 10)))).Value;
        count = (await _app.Send(new RecordStockCountCommand(count.Count.Id, V(count.RowVersion),
            [new StockCountLineInput(null, _monitor, null, "SN-1", null, 1, "Máy thừa chưa nhập sổ")]))).Value;
        var submitted = (await _app.Send(new SubmitStockCountCommand(count.Count.Id, null))).Value.Workflow!;
        Assert.True((await PostAsync("Receipt", _whB, "NK-B1", new StockMovementLineInput(_monitor, 1, LotNumber: "SN-1"))).IsSuccess);
        await Decide(approver, submitted.Id, Ems.Modules.Platform.Domain.WorkflowTaskDecision.Approved);
        return (approver, count.Count.Id);
    }

    [Fact]
    public async Task A9_1_posting_failure_after_approval_records_error_unfreezes_warehouse_and_can_be_approved_again()
    {
        var (approver, countId) = await FailedSerialCountAsync();

        var failed = await Count(countId);
        Assert.Equal("Posting_Failed", failed.Count.Status);
        Assert.Equal("INV_SERIAL_IN_STOCK", Assert.Single(failed.PostingErrors!).Code);
        Assert.Null(failed.AdjustmentMovementId); // phần ghi dở bị bỏ, không có chứng từ điều chỉnh
        Assert.False(await WarehouseFrozen(_whA)); // trước đây kho bị cắt số liệu vô hạn
        Assert.Equal(0m, await Physical(_whA, _monitor));
        Assert.True(await _app.Sys(db => db.AuditLogs.AnyAsync(a => a.ResourceType == "Stock_Count" && a.Action == "Post_Failed")));

        // Xử lý: xuất SN-1 khỏi kho B, trình lại và duyệt → ghi điều chỉnh.
        Assert.True((await PostAsync("Issue", _whB, "XK-B1", new StockMovementLineInput(_monitor, 1, LotNumber: "SN-1"))).IsSuccess);
        var again = (await _app.Send(new SubmitStockCountCommand(countId, null))).Value.Workflow!;
        Assert.Equal("Submitted", (await Count(countId)).Count.Status);
        Assert.True(await WarehouseFrozen(_whA));
        await Decide(approver, again.Id, Ems.Modules.Platform.Domain.WorkflowTaskDecision.Approved);

        var posted = await Count(countId);
        Assert.Equal("Posted", posted.Count.Status);
        Assert.NotNull(posted.AdjustmentMovementId);
        Assert.Equal(1m, await Physical(_whA, _monitor));
    }

    [Fact]
    public async Task A9_resubmit_is_blocked_when_warehouse_posted_after_failure_and_failed_count_can_be_cancelled()
    {
        var (_, countId) = await FailedSerialCountAsync();
        _app.Clock.Now = _app.Clock.Now.AddMinutes(5);
        Assert.True((await PostAsync("Receipt", _whA, "NK-A2", new StockMovementLineInput(_gloves, 1))).IsSuccess); // kho hết cắt số liệu

        Assert.Equal("INV_COUNT_STALE", (await _app.Send(new SubmitStockCountCommand(countId, null))).Error.Code);
        var failed = await Count(countId);
        var cancelled = await _app.Send(new CancelStockCountCommand(countId, V(failed.RowVersion)));
        Assert.Equal("Cancelled", cancelled.Value.Count.Status);
    }

    [Fact]
    public async Task A9_resubmit_is_blocked_while_another_count_is_open_in_the_warehouse()
    {
        var (_, countId) = await FailedSerialCountAsync();
        Assert.True((await _app.Send(new CreateStockCountCommand(_whA, "KK-MOI", new DateOnly(2026, 11, 10)))).IsSuccess);
        Assert.Equal("INV_COUNT_OPEN_EXISTS", (await _app.Send(new SubmitStockCountCommand(countId, null))).Error.Code);
    }

    [Fact]
    public void A9_stock_count_state_machine_allows_recovery_and_blocks_other_moves()
    {
        var count = StockCount.Create(Guid.NewGuid(), Guid.NewGuid(), "KK", new DateOnly(2026, 11, 10));
        typeof(Ems.SharedKernel.Domain.Entity).GetProperty("Id")!.SetValue(count, Guid.NewGuid()); // như sau khi EF thêm
        Assert.Throws<Ems.SharedKernel.Domain.DomainException>(() => count.MarkPostingFailed("X", "lỗi")); // chưa trình
        count.Submit(null);
        Assert.Throws<Ems.SharedKernel.Domain.DomainException>(() => count.Cancel()); // đang chờ duyệt không hủy
        count.MarkPostingFailed("INV_SERIAL_IN_STOCK", "Số sê-ri đang có tồn");
        Assert.True(count.IsEditable);
        Assert.False(count.IsOpen); // không cắt số liệu kho
        Assert.Throws<Ems.SharedKernel.Domain.DomainException>(() => count.MarkPosted()); // phải trình lại
        count.Submit(null);
        count.MarkPosted();
        Assert.Throws<Ems.SharedKernel.Domain.DomainException>(() => count.Submit(null));
    }

    [Fact]
    public async Task B9_reservation_above_counted_stock_raises_warning_listing_affected_reservations()
    {
        await SeedAsync();
        var approver = await ProcessAsync("Stock_Count");
        await PostAsync("Receipt", _whA, "NK-01", new StockMovementLineInput(_gloves, 10));
        var reservation = (await _app.Send(new CreateStockReservationCommand(_whA, _gloves, null, 8, null, _unit2))).Value;
        var count = (await _app.Send(new CreateStockCountCommand(_whA, "KK-01", new DateOnly(2026, 11, 10)))).Value;
        count = (await _app.Send(new RecordStockCountCommand(count.Count.Id, V(count.RowVersion),
            [new StockCountLineInput(count.Lines.Single().Line.Id, null, null, null, null, 5, "Hao hụt")]))).Value;
        var submitted = (await _app.Send(new SubmitStockCountCommand(count.Count.Id, null))).Value.Workflow!;
        await Decide(approver, submitted.Id, Ems.Modules.Platform.Domain.WorkflowTaskDecision.Approved);

        Assert.Equal("Posted", (await Count(count.Count.Id)).Count.Status); // điều chỉnh theo số đếm thực tế, không bị chặn bởi giữ chỗ
        var stock = (await Stock(_whA, _gloves))!;
        Assert.Equal((5m, 8m), (stock.PhysicalQuantity, stock.ReservedQuantity));
        var payload = await _app.Sys(db => db.OutboxEvents.Where(e => e.Payload.Contains("\"StockCountReservationShortage\"")).Select(e => e.Payload)
            .SingleAsync());
        Assert.Contains(reservation.Reservation.Id.ToString(), payload);

        Assert.Equal(1, await _app.RunOutboxAsync("StockCountReservationShortage"));
        Assert.True(await _app.Eml(db => db.Notifications.AnyAsync(n => n.UserId == _app.User.UserId && n.SourceId == count.Count.Id)));
    }

    [Fact]
    public async Task B9_no_warning_when_reservations_still_fit_counted_stock()
    {
        await SeedAsync();
        var approver = await ProcessAsync("Stock_Count");
        await PostAsync("Receipt", _whA, "NK-01", new StockMovementLineInput(_gloves, 10));
        await _app.Send(new CreateStockReservationCommand(_whA, _gloves, null, 3, null, _unit2));
        var count = (await _app.Send(new CreateStockCountCommand(_whA, "KK-01", new DateOnly(2026, 11, 10)))).Value;
        count = (await _app.Send(new RecordStockCountCommand(count.Count.Id, V(count.RowVersion),
            [new StockCountLineInput(count.Lines.Single().Line.Id, null, null, null, null, 5, "Hao hụt")]))).Value;
        var submitted = (await _app.Send(new SubmitStockCountCommand(count.Count.Id, null))).Value.Workflow!;
        await Decide(approver, submitted.Id, Ems.Modules.Platform.Domain.WorkflowTaskDecision.Approved);

        Assert.False(await _app.Sys(db => db.OutboxEvents.AnyAsync(e => e.Payload.Contains("\"StockCountReservationShortage\""))));
    }

    [Fact]
    public async Task B13_C9_zero_variance_count_closes_directly_without_approval_or_adjustment()
    {
        await SeedAsync();
        await PostAsync("Receipt", _whA, "NK-01", new StockMovementLineInput(_gloves, 10));
        var count = (await _app.Send(new CreateStockCountCommand(_whA, "KK-01", new DateOnly(2026, 11, 10)))).Value;
        count = (await _app.Send(new RecordStockCountCommand(count.Count.Id, V(count.RowVersion),
            [new StockCountLineInput(count.Lines.Single().Line.Id, null, null, null, null, 10, null)]))).Value;

        var result = (await _app.Send(new SubmitStockCountCommand(count.Count.Id, null))).Value; // không có quy trình duyệt nào được cấu hình
        Assert.Null(result.Workflow);
        Assert.Equal("Posted", result.Count.Count.Status);
        Assert.Null(result.Count.AdjustmentMovementId);
        Assert.False(await WarehouseFrozen(_whA));
        Assert.False(await _app.Sys(db => db.WorkflowInstances.AnyAsync(i => i.ResourceId == count.Count.Id)));
        Assert.True(await _app.Sys(db => db.AuditLogs.AnyAsync(a => a.Action == "Close_No_Variance" && a.ResourceId == count.Count.Id)));
    }

    [Fact]
    public async Task B13_count_with_uncounted_line_is_not_closed_as_zero_variance()
    {
        await SeedAsync();
        await ProcessAsync("Stock_Count");
        await PostAsync("Receipt", _whA, "NK-01", new StockMovementLineInput(_gloves, 10));
        var count = (await _app.Send(new CreateStockCountCommand(_whA, "KK-01", new DateOnly(2026, 11, 10)))).Value;
        Assert.Equal("INV_COUNT_INCOMPLETE", (await _app.Send(new SubmitStockCountCommand(count.Count.Id, null))).Error.Code);
        Assert.Equal("Counting", (await Count(count.Count.Id)).Count.Status);
    }

    [Fact]
    public async Task B13_cancelled_count_unfreezes_warehouse_and_cannot_be_submitted()
    {
        await SeedAsync();
        await PostAsync("Receipt", _whA, "NK-01", new StockMovementLineInput(_gloves, 10));
        var count = (await _app.Send(new CreateStockCountCommand(_whA, "KK-01", new DateOnly(2026, 11, 10)))).Value;
        Assert.True(await WarehouseFrozen(_whA));
        var cancelled = (await _app.Send(new CancelStockCountCommand(count.Count.Id, V(count.RowVersion)))).Value;
        Assert.Equal("Cancelled", cancelled.Count.Status);
        Assert.False(await WarehouseFrozen(_whA));
        Assert.Equal("INV_COUNT_NOT_COUNTING", (await _app.Send(new SubmitStockCountCommand(count.Count.Id, null))).Error.Code);
        Assert.Equal(10m, await Physical(_whA, _gloves));
    }

    [Fact]
    public async Task B13_rejected_count_returns_to_counting_without_changing_stock()
    {
        await SeedAsync();
        var approver = await ProcessAsync("Stock_Count");
        await PostAsync("Receipt", _whA, "NK-01", new StockMovementLineInput(_gloves, 10));
        var count = (await _app.Send(new CreateStockCountCommand(_whA, "KK-01", new DateOnly(2026, 11, 10)))).Value;
        count = (await _app.Send(new RecordStockCountCommand(count.Count.Id, V(count.RowVersion),
            [new StockCountLineInput(count.Lines.Single().Line.Id, null, null, null, null, 7, "Hao hụt")]))).Value;
        var submitted = (await _app.Send(new SubmitStockCountCommand(count.Count.Id, null))).Value.Workflow!;
        await Decide(approver, submitted.Id, Ems.Modules.Platform.Domain.WorkflowTaskDecision.Rejected);

        Assert.Equal("Counting", (await Count(count.Count.Id)).Count.Status);
        Assert.Equal(10m, await Physical(_whA, _gloves));
        Assert.True(await WarehouseFrozen(_whA)); // đếm lại: kho vẫn cắt số liệu
    }

    [Fact]
    public async Task C9_variance_value_is_published_to_finance_and_listed_in_reconciliation_report()
    {
        await SeedAsync();
        var approver = await ProcessAsync("Stock_Count");
        await PostAsync("Receipt", _whA, "NK-01", new StockMovementLineInput(_gloves, 10, UnitPrice: 2000),
            new StockMovementLineInput(_reagent, 5, LotNumber: "L2", ExpiryDate: new DateOnly(2027, 12, 1), UnitPrice: 5000));
        var count = (await _app.Send(new CreateStockCountCommand(_whA, "KK-01", new DateOnly(2026, 11, 10)))).Value;
        var gloves = count.Lines.Single(l => l.ItemCode == "GT").Line.Id;
        var reagent = count.Lines.Single(l => l.ItemCode == "TT").Line.Id;
        count = (await _app.Send(new RecordStockCountCommand(count.Count.Id, V(count.RowVersion),
        [
            new StockCountLineInput(gloves, null, null, null, null, 8, "Hao hụt"),
            new StockCountLineInput(reagent, null, null, null, null, 5, null),
            new StockCountLineInput(null, _reagent, null, "L9", new DateOnly(2027, 3, 1), 2, "Lô thừa"),
        ]))).Value;
        var submitted = (await _app.Send(new SubmitStockCountCommand(count.Count.Id, null))).Value.Workflow!;
        await Decide(approver, submitted.Id, Ems.Modules.Platform.Domain.WorkflowTaskDecision.Approved);

        var payload = await _app.Sys(db => db.OutboxEvents.Where(e => e.Payload.Contains("\"StockCountAdjustmentPosted\"")).Select(e => e.Payload)
            .SingleAsync());
        Assert.Contains("\"netValue\":6000", payload);

        var report = (await _app.Send(new GetStockCountReconciliationQuery(new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30), null))).Value;
        var row = Assert.Single(report.Counts);
        Assert.Equal((10_000m, 4_000m, 6_000m, false), (row.IncreaseValue, row.DecreaseValue, row.NetValue, row.HasUnpricedLines));
        Assert.Equal(6_000m, report.NetValue);
        var fin = await _app.WithScope(sp => sp.GetRequiredService<IInventoryModuleApi>()
            .GetStockCountReconciliationAsync(new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30)));
        Assert.Equal(6_000m, fin.NetValue);
        Assert.Empty((await _app.Send(new GetStockCountReconciliationQuery(new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 31), null))).Value.Counts);
    }

    [Fact]
    public async Task C9_unpriced_variance_is_flagged_for_manual_reconciliation()
    {
        await SeedAsync();
        var approver = await ProcessAsync("Stock_Count");
        await PostAsync("Receipt", _whA, "NK-01", new StockMovementLineInput(_gloves, 10)); // không có đơn giá
        var count = (await _app.Send(new CreateStockCountCommand(_whA, "KK-01", new DateOnly(2026, 11, 10)))).Value;
        count = (await _app.Send(new RecordStockCountCommand(count.Count.Id, V(count.RowVersion),
            [new StockCountLineInput(count.Lines.Single().Line.Id, null, null, null, null, 9, "Hao hụt")]))).Value;
        var submitted = (await _app.Send(new SubmitStockCountCommand(count.Count.Id, null))).Value.Workflow!;
        await Decide(approver, submitted.Id, Ems.Modules.Platform.Domain.WorkflowTaskDecision.Approved);

        var row = Assert.Single((await _app.Send(new GetStockCountReconciliationQuery(new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30), null)))
            .Value.Counts);
        Assert.True(row.HasUnpricedLines, System.Text.Json.JsonSerializer.Serialize(row));
        Assert.Null(Assert.Single(row.Lines).Value);
    }

    private async Task<(Guid OrderId, Guid LineId)> ApprovedOrderAsync(Guid item, decimal quantity, decimal price)
    {
        foreach (var type in new[] { "Purchase_Request", "Purchase_Order" }) await ProcessAsync(type);
        var budget = (await _app.Send(new CreateBudgetCommand("NS-KHO", _unit, null, new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31), "VND",
            [new BudgetLineInput("VTTH", 100_000_000, 0)]))).Value;
        await _app.ApproveAsync("Budget", budget.Budget.Id);
        var budgetLine = budget.Lines.Single().Id;
        var partner = (await _app.Send(new CreatePartnerCommand("NCC1", "Công ty A", "Supplier", null, null))).Value.Id;
        var supplier = (await _app.Send(new CreateSupplierCommand(partner))).Value.Supplier.Id;
        var request = (await _app.Send(new CreatePurchaseRequestCommand(_unit, null, "NC-01", "Mua máy",
            [new PurchaseRequestLineInput(null, "Máy đo huyết áp", quantity, quantity * price, budgetLine)]))).Value;
        await _app.ApproveAsync("Purchase_Request", request.Request.Id);
        var quotation = (await _app.Send(new CreateQuotationCommand(request.Request.Id, supplier, quantity * price, "VND", null, null))).Value;
        await _app.Send(new SelectQuotationCommand(quotation.Id, "Duy nhất"));
        var order = (await _app.Send(new CreatePurchaseOrderCommand("DM-01", supplier, request.Request.Id, "VND", null,
            [new PurchaseOrderLineInput("Máy đo huyết áp", quantity, price, budgetLine, item)]))).Value;
        await _app.Send(new SubmitPurchaseOrderCommand(order.Order.Id));
        await _app.ApproveAsync("Purchase_Order", order.Order.Id);
        return (order.Order.Id, order.Lines.Single().Line.Id);
    }

    [Fact]
    public async Task C8_equipment_receipt_line_creates_linked_draft_equipment_once_per_unit()
    {
        await SeedAsync();
        var meter = (await _app.Send(new CreateItemCommand("MDHA", "Máy đo huyết áp", "Cái", "Quantity"))).Value.Item.Id;
        var type = (await _app.Send(new CreateEquipmentTypeCommand("MDHA", "Máy đo huyết áp"))).Value.Id;
        var (order, line) = await ApprovedOrderAsync(meter, 3, 1_000_000);

        Assert.Equal(ErrorType.Validation, (await _app.Send(new PostGoodsReceiptCommand(order, At(11, 10),
            [new GoodsReceiptLineInput(line, 1.5m, 0, EquipmentTypeId: type)], _whA))).Error.Type); // mỗi đơn vị một hồ sơ
        Assert.Equal("EQUIPMENT_TYPE_REFERENCE_NOT_FOUND", (await _app.Send(new PostGoodsReceiptCommand(order, At(11, 10),
            [new GoodsReceiptLineInput(line, 2, 0, EquipmentTypeId: Guid.NewGuid())], _whA))).Error.Code);

        var receipt = (await _app.Send(new PostGoodsReceiptCommand(order, At(11, 10),
            [new GoodsReceiptLineInput(line, 2, 1, EquipmentTypeId: type)], _whA))).Value;
        Assert.Empty(await _app.Asset(db => db.Equipment.ToListAsync())); // tạo sau, qua Outbox (không gọi AST trong giao dịch PUR)

        Assert.Equal(1, await _app.RunOutboxAsync("GoodsReceiptEquipmentReceived"));
        var receiptLine = receipt.Lines.Single().Id;
        var equipment = await _app.Asset(db => db.Equipment.OrderBy(e => e.Code).ToListAsync());
        Assert.Equal(2, equipment.Count); // chỉ phần nhận đạt
        Assert.All(equipment, e => Assert.Equal((Ems.Modules.Asset.Domain.EquipmentLifecycleStatus.Draft, (Guid?)meter, type), (e.LifecycleStatus, e.ItemId, e.TypeId)));
        var origins = await _app.Asset(db => db.EquipmentOrigins.ToListAsync());
        Assert.Equal([1, 2], origins.Select(o => o.Sequence).Order());
        Assert.All(origins, o => Assert.Equal(("Goods_Receipt_Line", receiptLine, (Guid?)receipt.Receipt.Id), (o.SourceType, o.SourceId, o.ReferenceId)));

        // Giao lại cùng sự kiện: không tạo trùng.
        var again = await _app.WithScope(sp => sp.GetRequiredService<EquipmentFromReceiptService>().CreateDraftsAsync(
            new EquipmentFromReceiptService.Received(receipt.Receipt.Id, order,
                [new EquipmentFromReceiptService.Line(receiptLine, type, meter, "Máy đo huyết áp", 2, null)]), default));
        Assert.Equal(0, again);
        Assert.Equal(2, await _app.Asset(db => db.Equipment.CountAsync()));
    }

    [Fact]
    public async Task C8_receipt_line_without_equipment_type_creates_no_equipment()
    {
        await SeedAsync();
        var (order, line) = await ApprovedOrderAsync(_gloves, 10, 2000);
        Assert.True((await _app.Send(new PostGoodsReceiptCommand(order, At(11, 10), [new GoodsReceiptLineInput(line, 10, 0)], _whA))).IsSuccess);
        Assert.Equal(0, await _app.RunOutboxAsync("GoodsReceiptEquipmentReceived"));
    }

    public void Dispose() => _app.Dispose();
}
