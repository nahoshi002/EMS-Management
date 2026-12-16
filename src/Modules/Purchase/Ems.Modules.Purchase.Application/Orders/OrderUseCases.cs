using Ems.BuildingBlocks.Application.Errors;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Paging;
using Ems.BuildingBlocks.Application.Persistence;
using Ems.BuildingBlocks.Application.Security;
using Ems.BuildingBlocks.Application.Validation;
using Ems.BuildingBlocks.Application.Workflow;
using Ems.Modules.Documents.Contracts;
using Ems.Modules.Inventory.Contracts;
using Ems.Modules.Platform.Contracts;
using Ems.Modules.Purchase.Contracts;
using Ems.Modules.Purchase.Domain;
using Ems.SharedKernel.Results;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Ems.Modules.Purchase.Application.Orders;

// FR-PUR-004 (đơn mua, phiên bản, duyệt lại), FR-PUR-005 (nhận từng phần, nghiệm thu dịch vụ), FR-FIN-002 (giữ ngân sách khi trình đơn mua),
// API-PUR-01..05, API-PUR-08, SQ04, AC03.

[RequirePermission(PurchasePermissions.OrderRead)]
/// <summary>Number: đúng số đơn; Search: số đơn hoặc mã/tên nhà cung cấp chứa từ khóa.</summary>
/// <param name="AwaitingReceipt">Đã duyệt hoặc nhận một phần – thẻ trang chủ PUR.Orders_Awaiting_Receipt.</param>
public sealed record ListPurchaseOrdersQuery(PageRequest Page, PurchaseOrderStatus? Status, string? Number, string? Search = null, bool AwaitingReceipt = false)
    : IQuery<PagedResult<PurchaseOrderDto>>;

[RequirePermission(PurchasePermissions.OrderRead)]
public sealed record GetPurchaseOrderQuery(Guid Id) : IQuery<PurchaseOrderDetailDto>;

[RequirePermission(PurchasePermissions.OrderManage)]
public sealed record CreatePurchaseOrderCommand(string Number, Guid SupplierId, Guid PurchaseRequestId, string CurrencyCode, Guid? ContractDocumentId,
    IReadOnlyList<PurchaseOrderLineInput> Lines) : ICommand<PurchaseOrderDetailDto>;

[RequirePermission(PurchasePermissions.OrderManage)]
public sealed record UpdatePurchaseOrderCommand(Guid Id, byte[] RowVersion, Guid? ContractDocumentId, IReadOnlyList<PurchaseOrderLineInput> Lines)
    : ICommand<PurchaseOrderDetailDto>;

/// <summary>FR-PUR-004: thay đổi sau duyệt = phiên bản mới cùng số (nháp), duyệt lại.</summary>
[RequirePermission(PurchasePermissions.OrderManage)]
public sealed record RevisePurchaseOrderCommand(Guid Id) : ICommand<PurchaseOrderDetailDto>;

/// <summary>API-PUR-05: giữ ngân sách theo khoản mục rồi trình SYS (409 khi vượt khả dụng).</summary>
[RequirePermission(PurchasePermissions.OrderSubmit)]
public sealed record SubmitPurchaseOrderCommand(Guid Id) : ICommand<WorkflowInstanceDto>;

[RequirePermission(PurchasePermissions.OrderManage)]
public sealed record CancelPurchaseOrderCommand(Guid Id, byte[] RowVersion) : ICommand<PurchaseOrderDetailDto>;

/// <summary>Đóng đơn mua (không nhận tiếp): giải phóng cam kết chưa chuyển sang hóa đơn.</summary>
[RequirePermission(PurchasePermissions.OrderManage)]
public sealed record ClosePurchaseOrderCommand(Guid Id, byte[] RowVersion) : ICommand<PurchaseOrderDetailDto>;

[RequirePermission(PurchasePermissions.OrderRead)]
public sealed record ListGoodsReceiptsQuery(Guid PurchaseOrderId) : IQuery<IReadOnlyList<GoodsReceiptDetailDto>>;

/// <summary>API-PUR-08: nhận hàng theo dòng đơn mua (nhận một phần không đóng đơn – UAT-069).</summary>
[RequirePermission(PurchasePermissions.ReceiptManage)]
public sealed record PostGoodsReceiptCommand(Guid PurchaseOrderId, DateTimeOffset ReceivedAt, IReadOnlyList<GoodsReceiptLineInput> Lines,
    Guid? WarehouseId = null) : ICommand<GoodsReceiptDetailDto>;

[RequirePermission(PurchasePermissions.ReceiptManage)]
public sealed record CancelGoodsReceiptCommand(Guid Id, byte[] RowVersion) : ICommand<GoodsReceiptDetailDto>;

[RequirePermission(PurchasePermissions.OrderRead)]
public sealed record ListServiceAcceptancesQuery(Guid PurchaseOrderId) : IQuery<IReadOnlyList<ServiceAcceptanceDto>>;

/// <summary>FR-PUR-005: nghiệm thu dịch vụ theo kết quả, kèm tài liệu bằng chứng.</summary>
[RequirePermission(PurchasePermissions.ReceiptManage)]
public sealed record AcceptServiceCommand(Guid PurchaseOrderLineId, decimal AcceptedAmount, Guid DocumentId) : ICommand<ServiceAcceptanceDto>;

[RequirePermission(PurchasePermissions.ReceiptManage)]
public sealed record CancelServiceAcceptanceCommand(Guid Id, byte[] RowVersion) : ICommand<ServiceAcceptanceDto>;

