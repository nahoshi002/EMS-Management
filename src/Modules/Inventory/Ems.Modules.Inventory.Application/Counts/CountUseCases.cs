using System.Security.Cryptography;
using System.Text;
using Ems.BuildingBlocks.Application.Errors;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Paging;
using Ems.BuildingBlocks.Application.Persistence;
using Ems.BuildingBlocks.Application.Security;
using Ems.BuildingBlocks.Application.Validation;
using Ems.BuildingBlocks.Application.Workflow;
using Ems.Modules.Documents.Contracts;
using Ems.Modules.Inventory.Application.Movements;
using Ems.Modules.Inventory.Contracts;
using Ems.Modules.Inventory.Domain;
using Ems.Modules.Platform.Contracts;
using Ems.SharedKernel.Results;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Ems.Modules.Inventory.Application.Counts;

// FR-INV-006 (kiểm kê, chênh lệch, nguyên nhân, phê duyệt; tồn chỉ đổi qua chứng từ), WF09, NV-06 (Stock_Count_Line), UAT-062.

[RequirePermission(InventoryPermissions.MovementRead)]
public sealed record ListStockCountsQuery(Guid? WarehouseId, StockCountStatus? Status) : IQuery<IReadOnlyList<StockCountDto>>;

[RequirePermission(InventoryPermissions.MovementRead)]
public sealed record GetStockCountQuery(Guid Id) : IQuery<StockCountDetailDto>;

/// <summary>WF09 bước 1: lập đợt và chụp số tồn tại thời điểm; kho cắt số liệu tới khi đợt kết thúc.</summary>
[RequirePermission(InventoryPermissions.CountManage)]
public sealed record CreateStockCountCommand(Guid WarehouseId, string Number, DateOnly CountDate) : ICommand<StockCountDetailDto>;

/// <summary>Ghi số đếm và nguyên nhân chênh lệch (If-Match).</summary>
[RequirePermission(InventoryPermissions.CountManage)]
public sealed record RecordStockCountCommand(Guid Id, byte[] RowVersion, IReadOnlyList<StockCountLineInput> Lines) : ICommand<StockCountDetailDto>;

/// <summary>
/// Trình duyệt điều chỉnh qua SYS (202); biên bản kiểm kê (DOC) tùy chọn. Không chênh lệch → đóng thẳng, không duyệt (C9, 200).
/// Trình lại từ Posting_Failed (A9): chặn khi kho đã có chứng từ ghi sổ sau lỗi hoặc đã có đợt kiểm kê khác đang mở.
/// </summary>
[RequirePermission(InventoryPermissions.CountSubmit)]
public sealed record SubmitStockCountCommand(Guid Id, Guid? ResultDocumentId) : ICommand<StockCountSubmissionDto>;

/// <summary>Kết quả trình: <paramref name="Workflow"/> = quy trình duyệt khi có chênh lệch; null khi không chênh lệch – đợt đóng thẳng (C9).</summary>
public sealed record StockCountSubmissionDto(StockCountDetailDto Count, WorkflowInstanceDto? Workflow);

[RequirePermission(InventoryPermissions.CountManage)]
public sealed record CancelStockCountCommand(Guid Id, byte[] RowVersion) : ICommand<StockCountDetailDto>;

internal sealed class CreateStockCountValidator : AbstractValidator<CreateStockCountCommand>
{
    public CreateStockCountValidator()
    {
        RuleFor(x => x.WarehouseId).RequiredId();
        RuleFor(x => x.Number).RequiredText(50);
    }
}

internal sealed class RecordStockCountValidator : AbstractValidator<RecordStockCountCommand>
{
    public RecordStockCountValidator()
    {
        RuleFor(x => x.Lines).NotEmpty();
        RuleForEach(x => x.Lines).ChildRules(l =>
        {
            l.RuleFor(x => x.CountedQuantity).GreaterThanOrEqualTo(0);
            l.RuleFor(x => x.Reason).MaximumLength(500);
            l.RuleFor(x => x.ItemId).NotNull().When(x => x.LineId is null).WithMessage(_ => Texts.T("Dòng phát sinh cần vật tư."));
        });
    }
}

internal sealed class StockCountHandlers(
    IInventoryDbContext db,
    ICurrentUser currentUser,
    InvAccess access,
    StockLedger ledger,
    MovementPoster poster,
    IDocumentsModuleApi documents,
    IWorkflowModuleApi workflow) :
    IQueryHandler<ListStockCountsQuery, IReadOnlyList<StockCountDto>>,
    IQueryHandler<GetStockCountQuery, StockCountDetailDto>,
    ICommandHandler<CreateStockCountCommand, StockCountDetailDto>,
    ICommandHandler<RecordStockCountCommand, StockCountDetailDto>,
    ICommandHandler<SubmitStockCountCommand, StockCountSubmissionDto>,
    ICommandHandler<CancelStockCountCommand, StockCountDetailDto>
{
    public async Task<Result<IReadOnlyList<StockCountDto>>> Handle(ListStockCountsQuery query, CancellationToken cancellationToken)
    {
        var ids = (await access.WarehouseIdsAsync(db, InventoryPermissions.MovementRead, cancellationToken))?.ToList();
        return await db.StockCounts.AsNoTracking()
            .WhereIf(ids is not null, c => ids!.Contains(c.WarehouseId))
            .WhereIf(query.WarehouseId is not null, c => c.WarehouseId == query.WarehouseId)
            .WhereIf(query.Status is not null, c => c.Status == query.Status)
            .OrderByDescending(c => c.CountDate).Select(StockCountMappings.Projection).ToListAsync(cancellationToken);
    }

    public async Task<Result<StockCountDetailDto>> Handle(GetStockCountQuery query, CancellationToken cancellationToken)
    {
        var count = await db.StockCounts.AsNoTracking().FirstOrDefaultAsync(c => c.Id == query.Id, cancellationToken);
        if (count is null || !await CanUseAsync(InventoryPermissions.MovementRead, count.WarehouseId, cancellationToken))
            return CommonErrors.NotFound(nameof(StockCount));
        return await CountDetails.BuildAsync(db, count, cancellationToken);
    }

    public async Task<Result<StockCountDetailDto>> Handle(CreateStockCountCommand command, CancellationToken cancellationToken)
    {
        var warehouse = await db.Warehouses.FirstOrDefaultAsync(w => w.Id == command.WarehouseId, cancellationToken);
        if (warehouse is null || !await access.CanUseAsync(InventoryPermissions.CountManage, warehouse, cancellationToken))
            return CommonErrors.ReferenceNotFound(nameof(Warehouse), "warehouseId");
        if (!warehouse.IsActive) return InventoryErrors.WarehouseInactive;
        if ((await ledger.CheckNotCountingAsync([warehouse.Id], cancellationToken)).IsFailure) return InventoryErrors.CountOpenExists;
        var number = command.Number.Trim();
        if (await db.StockCounts.AnyAsync(c => c.Number == number, cancellationToken)) return CommonErrors.DuplicateCode(nameof(StockCount), number);

        var count = StockCount.Create(currentUser.CompanyId, warehouse.Id, number, command.CountDate);
        db.StockCounts.Add(count);
        // Chụp số tồn: mọi dòng số dư có tồn vật lý của kho (giữ chỗ không phải tồn đếm được).
        var balances = await db.StockBalances.Where(b => b.WarehouseId == warehouse.Id).ToListAsync(cancellationToken);
        foreach (var balance in balances.Where(b => b.PhysicalQuantity != 0))
            db.StockCountLines.Add(StockCountLine.Create(currentUser.CompanyId, count.Id, balance.ItemId, balance.StockLotId, balance.PhysicalQuantity));
        // Khóa số dư kho: ghi sổ song song ngay lúc chụp → một bên 409/412, số chụp không lệch với chứng từ.
        foreach (var balance in balances) db.LockForUpdate(balance);
        db.LockForUpdate(warehouse); // hai đợt kiểm kê cùng kho lập song song
        var saved = await ledger.SaveAsync(cancellationToken);
        if (saved.IsFailure) return saved.Error;
        return await CountDetails.BuildAsync(db, count, cancellationToken);
    }

    public async Task<Result<StockCountDetailDto>> Handle(RecordStockCountCommand command, CancellationToken cancellationToken)
    {
        var count = await db.StockCounts.FirstOrDefaultAsync(c => c.Id == command.Id, cancellationToken);
        if (count is null || !await CanUseAsync(InventoryPermissions.CountManage, count.WarehouseId, cancellationToken))
            return CommonErrors.NotFound(nameof(StockCount));
        var version = db.CheckAndTrackVersion(count, command.RowVersion);
        if (version.IsFailure) return version.Error;
        if (!count.IsEditable) return InventoryErrors.CountNotCounting; // A9: sửa số đếm được khi ghi điều chỉnh lỗi

        var lines = await db.StockCountLines.Where(l => l.StockCountId == count.Id).ToListAsync(cancellationToken);
        foreach (var input in command.Lines)
        {
            if (input.LineId is { } lineId)
            {
                var line = lines.FirstOrDefault(l => l.Id == lineId);
                if (line is null) return CommonErrors.NotFound(nameof(StockCountLine));
                line.Count(input.CountedQuantity, input.Reason);
                continue;
            }
            // Dòng phát sinh: vật tư/lô có thực tế nhưng không có trong số hệ thống.
            var item = await db.Items.AsNoTracking().FirstOrDefaultAsync(i => i.Id == input.ItemId, cancellationToken);
            if (item is null) return CommonErrors.ReferenceNotFound(nameof(Item), "itemId");
            var lot = await poster.ResolveLotAsync(StockMovementType.Adjustment, item, input.StockLotId, input.LotNumber, input.ExpiryDate, null,
                cancellationToken);
            if (lot.IsFailure) return lot.Error;
            if (lines.Any(l => l.ItemId == item.Id && l.StockLotId == lot.Value)) return InventoryErrors.CountLineDuplicate;
            var added = StockCountLine.Create(currentUser.CompanyId, count.Id, item.Id, lot.Value, 0);
            added.Count(input.CountedQuantity, input.Reason);
            db.StockCountLines.Add(added);
            lines.Add(added);
        }
        db.LockForUpdate(count); // đổi dòng đổi phiên bản hồ sơ trình duyệt
        await db.SaveChangesAsync(cancellationToken);
        return await CountDetails.BuildAsync(db, count, cancellationToken);
    }

    public async Task<Result<StockCountSubmissionDto>> Handle(SubmitStockCountCommand command, CancellationToken cancellationToken)
    {
        var count = await db.StockCounts.FirstOrDefaultAsync(c => c.Id == command.Id, cancellationToken);
        if (count is null || !await CanUseAsync(InventoryPermissions.CountSubmit, count.WarehouseId, cancellationToken))
            return CommonErrors.NotFound(nameof(StockCount));
        if (!count.IsEditable) return InventoryErrors.CountNotCounting;
        if (command.ResultDocumentId is { } doc && !await documents.DocumentExistsAsync(doc, cancellationToken))
            return CommonErrors.ReferenceNotFound("Document", "resultDocumentId");
        if (count.IsPostingFailed)
        {
            // A9: kho đã hết cắt số liệu từ lúc lỗi – đợt khác đang mở hoặc chứng từ ghi sổ sau lỗi làm số hệ thống của đợt không còn đúng.
            if (await db.StockCounts.AnyAsync(c => c.Id != count.Id && c.WarehouseId == count.WarehouseId
                                                   && (c.Status == StockCountStatus.Counting || c.Status == StockCountStatus.Submitted), cancellationToken))
                return InventoryErrors.CountOpenExists;
            var failedAt = await db.StockCountPostingErrors.Where(e => e.StockCountId == count.Id)
                .MaxAsync(e => (DateTimeOffset?)e.CreatedAt, cancellationToken);
            if (failedAt is { } at && await db.StockMovements.AnyAsync(m =>
                    (m.WarehouseId == count.WarehouseId || m.DestinationWarehouseId == count.WarehouseId)
                    && (m.Status == StockMovementStatus.Posted || m.Status == StockMovementStatus.Reversed)
                    && (m.UpdatedAt ?? m.CreatedAt) > at, cancellationToken))
                return InventoryErrors.CountStale;
        }

        var lines = await db.StockCountLines.AsNoTracking().Where(l => l.StockCountId == count.Id).ToListAsync(cancellationToken);
        if (lines.All(l => l.Difference == 0))
        {
            // C9 (chốt 2026-12-12): đếm đủ, không chênh lệch → đóng thẳng, không quy trình duyệt, không chứng từ điều chỉnh.
            count.CloseWithoutVariance(command.ResultDocumentId);
            db.RecordAccess(CountWorkflow.Type, count.Id, "Close_No_Variance");
            await db.SaveChangesAsync(cancellationToken);
            return new StockCountSubmissionDto(await CountDetails.BuildAsync(db, count, cancellationToken), null);
        }

        var submitted = await workflow.SubmitAsync(CountWorkflow.Type, count.Id, cancellationToken); // kiểm tra đủ số đếm, nguyên nhân
        if (submitted.IsFailure) return submitted.Error;
        count.Submit(command.ResultDocumentId);
        await db.SaveChangesAsync(cancellationToken);
        return new StockCountSubmissionDto(await CountDetails.BuildAsync(db, count, cancellationToken), submitted.Value);
    }

    public async Task<Result<StockCountDetailDto>> Handle(CancelStockCountCommand command, CancellationToken cancellationToken)
    {
        var count = await db.StockCounts.FirstOrDefaultAsync(c => c.Id == command.Id, cancellationToken);
        if (count is null || !await CanUseAsync(InventoryPermissions.CountManage, count.WarehouseId, cancellationToken))
            return CommonErrors.NotFound(nameof(StockCount));
        var version = db.CheckAndTrackVersion(count, command.RowVersion);
        if (version.IsFailure) return version.Error;
        count.Cancel();
        await db.SaveChangesAsync(cancellationToken);
        return await CountDetails.BuildAsync(db, count, cancellationToken);
    }

    private async Task<bool> CanUseAsync(string permission, Guid warehouseId, CancellationToken cancellationToken)
    {
        var warehouse = await db.Warehouses.AsNoTracking().FirstAsync(w => w.Id == warehouseId, cancellationToken);
        return await access.CanUseAsync(permission, warehouse, cancellationToken);
    }
}