internal sealed class OrderLinesValidator : AbstractValidator<IReadOnlyList<PurchaseOrderLineInput>>
{
    public OrderLinesValidator()
    {
        RuleFor(x => x).NotEmpty().WithMessage(_ => Texts.T("Đơn mua cần ít nhất một dòng."));
        RuleForEach(x => x).ChildRules(l =>
        {
            l.RuleFor(x => x.Description).RequiredText(500);
            l.RuleFor(x => x.Quantity).GreaterThanOrEqualTo(0);
            l.RuleFor(x => x.UnitPrice).GreaterThanOrEqualTo(0);
            l.RuleFor(x => x.BudgetLineId).RequiredId().WithMessage(_ => Texts.T("Mỗi dòng đơn mua phải có khoản mục ngân sách (giữ cam kết – FR-FIN-002)."));
        });
        RuleFor(x => x).Must(l => l.Select(x => x.Description?.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Count() == l.Count)
            .WithMessage(_ => Texts.T("Mô tả dòng trùng: mô tả là khóa của dòng qua các phiên bản."));
    }
}

internal sealed class CreatePurchaseOrderValidator : AbstractValidator<CreatePurchaseOrderCommand>
{
    public CreatePurchaseOrderValidator()
    {
        RuleFor(x => x.Number).RequiredText(50);
        RuleFor(x => x.PurchaseRequestId).RequiredId();
        RuleFor(x => x.Lines).SetValidator(new OrderLinesValidator());
    }
}

internal sealed class UpdatePurchaseOrderValidator : AbstractValidator<UpdatePurchaseOrderCommand>
{
    public UpdatePurchaseOrderValidator() => RuleFor(x => x.Lines).SetValidator(new OrderLinesValidator());
}

internal sealed class PostGoodsReceiptValidator : AbstractValidator<PostGoodsReceiptCommand>
{
    public PostGoodsReceiptValidator()
    {
        RuleFor(x => x.Lines).Cascade(CascadeMode.Stop).NotEmpty()
            .Must(l => l.Select(x => x.PurchaseOrderLineId).Distinct().Count() == l.Count).WithMessage(_ => Texts.T("Dòng đơn mua lặp lại."));
        // C8: mỗi đơn vị thiết bị một hồ sơ – số lượng nhận đạt của dòng thiết bị phải là số nguyên.
        RuleForEach(x => x.Lines).Must(l => l.EquipmentTypeId is null || l.AcceptedQuantity == decimal.Truncate(l.AcceptedQuantity))
            .WithMessage(_ => Texts.T("Dòng thiết bị: số lượng nhận đạt phải là số nguyên."));
    }
}

internal sealed class PurchaseOrderHandlers(
    IPurchaseDbContext db,
    ICurrentUser currentUser,
    PurAccess access,
    OrderBook book,
    IDocumentsModuleApi documents,
    IWorkflowModuleApi workflow,
    IInventoryModuleApi inventory,
    Ems.Modules.Asset.Contracts.IAssetModuleApi assets,
    ILogger<PurchaseOrderHandlers> logger) :
    IQueryHandler<ListPurchaseOrdersQuery, PagedResult<PurchaseOrderDto>>,
    IQueryHandler<GetPurchaseOrderQuery, PurchaseOrderDetailDto>,
    ICommandHandler<CreatePurchaseOrderCommand, PurchaseOrderDetailDto>,
    ICommandHandler<UpdatePurchaseOrderCommand, PurchaseOrderDetailDto>,
    ICommandHandler<RevisePurchaseOrderCommand, PurchaseOrderDetailDto>,
    ICommandHandler<SubmitPurchaseOrderCommand, WorkflowInstanceDto>,
    ICommandHandler<CancelPurchaseOrderCommand, PurchaseOrderDetailDto>,
    ICommandHandler<ClosePurchaseOrderCommand, PurchaseOrderDetailDto>,
    IQueryHandler<ListGoodsReceiptsQuery, IReadOnlyList<GoodsReceiptDetailDto>>,
    ICommandHandler<PostGoodsReceiptCommand, GoodsReceiptDetailDto>,
    ICommandHandler<CancelGoodsReceiptCommand, GoodsReceiptDetailDto>,
    IQueryHandler<ListServiceAcceptancesQuery, IReadOnlyList<ServiceAcceptanceDto>>,
    ICommandHandler<AcceptServiceCommand, ServiceAcceptanceDto>,
    ICommandHandler<CancelServiceAcceptanceCommand, ServiceAcceptanceDto>
{
    private static readonly SortMap<PurchaseOrder> Sort = new SortMap<PurchaseOrder>().Add("number", o => o.Number)
        .Add("createdAt", o => o.CreatedAt).Default("-createdAt");

    public async Task<Result<PagedResult<PurchaseOrderDto>>> Handle(ListPurchaseOrdersQuery query, CancellationToken cancellationToken)
    {
        var scope = await access.ScopeAsync(PurchasePermissions.OrderRead, cancellationToken);
        var departments = scope?.Departments.ToList();
        var me = currentUser.UserId;
        var number = query.Number?.Trim();
        return await db.PurchaseOrders.AsNoTracking()
            .WhereIf(query.AwaitingReceipt, o => o.Status == PurchaseOrderStatus.Approved || o.Status == PurchaseOrderStatus.Partially_Received)
            .WhereIf(!string.IsNullOrWhiteSpace(query.Search), o => o.Number.Contains(query.Search!.Trim())
                || db.Suppliers.Any(s => s.Id == o.SupplierId
                    && db.Partners.Any(p => p.Id == s.PartnerId && (p.Code.Contains(query.Search!.Trim()) || p.Name.Contains(query.Search!.Trim())))))
            .WhereIf(scope is not null, o => o.CreatedByUserId == me
                || db.PurchaseRequests.Any(r => r.Id == o.PurchaseRequestId && departments!.Contains(r.DepartmentId)))
            .WhereIf(query.Status is not null, o => o.Status == query.Status)
            .WhereIf(!string.IsNullOrEmpty(number), o => o.Number == number)
            .ToPageAsync(query.Page, Sort, PurchaseOrderMappings.Projection, cancellationToken);
    }

    public async Task<Result<PurchaseOrderDetailDto>> Handle(GetPurchaseOrderQuery query, CancellationToken cancellationToken)
    {
        var order = await db.PurchaseOrders.AsNoTracking().FirstOrDefaultAsync(o => o.Id == query.Id, cancellationToken);
        if (order is null || !await access.CanAccessOrderAsync(db, PurchasePermissions.OrderRead, order, cancellationToken))
            return CommonErrors.NotFound(nameof(PurchaseOrder));
        return await DetailAsync(order, cancellationToken);
    }

    public async Task<Result<PurchaseOrderDetailDto>> Handle(CreatePurchaseOrderCommand command, CancellationToken cancellationToken)
    {
        var request = await db.PurchaseRequests.AsNoTracking().FirstOrDefaultAsync(r => r.Id == command.PurchaseRequestId, cancellationToken);
        if (request is null || !await access.CanAccessRequestAsync(PurchasePermissions.OrderManage, request, cancellationToken))
            return CommonErrors.NotFound(nameof(PurchaseRequest));
        if (request.Status != PurchaseRequestStatus.Approved) return PurchaseErrors.RequestNotApproved; // UAT-066
        var supplier = await db.Suppliers.AsNoTracking().FirstOrDefaultAsync(s => s.Id == command.SupplierId, cancellationToken);
        if (supplier is null) return CommonErrors.NotFound(nameof(Supplier));
        if (!supplier.IsActive) return PurchaseErrors.SupplierInactive;
        var currency = Currency.Code(command.CurrencyCode);
        if (!await db.SupplierQuotations.AnyAsync(q => q.PurchaseRequestId == request.Id && q.SupplierId == supplier.Id && q.CurrencyCode == currency
                && q.Status == SupplierQuotationStatus.Selected, cancellationToken))
            return PurchaseErrors.QuotationNotSelected; // FR-PUR-003
        var document = await CheckDocumentAsync(command.ContractDocumentId, cancellationToken);
        if (document.IsFailure) return document.Error;
        var number = command.Number.Trim();
        if (await db.PurchaseOrders.AnyAsync(o => o.Number == number, cancellationToken)) return CommonErrors.DuplicateCode(nameof(PurchaseOrder), number);
        var items = await CheckItemsAsync(command.Lines, cancellationToken);
        if (items.IsFailure) return items.Error;

        var order = PurchaseOrder.Create(currentUser.CompanyId, number, 1, supplier.Id, request.Id, currency, command.ContractDocumentId);
        db.PurchaseOrders.Add(order);
        foreach (var line in command.Lines)
            db.PurchaseOrderLines.Add(PurchaseOrderLine.Create(currentUser.CompanyId, order.Id, line.Description.Trim(), line.Quantity, line.UnitPrice,
                line.BudgetLineId, line.ItemId));
        await db.SaveChangesAsync(cancellationToken);
        return await DetailAsync(order, cancellationToken);
    }

    public async Task<Result<PurchaseOrderDetailDto>> Handle(UpdatePurchaseOrderCommand command, CancellationToken cancellationToken)
    {
        var order = await db.PurchaseOrders.FirstOrDefaultAsync(o => o.Id == command.Id, cancellationToken);
        if (order is null || !await access.CanAccessOrderAsync(db, PurchasePermissions.OrderManage, order, cancellationToken))
            return CommonErrors.NotFound(nameof(PurchaseOrder));
        var version = db.CheckAndTrackVersion(order, command.RowVersion);
        if (version.IsFailure) return version.Error;
        if (!order.IsDraft) return PurchaseErrors.OrderNotDraft;
        var document = await CheckDocumentAsync(command.ContractDocumentId, cancellationToken);
        if (document.IsFailure) return document.Error;
        var items = await CheckItemsAsync(command.Lines, cancellationToken);
        if (items.IsFailure) return items.Error;

        order.Update(command.ContractDocumentId);
        var lines = await book.LinesAsync(order.Id, cancellationToken);
        foreach (var input in command.Lines)
        {
            var line = lines.FirstOrDefault(l => string.Equals(l.Description, input.Description.Trim(), StringComparison.OrdinalIgnoreCase));
            if (line is not null) line.Set(input.Quantity, input.UnitPrice, input.BudgetLineId, input.ItemId);
            else db.PurchaseOrderLines.Add(PurchaseOrderLine.Create(currentUser.CompanyId, order.Id, input.Description.Trim(), input.Quantity,
                input.UnitPrice, input.BudgetLineId, input.ItemId));
        }
        db.LockForUpdate(order); // đổi dòng cũng đổi phiên bản hồ sơ trình duyệt
        await db.SaveChangesAsync(cancellationToken);
        return await DetailAsync(order, cancellationToken);
    }

    public async Task<Result<PurchaseOrderDetailDto>> Handle(RevisePurchaseOrderCommand command, CancellationToken cancellationToken)
    {
        var current = await db.PurchaseOrders.AsNoTracking().FirstOrDefaultAsync(o => o.Id == command.Id, cancellationToken);
        if (current is null || !await access.CanAccessOrderAsync(db, PurchasePermissions.OrderManage, current, cancellationToken))
            return CommonErrors.NotFound(nameof(PurchaseOrder));
        if (!current.IsOpenForReceipt) return PurchaseErrors.OrderNotOpen;
        if (await db.PurchaseOrders.AnyAsync(o => o.Number == current.Number && o.Status == PurchaseOrderStatus.Draft, cancellationToken))
            return PurchaseErrors.RevisionOpen;

        var next = await db.PurchaseOrders.Where(o => o.Number == current.Number).MaxAsync(o => o.VersionNumber, cancellationToken) + 1;
        var revision = PurchaseOrder.Create(currentUser.CompanyId, current.Number, next, current.SupplierId, current.PurchaseRequestId, current.CurrencyCode,
            current.ContractDocumentId);
        db.PurchaseOrders.Add(revision);
        foreach (var line in await db.PurchaseOrderLines.AsNoTracking().Where(l => l.PurchaseOrderId == current.Id).ToListAsync(cancellationToken))
            db.PurchaseOrderLines.Add(PurchaseOrderLine.Create(currentUser.CompanyId, revision.Id, line.Description, line.Quantity, line.UnitPrice,
                line.BudgetLineId!.Value, line.ItemId));
        await db.SaveChangesAsync(cancellationToken);
        return await DetailAsync(revision, cancellationToken);
    }

    public async Task<Result<WorkflowInstanceDto>> Handle(SubmitPurchaseOrderCommand command, CancellationToken cancellationToken)
    {
        var order = await db.PurchaseOrders.AsNoTracking().FirstOrDefaultAsync(o => o.Id == command.Id, cancellationToken);
        if (order is null || !await access.CanAccessOrderAsync(db, PurchasePermissions.OrderSubmit, order, cancellationToken))
            return CommonErrors.NotFound(nameof(PurchaseOrder));
        var ready = await OrderWorkflow.CheckReadyAsync(db, book, order, cancellationToken);
        if (ready.IsFailure) return ready.Error;

        // Giữ ngân sách ở FIN trước (409 nếu vượt), rồi trình SYS; SYS lỗi → đưa cam kết về phiên bản đang hiệu lực (bù trừ).
        var committed = await book.CommitAsync(order, cancellationToken);
        if (committed.IsFailure) return committed.Error;
        Result<WorkflowInstanceDto> submitted;
        try
        {
            submitted = await workflow.SubmitAsync(OrderWorkflow.Type, order.Id, cancellationToken);
        }
        catch
        {
            await book.ResyncAsync(order.Number, CancellationToken.None); // SYS lỗi bất kỳ: không giữ cam kết cho bản nháp
            throw;
        }
        if (submitted.IsFailure) await book.ResyncAsync(order.Number, cancellationToken);
        return submitted;
    }

    public async Task<Result<PurchaseOrderDetailDto>> Handle(CancelPurchaseOrderCommand command, CancellationToken cancellationToken)
    {
        var order = await db.PurchaseOrders.FirstOrDefaultAsync(o => o.Id == command.Id, cancellationToken);
        if (order is null || !await access.CanAccessOrderAsync(db, PurchasePermissions.OrderManage, order, cancellationToken))
            return CommonErrors.NotFound(nameof(PurchaseOrder));
        var version = db.CheckAndTrackVersion(order, command.RowVersion);
        if (version.IsFailure) return version.Error;
        if (await RevisionOpenAsync(order, cancellationToken)) return PurchaseErrors.RevisionOpen; // bản nháp điều chỉnh sẽ hồi sinh đơn đã hủy
        order.Cancel(await book.HasActivityAsync(order.Id, cancellationToken));
        await db.SaveChangesAsync(cancellationToken);
        var resync = await book.ResyncAsync(order.Number, cancellationToken);
        if (resync.IsFailure) return resync.Error;
        return await DetailAsync(order, cancellationToken);
    }

    public async Task<Result<PurchaseOrderDetailDto>> Handle(ClosePurchaseOrderCommand command, CancellationToken cancellationToken)
    {
        var order = await db.PurchaseOrders.FirstOrDefaultAsync(o => o.Id == command.Id, cancellationToken);
        if (order is null || !await access.CanAccessOrderAsync(db, PurchasePermissions.OrderManage, order, cancellationToken))
            return CommonErrors.NotFound(nameof(PurchaseOrder));
        var version = db.CheckAndTrackVersion(order, command.RowVersion);
        if (version.IsFailure) return version.Error;
        if (await RevisionOpenAsync(order, cancellationToken)) return PurchaseErrors.RevisionOpen; // hủy bản nháp điều chỉnh trước khi đóng
        order.Close();
        await db.SaveChangesAsync(cancellationToken);
        var resync = await book.ResyncAsync(order.Number, cancellationToken); // không còn phiên bản hiệu lực → giải phóng cam kết còn lại
        if (resync.IsFailure) return resync.Error;
        return await DetailAsync(order, cancellationToken);
    }

    public async Task<Result<IReadOnlyList<GoodsReceiptDetailDto>>> Handle(ListGoodsReceiptsQuery query, CancellationToken cancellationToken)
    {
        var order = await db.PurchaseOrders.AsNoTracking().FirstOrDefaultAsync(o => o.Id == query.PurchaseOrderId, cancellationToken);
        if (order is null || !await access.CanAccessOrderAsync(db, PurchasePermissions.OrderRead, order, cancellationToken))
            return CommonErrors.NotFound(nameof(PurchaseOrder));
        var receipts = await db.GoodsReceipts.AsNoTracking().Where(r => r.PurchaseOrderId == order.Id).OrderBy(r => r.ReceivedAt).ToListAsync(cancellationToken);
        var result = new List<GoodsReceiptDetailDto>();
        foreach (var receipt in receipts) result.Add(await ReceiptDetailAsync(receipt, cancellationToken));
        return Result.Success<IReadOnlyList<GoodsReceiptDetailDto>>(result);
    }

    public async Task<Result<GoodsReceiptDetailDto>> Handle(PostGoodsReceiptCommand command, CancellationToken cancellationToken)
    {
        var order = await db.PurchaseOrders.FirstOrDefaultAsync(o => o.Id == command.PurchaseOrderId, cancellationToken);
        if (order is null || !await access.CanAccessOrderAsync(db, PurchasePermissions.ReceiptManage, order, cancellationToken))
            return CommonErrors.NotFound(nameof(PurchaseOrder));
        if (!order.IsOpenForReceipt) return PurchaseErrors.OrderNotOpen;
        var lines = await book.LinesAsync(order.Id, cancellationToken);
        var received = await book.ReceiptsAsync(lines.Select(l => l.Id).ToList(), cancellationToken);
        foreach (var input in command.Lines)
        {
            var line = lines.FirstOrDefault(l => l.Id == input.PurchaseOrderLineId);
            if (line is null) return PurchaseErrors.LineNotInOrder;
            if (received[line.Id].AcceptedQuantity + input.AcceptedQuantity > line.Quantity) return PurchaseErrors.OverReceipt;
        }
        var equipmentTypes = command.Lines.Select(l => l.EquipmentTypeId).OfType<Guid>().Distinct().ToList();
        if (equipmentTypes.Count > 0 && (await assets.GetActiveEquipmentTypeIdsAsync(equipmentTypes, cancellationToken)).Count != equipmentTypes.Count)
            return CommonErrors.ReferenceNotFound("Equipment_Type", "equipmentTypeId");

        var receipt = GoodsReceipt.Post(currentUser.CompanyId, order.Id, command.ReceivedAt);
        db.GoodsReceipts.Add(receipt);
        var receiptLines = command.Lines.Select(input => (Input: input, Line: GoodsReceiptLine.Create(currentUser.CompanyId, receipt.Id,
            input.PurchaseOrderLineId, input.AcceptedQuantity, input.RejectedQuantity))).ToList();
        foreach (var (_, line) in receiptLines) db.GoodsReceiptLines.Add(line);
        var after = received.ToDictionary(r => r.Key, r => command.Lines.FirstOrDefault(i => i.PurchaseOrderLineId == r.Key) is { } i
            ? r.Value with { AcceptedQuantity = r.Value.AcceptedQuantity + i.AcceptedQuantity, RejectedQuantity = r.Value.RejectedQuantity + i.RejectedQuantity }
            : r.Value);
        order.ApplyProgress(OrderBook.Progress(lines, l => after[l.Id])); // nhận một phần → Partially_Received (SQ04)
        db.LockForUpdate(order); // hai phiếu nhận đồng thời không cùng vượt số lượng còn lại
        // C8: dòng thiết bị nhận đạt → sự kiện cùng giao dịch, AST tạo hồ sơ thiết bị nháp liên kết dòng phiếu nhận (không gọi AST trong giao dịch).
        receipt.RaiseEquipmentReceived(receiptLines.Where(r => r.Input.EquipmentTypeId is not null && r.Input.AcceptedQuantity > 0).Select(r =>
        {
            var orderLine = lines.First(l => l.Id == r.Input.PurchaseOrderLineId);
            var quantity = (int)r.Input.AcceptedQuantity;
            return new GoodsReceiptEquipmentLine(r.Line.Id, r.Input.EquipmentTypeId!.Value, orderLine.ItemId, orderLine.Description, quantity,
                quantity == 1 && !string.IsNullOrWhiteSpace(r.Input.LotNumber) ? r.Input.LotNumber.Trim() : null);
        }).ToList());

        // Hàng nhận đạt có vật tư → phiếu nhập kho INV ghi sổ trước (chốt 2026-11-12); ghi PUR lỗi thì đảo phiếu nhập (bù trừ).
        var stock = receiptLines.Where(r => r.Input.AcceptedQuantity > 0 && lines.First(l => l.Id == r.Input.PurchaseOrderLineId).ItemId is not null)
            .Select(r =>
            {
                var orderLine = lines.First(l => l.Id == r.Input.PurchaseOrderLineId);
                return new PurchaseReceiptStockLine(r.Line.Id, orderLine.ItemId!.Value, r.Input.AcceptedQuantity, orderLine.UnitPrice, r.Input.LotNumber,
                    r.Input.ExpiryDate);
            }).ToList();
        if (stock.Count > 0)
        {
            if (command.WarehouseId is not { } warehouseId) return PurchaseErrors.WarehouseRequired;
            var posted = await inventory.PostPurchaseReceiptAsync(new PurchaseReceiptPosting(Guid.NewGuid(), warehouseId, $"NK-{receipt.Id:N}",
                command.ReceivedAt, stock), cancellationToken);
            if (posted.IsFailure) return posted.Error;
            receipt.LinkStockMovement(posted.Value);
            try
            {
                await db.SaveChangesAsync(cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                var reversed = await inventory.ReversePurchaseReceiptAsync(posted.Value, CancellationToken.None);
                if (reversed.IsFailure)
                    logger.LogError("Không đảo được phiếu nhập kho {MovementId} sau khi ghi phiếu nhận lỗi: {Code}", posted.Value, reversed.Error.Code);
                throw;
            }
            return await ReceiptDetailAsync(receipt, cancellationToken);
        }

        await db.SaveChangesAsync(cancellationToken);
        return await ReceiptDetailAsync(receipt, cancellationToken);
    }

    public async Task<Result<GoodsReceiptDetailDto>> Handle(CancelGoodsReceiptCommand command, CancellationToken cancellationToken)
    {
        var receipt = await db.GoodsReceipts.FirstOrDefaultAsync(r => r.Id == command.Id, cancellationToken);
        if (receipt is null) return CommonErrors.NotFound(nameof(GoodsReceipt));
        var order = await db.PurchaseOrders.FirstAsync(o => o.Id == receipt.PurchaseOrderId, cancellationToken);
        if (!await access.CanAccessOrderAsync(db, PurchasePermissions.ReceiptManage, order, cancellationToken)) return CommonErrors.NotFound(nameof(GoodsReceipt));
        var version = db.CheckAndTrackVersion(receipt, command.RowVersion);
        if (version.IsFailure) return version.Error;
        if (!order.IsOpenForReceipt) return PurchaseErrors.OrderNotOpen;

        var lines = await book.LinesAsync(order.Id, cancellationToken);
        var own = await db.GoodsReceiptLines.Where(l => l.GoodsReceiptId == receipt.Id).ToListAsync(cancellationToken);
        var removed = own.Sum(l => Math.Round(l.AcceptedQuantity * lines.First(x => x.Id == l.PurchaseOrderLineId).UnitPrice, 4, MidpointRounding.AwayFromZero));
        var check = await CheckNotInvoicedAsync(order.Id, removed, cancellationToken);
        if (check.IsFailure) return check.Error;
        if (receipt.StockMovementId is { } movementId)
        {
            // Đảo phiếu nhập kho trước: hàng đã xuất/giữ chỗ → 409, phiếu nhận giữ nguyên. Đảo lặp lại an toàn nếu ghi PUR lỗi.
            var reversed = await inventory.ReversePurchaseReceiptAsync(movementId, cancellationToken);
            if (reversed.IsFailure) return reversed.Error;
        }

        receipt.Cancel();
        var received = await book.ReceiptsAsync(lines.Select(l => l.Id).ToList(), cancellationToken);
        order.ApplyProgress(OrderBook.Progress(lines, l => received[l.Id] with
        {
            AcceptedQuantity = received[l.Id].AcceptedQuantity - own.Where(x => x.PurchaseOrderLineId == l.Id).Sum(x => x.AcceptedQuantity),
        }));
        db.LockForUpdate(order);
        await db.SaveChangesAsync(cancellationToken);
        return await ReceiptDetailAsync(receipt, cancellationToken);
    }

    public async Task<Result<IReadOnlyList<ServiceAcceptanceDto>>> Handle(ListServiceAcceptancesQuery query, CancellationToken cancellationToken)
    {
        var order = await db.PurchaseOrders.AsNoTracking().FirstOrDefaultAsync(o => o.Id == query.PurchaseOrderId, cancellationToken);
        if (order is null || !await access.CanAccessOrderAsync(db, PurchasePermissions.OrderRead, order, cancellationToken))
            return CommonErrors.NotFound(nameof(PurchaseOrder));
        var lineIds = db.PurchaseOrderLines.Where(l => l.PurchaseOrderId == order.Id).Select(l => l.Id);
        var items = await db.ServiceAcceptances.AsNoTracking().Where(a => lineIds.Contains(a.PurchaseOrderLineId)).OrderBy(a => a.CreatedAt)
            .Select(ServiceAcceptanceMappings.Projection).ToListAsync(cancellationToken);
        return Result.Success<IReadOnlyList<ServiceAcceptanceDto>>(items);
    }

    public async Task<Result<ServiceAcceptanceDto>> Handle(AcceptServiceCommand command, CancellationToken cancellationToken)
    {
        var line = await db.PurchaseOrderLines.AsNoTracking().FirstOrDefaultAsync(l => l.Id == command.PurchaseOrderLineId, cancellationToken);
        if (line is null) return CommonErrors.NotFound(nameof(PurchaseOrderLine));
        var order = await db.PurchaseOrders.FirstAsync(o => o.Id == line.PurchaseOrderId, cancellationToken);
        if (!await access.CanAccessOrderAsync(db, PurchasePermissions.ReceiptManage, order, cancellationToken)) return CommonErrors.NotFound(nameof(PurchaseOrderLine));
        if (!order.IsOpenForReceipt) return PurchaseErrors.OrderNotOpen;
        if (!await documents.DocumentExistsAsync(command.DocumentId, cancellationToken)) return CommonErrors.NotFound("Document");
        var lines = await book.LinesAsync(order.Id, cancellationToken);
        var received = await book.ReceiptsAsync(lines.Select(l => l.Id).ToList(), cancellationToken);
        if (received[line.Id].ServiceAmount + command.AcceptedAmount > line.Value) return PurchaseErrors.OverReceipt;

        var acceptance = ServiceAcceptance.Accept(currentUser.CompanyId, line.Id, command.AcceptedAmount, command.DocumentId);
        db.ServiceAcceptances.Add(acceptance);
        order.ApplyProgress(OrderBook.Progress(lines, l => l.Id == line.Id
            ? received[l.Id] with { ServiceAmount = received[l.Id].ServiceAmount + command.AcceptedAmount } : received[l.Id]));
        db.LockForUpdate(order);
        await db.SaveChangesAsync(cancellationToken);
        return acceptance.ToDto();
    }

    public async Task<Result<ServiceAcceptanceDto>> Handle(CancelServiceAcceptanceCommand command, CancellationToken cancellationToken)
    {
        var acceptance = await db.ServiceAcceptances.FirstOrDefaultAsync(a => a.Id == command.Id, cancellationToken);
        if (acceptance is null) return CommonErrors.NotFound(nameof(ServiceAcceptance));
        var line = await db.PurchaseOrderLines.AsNoTracking().FirstAsync(l => l.Id == acceptance.PurchaseOrderLineId, cancellationToken);
        var order = await db.PurchaseOrders.FirstAsync(o => o.Id == line.PurchaseOrderId, cancellationToken);
        if (!await access.CanAccessOrderAsync(db, PurchasePermissions.ReceiptManage, order, cancellationToken)) return CommonErrors.NotFound(nameof(ServiceAcceptance));
        var version = db.CheckAndTrackVersion(acceptance, command.RowVersion);
        if (version.IsFailure) return version.Error;
        if (!order.IsOpenForReceipt) return PurchaseErrors.OrderNotOpen;
        var check = await CheckNotInvoicedAsync(order.Id, acceptance.AcceptedAmount, cancellationToken);
        if (check.IsFailure) return check.Error;

        acceptance.Cancel();
        var lines = await book.LinesAsync(order.Id, cancellationToken);
        var received = await book.ReceiptsAsync(lines.Select(l => l.Id).ToList(), cancellationToken);
        order.ApplyProgress(OrderBook.Progress(lines, l => l.Id == line.Id
            ? received[l.Id] with { ServiceAmount = received[l.Id].ServiceAmount - acceptance.AcceptedAmount } : received[l.Id]));
        db.LockForUpdate(order);
        await db.SaveChangesAsync(cancellationToken);
        return acceptance.ToDto();
    }

    /// <summary>Hủy phiếu nhận/nghiệm thu không được làm giá trị đã nhận thấp hơn giá trị hóa đơn đã đối chiếu (BR-PUR-01).</summary>
    private async Task<Result> CheckNotInvoicedAsync(Guid orderId, decimal removed, CancellationToken cancellationToken) =>
        await book.ReceivedAmountAsync(orderId, cancellationToken) - removed < await book.InvoicedAsync(orderId, null, cancellationToken)
            ? PurchaseErrors.ReceiptInvoiced
            : Result.Success();

    /// <summary>Đơn mua (phiên bản hiệu lực) đang có bản điều chỉnh nháp khác.</summary>
    private Task<bool> RevisionOpenAsync(PurchaseOrder order, CancellationToken cancellationToken) =>
        db.PurchaseOrders.AnyAsync(o => o.Number == order.Number && o.Id != order.Id && o.Status == PurchaseOrderStatus.Draft, cancellationToken);

    /// <summary>Vật tư của dòng đơn mua tồn tại và đang dùng ở INV.</summary>
    private async Task<Result> CheckItemsAsync(IReadOnlyList<PurchaseOrderLineInput> lines, CancellationToken cancellationToken)
    {
        var ids = lines.Where(l => l.ItemId is not null).Select(l => l.ItemId!.Value).Distinct().ToList();
        if (ids.Count == 0) return Result.Success();
        var items = await inventory.GetItemsAsync(ids, cancellationToken);
        return ids.All(id => items.TryGetValue(id, out var item) && item.IsActive) ? Result.Success() : PurchaseErrors.ItemNotUsable;
    }

    private async Task<Result> CheckDocumentAsync(Guid? documentId, CancellationToken cancellationToken) =>
        documentId is { } id && !await documents.DocumentExistsAsync(id, cancellationToken) ? CommonErrors.NotFound("Document") : Result.Success();

    private async Task<GoodsReceiptDetailDto> ReceiptDetailAsync(GoodsReceipt receipt, CancellationToken cancellationToken) =>
        new(receipt.ToDto(), await db.GoodsReceiptLines.AsNoTracking().Where(l => l.GoodsReceiptId == receipt.Id)
            .Select(GoodsReceiptLineMappings.Projection).ToListAsync(cancellationToken));

    private async Task<PurchaseOrderDetailDto> DetailAsync(PurchaseOrder order, CancellationToken cancellationToken) =>
        await OrderDetails.BuildAsync(db, book, order, cancellationToken);
}

internal static class OrderDetails
{
    public static async Task<PurchaseOrderDetailDto> BuildAsync(IPurchaseDbContext db, OrderBook book, PurchaseOrder order, CancellationToken cancellationToken)
    {
        var lines = await db.PurchaseOrderLines.AsNoTracking().Where(l => l.PurchaseOrderId == order.Id).OrderBy(l => l.CreatedAt).ToListAsync(cancellationToken);
        var received = await book.ReceiptsAsync(lines.Select(l => l.Id).ToList(), cancellationToken);
        var rows = lines.Select(l => new PurchaseOrderLineStatusDto(l.ToDto(), l.Value, received[l.Id].AcceptedQuantity, received[l.Id].RejectedQuantity,
            received[l.Id].ServiceAmount, l.IsComplete(received[l.Id].AcceptedQuantity, received[l.Id].ServiceAmount))).ToList();
        return new PurchaseOrderDetailDto(order.ToDto(), rows, lines.Sum(l => l.Value), lines.Sum(l => OrderBook.ReceivedValue(l, received[l.Id])),
            await book.InvoicedAsync(order.Id, null, cancellationToken));
    }
}

/// <summary>
/// Đơn mua là hồ sơ nguồn quy trình duyệt (Resource_Type = "Purchase_Order"). Duyệt bản gốc → Approved; duyệt bản điều chỉnh → bản trước Superseded,
/// phiếu nhận, nghiệm thu, hóa đơn chuyển sang bản mới (dòng theo mô tả). Từ chối/trả lại: giữ nháp, cam kết ở FIN về phiên bản đang hiệu lực.
/// </summary>
internal sealed class OrderWorkflow(IPurchaseDbContext db, OrderBook book, ILogger<OrderWorkflow> logger) : IWorkflowResourceProvider, IWorkflowOutcomeHandler
{
    public const string Type = "Purchase_Order";

    public string ResourceType => Type;

    public static string VersionOf(PurchaseOrder o) => o.WorkflowVersion();

    /// <summary>Nháp có dòng; bản điều chỉnh không bỏ dòng/giảm dưới phần đã nhận, nghiệm thu (FR-PUR-004 "duyệt lại phần ảnh hưởng").</summary>
    public static async Task<Result> CheckReadyAsync(IPurchaseDbContext db, OrderBook book, PurchaseOrder order, CancellationToken cancellationToken)
    {
        if (!order.IsDraft) return PurchaseErrors.OrderNotDraft;
        var lines = await book.LinesAsync(order.Id, cancellationToken);
        if (!lines.Any(l => l.Quantity > 0)) return PurchaseErrors.OrderEmpty;
        if (order.IsRevision && await book.ActiveAsync(order.Number, cancellationToken) is null) return PurchaseErrors.OrderNotOpen; // bản gốc đã đóng/hủy
        if (order.IsRevision && await book.ActiveAsync(order.Number, cancellationToken) is { } active)
        {
            var oldLines = await book.LinesAsync(active.Id, cancellationToken);
            var received = await book.ReceiptsAsync(oldLines.Select(l => l.Id).ToList(), cancellationToken);
            foreach (var old in oldLines.Where(l => received[l.Id] != LineReceipt.None))
            {
                var next = lines.FirstOrDefault(l => string.Equals(l.Description, old.Description, StringComparison.OrdinalIgnoreCase));
                if (next is null || next.Quantity < received[old.Id].AcceptedQuantity || next.Value < received[old.Id].ServiceAmount)
                    return PurchaseErrors.RevisionBelowReceived;
            }
        }
        return Result.Success();
    }

    public async Task<Result<WorkflowResourceSnapshot>> GetSnapshotAsync(Guid resourceId, CancellationToken cancellationToken = default)
    {
        var order = await db.PurchaseOrders.AsNoTracking().FirstOrDefaultAsync(o => o.Id == resourceId, cancellationToken);
        if (order is null) return CommonErrors.NotFound(nameof(PurchaseOrder));
        var ready = await CheckReadyAsync(db, book, order, cancellationToken);
        if (ready.IsFailure) return ready.Error;
        var total = (await book.LinesAsync(order.Id, cancellationToken)).Sum(l => l.Value);
        return new WorkflowResourceSnapshot(VersionOf(order), order.CreatedByUserId, total);
    }

    public async Task ApplyAsync(WorkflowCompletion completion, CancellationToken cancellationToken = default)
    {
        var order = await db.PurchaseOrders.FirstOrDefaultAsync(o => o.Id == completion.ResourceId, cancellationToken);
        if (order is null || !order.IsDraft) return;
        if (completion.Outcome != WorkflowOutcome.Approved || VersionOf(order) != completion.ResourceVersion)
        {
            if (completion.Outcome == WorkflowOutcome.Approved)
                logger.LogWarning("Đơn mua {OrderId} đã đổi sau khi trình (quy trình {InstanceId}).", order.Id, completion.InstanceId);
            var resync = await book.ResyncAsync(order.Number, cancellationToken); // cam kết về phiên bản đang hiệu lực
            if (resync.IsFailure) logger.LogWarning("Không đưa được cam kết đơn mua {Number} về bản hiệu lực: {Code}.", order.Number, resync.Error.Code);
            return;
        }

        var lines = await book.LinesAsync(order.Id, cancellationToken);
        var receiptOf = new Dictionary<Guid, LineReceipt>();
        if (order.IsRevision && await book.ActiveAsync(order.Number, cancellationToken) is { } previous)
        {
            var oldLines = await book.LinesAsync(previous.Id, cancellationToken);
            var received = await book.ReceiptsAsync(oldLines.Select(l => l.Id).ToList(), cancellationToken);
            var map = oldLines.ToDictionary(l => l.Id,
                l => lines.FirstOrDefault(n => string.Equals(n.Description, l.Description, StringComparison.OrdinalIgnoreCase))?.Id);
            var oldIds = oldLines.Select(l => l.Id).ToList();
            foreach (var receipt in await db.GoodsReceipts.Where(r => r.PurchaseOrderId == previous.Id).ToListAsync(cancellationToken)) receipt.MoveTo(order.Id);
            foreach (var line in await db.GoodsReceiptLines.Where(l => oldIds.Contains(l.PurchaseOrderLineId)).ToListAsync(cancellationToken))
                if (map[line.PurchaseOrderLineId] is { } target) line.MoveTo(target);
            foreach (var acceptance in await db.ServiceAcceptances.Where(a => oldIds.Contains(a.PurchaseOrderLineId)).ToListAsync(cancellationToken))
                if (map[acceptance.PurchaseOrderLineId] is { } target) acceptance.MoveTo(target);
            foreach (var invoice in await db.SupplierInvoices.Where(i => i.PurchaseOrderId == previous.Id).ToListAsync(cancellationToken)) invoice.MoveTo(order.Id);
            foreach (var old in oldLines)
                if (map[old.Id] is { } target) receiptOf[target] = received[old.Id];
            previous.Supersede();
        }
        order.Approve(OrderBook.Progress(lines, l => receiptOf.GetValueOrDefault(l.Id, LineReceipt.None)));
        await db.SaveChangesAsync(cancellationToken);
    }
}