internal static class CountDetails
{
    public static async Task<StockCountDetailDto> BuildAsync(IInventoryDbContext db, StockCount count, CancellationToken cancellationToken)
    {
        var lines = await db.StockCountLines.AsNoTracking().Where(l => l.StockCountId == count.Id).ToListAsync(cancellationToken);
        var itemIds = lines.Select(l => l.ItemId).Distinct().ToList();
        var items = await db.Items.AsNoTracking().Where(i => itemIds.Contains(i.Id)).ToDictionaryAsync(i => i.Id, i => i.Code, cancellationToken);
        var lotIds = lines.Select(l => l.StockLotId).OfType<Guid>().Distinct().ToList();
        var lots = await db.StockLots.AsNoTracking().Where(l => lotIds.Contains(l.Id)).ToDictionaryAsync(l => l.Id, l => l.Number, cancellationToken);
        var lineIds = lines.Select(l => (Guid?)l.Id).ToList();
        var adjustment = await (from l in db.StockMovementLines.AsNoTracking()
                                join m in db.StockMovements.AsNoTracking() on l.StockMovementId equals m.Id
                                where lineIds.Contains(l.SourceLineId) && m.Type == StockMovementType.Adjustment
                                select (Guid?)m.Id).FirstOrDefaultAsync(cancellationToken);
        var errors = await db.StockCountPostingErrors.AsNoTracking().Where(e => e.StockCountId == count.Id)
            .OrderByDescending(e => e.CreatedAt).ToListAsync(cancellationToken);
        return new StockCountDetailDto(count.ToDto(),
            lines.OrderBy(l => items[l.ItemId]).ThenBy(l => l.StockLotId is { } id ? lots[id] : "")
                .Select(l => new StockCountLineViewDto(l.ToDto(), items[l.ItemId],
                    l.StockLotId is { } id ? lots[id] : null, l.Difference)).ToList(),
            adjustment,
            errors.Select(e => e.ToDto() with { Message = Texts.T(e.Message) }).ToList());
    }
}

/// <summary>
/// Đợt kiểm kê là hồ sơ nguồn quy trình duyệt (Resource_Type = "Stock_Count", WF09). Duyệt → ghi chứng từ điều chỉnh (Adjustment, số lượng có dấu =
/// chênh lệch) và Posted; từ chối/trả bổ sung/hủy quy trình → về đang đếm. Phiên bản hồ sơ = mã băm số đếm và nguyên nhân.
/// </summary>
internal sealed class CountWorkflow(IInventoryDbContext db, MovementPoster poster, StockLedger ledger, ICurrentUser currentUser, TimeProvider clock,
    ILogger<CountWorkflow> logger) : IWorkflowResourceProvider, IWorkflowOutcomeHandler
{
    public const string Type = "Stock_Count";

    public string ResourceType => Type;

    public static string VersionOf(IEnumerable<StockCountLine> lines) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join("|", lines.OrderBy(l => l.Id)
            .Select(l => $"{l.Id}:{l.CountedQuantity}:{l.Reason}")))));

    public async Task<Result<WorkflowResourceSnapshot>> GetSnapshotAsync(Guid resourceId, CancellationToken cancellationToken = default)
    {
        var count = await db.StockCounts.AsNoTracking().FirstOrDefaultAsync(c => c.Id == resourceId, cancellationToken);
        if (count is null) return CommonErrors.NotFound(nameof(StockCount));
        if (!count.IsOpen && !count.IsPostingFailed) return InventoryErrors.CountNotCounting; // A9: trình lại sau lỗi ghi điều chỉnh
        var lines = await db.StockCountLines.AsNoTracking().Where(l => l.StockCountId == count.Id).ToListAsync(cancellationToken);
        if (lines.Any(l => l.CountedQuantity is null || (l.Difference != 0 && string.IsNullOrWhiteSpace(l.Reason)))) return InventoryErrors.CountIncomplete;
        return new WorkflowResourceSnapshot(VersionOf(lines), count.CreatedByUserId, null);
    }

    public async Task ApplyAsync(WorkflowCompletion completion, CancellationToken cancellationToken = default)
    {
        var count = await db.StockCounts.FirstOrDefaultAsync(c => c.Id == completion.ResourceId, cancellationToken);
        if (count is null || count.Status != StockCountStatus.Submitted) return; // đã xử lý (gọi lại an toàn)
        var lines = await db.StockCountLines.AsNoTracking().Where(l => l.StockCountId == count.Id).ToListAsync(cancellationToken);
        if (completion.Outcome != WorkflowOutcome.Approved || VersionOf(lines) != completion.ResourceVersion)
        {
            if (completion.Outcome == WorkflowOutcome.Approved)
                logger.LogWarning("Đợt kiểm kê {CountId} đổi sau khi trình (quy trình {InstanceId}): về đang đếm.", count.Id, completion.InstanceId);
            count.BackToCounting();
            await db.SaveChangesAsync(cancellationToken);
            return;
        }

        var differences = lines.Where(l => l.Difference is { } d && d != 0).ToList();
        if (differences.Count > 0)
        {
            var movementId = Guid.NewGuid();
            var movement = StockMovement.CreateSystem(movementId, currentUser.CompanyId, StockMovementType.Adjustment, count.WarehouseId, null,
                MovementPoster.SystemNumber("DC", count.Number, movementId), clock.GetUtcNow());
            db.StockMovements.Add(movement);
            // C9: định giá chênh lệch theo bình quân giá nhập đã ghi sổ của vật tư (chưa có giá → để trống, báo cáo đánh dấu cần đối chiếu tay).
            var prices = await CountValuation.UnitPricesAsync(db, differences.Select(l => l.ItemId).Distinct().ToList(), cancellationToken);
            var movementLines = differences.Select(l => StockMovementLine.Create(currentUser.CompanyId, movement.Id, l.ItemId, l.StockLotId,
                l.Difference!.Value, prices.TryGetValue(l.ItemId, out var price) ? price : null, l.Id, signed: true)).ToList();
            foreach (var line in movementLines) db.StockMovementLines.Add(line);
            var posted = await poster.PostAsync(movement, movementLines, cancellationToken);
            if (posted.IsFailure)
            {
                await FailAsync(count.Id, posted.Error, completion.InstanceId, cancellationToken);
                return;
            }
            count.RaiseAdjustmentPosted(movement.Id, movementLines.Select(l => new StockCountVarianceLine(l.ItemId, l.StockLotId, l.Quantity, l.UnitPrice,
                l.UnitPrice is { } p ? CountValuation.Value(l.Quantity, p) : null)).ToList());
            await RaiseShortageAsync(count, differences.Select(l => l.ItemId).Distinct().ToList(), cancellationToken);
        }
        count.MarkPosted();
        var saved = await ledger.SaveAsync(cancellationToken);
        if (saved.IsFailure) throw new InvalidOperationException($"Ghi điều chỉnh kiểm kê {count.Number} xung đột: {saved.Error.Code} – xử lý lại.");
    }

    /// <summary>
    /// A9: ghi điều chỉnh lỗi (vd sê-ri đang có tồn ở kho khác) – bỏ phần ghi dở, đưa đợt về Posting_Failed kèm lỗi để xử lý và trình lại;
    /// kho hết cắt số liệu (không để kho bị khóa vô hạn như trước). Gọi lại an toàn: đợt không còn Submitted thì bỏ qua.
    /// </summary>
    private async Task FailAsync(Guid countId, Error error, Guid instanceId, CancellationToken cancellationToken)
    {
        db.DiscardChanges();
        var count = await db.StockCounts.FirstAsync(c => c.Id == countId, cancellationToken);
        if (count.Status != StockCountStatus.Submitted) return;
        db.StockCountPostingErrors.Add(count.MarkPostingFailed(error.Code, error.Message));
        db.RecordAccess(Type, count.Id, "Post_Failed", new { code = error.Code, message = error.Message, instanceId });
        await db.SaveChangesAsync(cancellationToken);
        logger.LogWarning("Đợt kiểm kê {CountId} ghi điều chỉnh lỗi {Code}: chuyển Posting_Failed, kho hết cắt số liệu.", count.Id, error.Code);
    }

    /// <summary>
    /// B9: sau điều chỉnh, tổng giữ chỗ còn mở vượt tồn vật lý (theo vật tư, và theo lô khi giữ chỗ chỉ định lô) → sự kiện cảnh báo kèm danh sách giữ
    /// chỗ bị ảnh hưởng; người nhận = người lập giữ chỗ và người lập đợt. Không tự hủy/giảm giữ chỗ.
    /// </summary>
    private async Task RaiseShortageAsync(StockCount count, IReadOnlyList<Guid> itemIds, CancellationToken cancellationToken)
    {
        // Truy vấn có theo dõi trả về đúng đối tượng số dư đã được ledger cập nhật trong bộ nhớ (chưa lưu).
        var balances = await db.StockBalances.Where(b => b.WarehouseId == count.WarehouseId && itemIds.Contains(b.ItemId)).ToListAsync(cancellationToken);
        var reservations = await db.StockReservations.AsNoTracking()
            .Where(r => r.WarehouseId == count.WarehouseId && itemIds.Contains(r.ItemId) && r.Status == StockReservationStatus.Open)
            .ToListAsync(cancellationToken);
        var shortages = new List<StockCountReservationShortageLine>();
        foreach (var item in balances.GroupBy(b => b.ItemId))
        {
            var physical = item.Sum(b => b.PhysicalQuantity);
            var reserved = item.Sum(b => b.ReservedQuantity);
            if (reserved > physical)
            {
                shortages.Add(new StockCountReservationShortageLine(item.Key, null, physical, reserved,
                    reservations.Where(r => r.ItemId == item.Key).Select(r => r.Id).ToList()));
                continue;
            }
            foreach (var lot in item.Where(b => b.StockLotId is not null && b.ReservedQuantity > b.PhysicalQuantity))
                shortages.Add(new StockCountReservationShortageLine(item.Key, lot.StockLotId, lot.PhysicalQuantity, lot.ReservedQuantity,
                    reservations.Where(r => r.ItemId == item.Key && r.StockLotId == lot.StockLotId).Select(r => r.Id).ToList()));
        }
        if (shortages.Count == 0) return;
        var affected = shortages.SelectMany(s => s.ReservationIds).ToHashSet();
        var recipients = reservations.Where(r => affected.Contains(r.Id)).Select(r => r.CreatedByUserId)
            .Append(count.CreatedByUserId).OfType<Guid>().Distinct().ToList();
        count.RaiseReservationShortage(shortages, recipients);
        db.RecordAccess(Type, count.Id, "Reservation_Shortage", new { reservations = affected });
    }
}

/// <summary>C9: định giá chênh lệch kiểm kê.</summary>
internal static class CountValuation
{
    /// <summary>
    /// Bình quân gia quyền đơn giá các dòng phiếu nhập (Receipt) đã ghi sổ, còn hiệu lực, có đơn giá – theo vật tư (đơn vị cơ sở).
    /// Giả định (chưa có phương pháp tính giá xuất – chốt 2026-11-12); Tài chính đối chiếu và tự ghi chứng từ.
    /// </summary>
    public static async Task<Dictionary<Guid, decimal>> UnitPricesAsync(IInventoryDbContext db, IReadOnlyList<Guid> itemIds,
        CancellationToken cancellationToken)
    {
        var receipts = await (from l in db.StockMovementLines.AsNoTracking()
                              join m in db.StockMovements.AsNoTracking() on l.StockMovementId equals m.Id
                              where m.Type == StockMovementType.Receipt && m.Status == StockMovementStatus.Posted
                                    && itemIds.Contains(l.ItemId) && l.UnitPrice > 0 && l.Quantity > 0 // đơn giá 0/trống: chưa định giá
                              select new { l.ItemId, l.Quantity, Price = l.UnitPrice!.Value }).ToListAsync(cancellationToken);
        return receipts.GroupBy(r => r.ItemId).ToDictionary(g => g.Key,
            g => Math.Round(g.Sum(r => r.Quantity * r.Price) / g.Sum(r => r.Quantity), 4, MidpointRounding.AwayFromZero));
    }

    public static decimal Value(decimal quantity, decimal unitPrice) => Math.Round(quantity * unitPrice, 2, MidpointRounding.AwayFromZero);
}
