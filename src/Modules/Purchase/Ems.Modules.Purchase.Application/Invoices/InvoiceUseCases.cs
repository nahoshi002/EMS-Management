using System.Globalization;
using Ems.BuildingBlocks.Application.Errors;
using Ems.BuildingBlocks.Application.Imports;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Persistence;
using Ems.BuildingBlocks.Application.Security;
using Ems.BuildingBlocks.Application.Validation;
using Ems.BuildingBlocks.Application.Workflow;
using Ems.Modules.Finance.Contracts;
using Ems.Modules.Platform.Contracts;
using Ems.Modules.Purchase.Application.Orders;
using Ems.Modules.Purchase.Contracts;
using Ems.Modules.Purchase.Domain;
using Ems.SharedKernel.Results;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Ems.Modules.Purchase.Application.Invoices;

// FR-PUR-006 (đối chiếu đơn mua, nhận hàng/nghiệm thu và hóa đơn; ngoài dung sai giữ lại), BR-PUR-01, FR-PUR-008 (báo cáo, truy tới thanh toán),
// CL05 Supplier_Invoice_Match(), Purchase_Match_Three_Way(), SQ04, WF03 bước 4–5, API-PUR-06.

[RequirePermission(PurchasePermissions.InvoiceManage)]
public sealed record ListSupplierInvoicesQuery(Guid PurchaseOrderId) : IQuery<IReadOnlyList<SupplierInvoiceDto>>;

[RequirePermission(PurchasePermissions.InvoiceManage)]
public sealed record GetSupplierInvoiceQuery(Guid Id) : IQuery<SupplierInvoiceDetailDto>;

[RequirePermission(PurchasePermissions.InvoiceManage)]
public sealed record CreateSupplierInvoiceCommand(Guid PurchaseOrderId, string Number, DateOnly IssuedDate, decimal Amount, string CurrencyCode)
    : ICommand<SupplierInvoiceDetailDto>;

/// <summary>Đối chiếu 3 chiều: đạt → lập đề nghị chi nháp ở FIN (Transferred); ngoài dung sai → On_Hold. Gọi lại khi Matched = chuyển FIN lại.</summary>
[RequirePermission(PurchasePermissions.InvoiceManage)]
public sealed record MatchSupplierInvoiceCommand(Guid Id) : ICommand<SupplierInvoiceDetailDto>;

/// <summary>Trình ngoại lệ cho hóa đơn bị giữ (lý do ghi Audit_Log) qua SYS.</summary>
[RequirePermission(PurchasePermissions.InvoiceSubmit)]
public sealed record SubmitInvoiceExceptionCommand(Guid Id, string Reason) : ICommand<WorkflowInstanceDto>;

[RequirePermission(PurchasePermissions.InvoiceManage)]
public sealed record CancelSupplierInvoiceCommand(Guid Id, byte[] RowVersion) : ICommand<SupplierInvoiceDetailDto>;

/// <summary>API-PUR-06: tiến độ, cam kết, giá mua; truy từ nhu cầu ban đầu tới khoản thanh toán (FR-PUR-008, UAT-072).</summary>
[RequirePermission(PurchasePermissions.ReportRead)]
public sealed record GetPurchaseReportQuery(Guid? PurchaseRequestId, Guid? PurchaseOrderId) : IQuery<PurchaseReportDto>;

internal sealed class CreateSupplierInvoiceValidator : AbstractValidator<CreateSupplierInvoiceCommand>
{
    public CreateSupplierInvoiceValidator()
    {
        RuleFor(x => x.PurchaseOrderId).RequiredId();
        RuleFor(x => x.Number).RequiredText(100);
        RuleFor(x => x.Amount).GreaterThan(0);
    }
}

internal sealed class SubmitInvoiceExceptionValidator : AbstractValidator<SubmitInvoiceExceptionCommand>
{
    public SubmitInvoiceExceptionValidator() => RuleFor(x => x.Reason).RequiredText(1000);
}

/// <summary>
/// Chuyển hóa đơn đạt sang FIN (WF03 bước 5 – chốt 2026-11-11): chia số tiền hóa đơn theo khoản mục ngân sách theo giá trị đã nhận/nghiệm thu còn chưa
/// lập hóa đơn của từng khoản mục (phần trong dung sai vượt dồn vào khoản mục lớn nhất); FIN lập đề nghị chi nháp, chuyển cam kết đơn mua sang.
/// </summary>
internal sealed class InvoiceTransfer(IPurchaseDbContext db, OrderBook book, IFinanceModuleApi finance)
{
    public async Task<Result<IReadOnlyList<PurchasePayableDto>>> TransferAsync(SupplierInvoice invoice, CancellationToken cancellationToken)
    {
        var order = await db.PurchaseOrders.AsNoTracking().FirstAsync(o => o.Id == invoice.PurchaseOrderId, cancellationToken);
        var lines = await book.LinesAsync(order.Id, cancellationToken);
        var received = await book.ReceiptsAsync(lines.Select(l => l.Id).ToList(), cancellationToken);
        var budgetLines = lines.Select(l => l.BudgetLineId!.Value).Distinct().ToList();
        var receivedByBudget = lines.GroupBy(l => l.BudgetLineId!.Value).ToDictionary(g => g.Key, g => g.Sum(l => OrderBook.ReceivedValue(l, received[l.Id])));

        var others = await db.SupplierInvoices.AsNoTracking()
            .Where(i => i.PurchaseOrderId == order.Id && i.Id != invoice.Id
                        && (i.Status == SupplierInvoiceStatus.Transferred || i.Status == SupplierInvoiceStatus.Matched)) // Matched: có thể được FIN trả về, còn đề nghị ở dòng khác
            .Select(i => i.Id).ToListAsync(cancellationToken);
        var previous = await finance.GetPayablesAsync(others.SelectMany(i => budgetLines.Select(b => FinanceKeys.InvoiceRequestId(i, b))).ToList(),
            cancellationToken);
        // So theo mã đề nghị (suy ra từ hóa đơn + dòng ngân sách PUR) – FIN báo id dòng của phiên bản ngân sách hiện hành, có thể khác sau điều chỉnh.
        var remaining = budgetLines.ToDictionary(b => b, b =>
        {
            var keys = others.Select(i => FinanceKeys.InvoiceRequestId(i, b)).ToHashSet();
            return Math.Max(0, receivedByBudget[b] - previous.Where(p => keys.Contains(p.FinanceRequestId) && p.Status is not ("Cancelled" or "Rejected")).Sum(p => p.Amount));
        });

        var amounts = new Dictionary<Guid, decimal>();
        var left = invoice.Amount;
        foreach (var budget in budgetLines.OrderByDescending(b => receivedByBudget[b]))
        {
            var take = Math.Min(left, remaining[budget]);
            if (take > 0) amounts[budget] = take;
            left -= take;
        }
        if (left > 0)
        {
            var largest = budgetLines.OrderByDescending(b => receivedByBudget[b]).First();
            amounts[largest] = amounts.GetValueOrDefault(largest) + left;
        }

        var partner = await db.Suppliers.AsNoTracking().Where(s => s.Id == invoice.SupplierId).Select(s => s.PartnerId).FirstAsync(cancellationToken);
        var created = await finance.CreateInvoicePayablesAsync(invoice.Id, await book.RootIdAsync(order.Number, cancellationToken), partner,
            amounts.Select(a => new BudgetAmount(a.Key, a.Value)).ToList(), invoice.CurrencyCode, null, cancellationToken);
        if (created.IsFailure) return created.Error;
        invoice.MarkTransferred();
        await db.SaveChangesAsync(cancellationToken);
        return Result.Success<IReadOnlyList<PurchasePayableDto>>(created.Value.Select(Map).ToList());
    }

    public async Task<IReadOnlyList<PurchasePayableDto>> PayablesAsync(IReadOnlyCollection<Guid> invoiceIds, IReadOnlyCollection<Guid> budgetLines,
        CancellationToken cancellationToken) =>
        (await finance.GetPayablesAsync(invoiceIds.SelectMany(i => budgetLines.Select(b => FinanceKeys.InvoiceRequestId(i, b))).ToList(), cancellationToken))
        .Select(Map).ToList();

    private static PurchasePayableDto Map(InvoicePayableInfo p) => new(p.FinanceRequestId, p.BudgetLineId, p.Amount, p.Status, p.PaidAmount);
}

internal sealed class SupplierInvoiceHandlers(
    IPurchaseDbContext db,
    ICurrentUser currentUser,
    PurAccess access,
    OrderBook book,
    InvoiceTransfer transfer,
    IWorkflowModuleApi workflow,
    IPurchaseModuleApi partners,
    IOptions<PurchaseOptions> options,
    TimeProvider clock,
    ISerialNumberLock serialLock) :
    IQueryHandler<ListSupplierInvoicesQuery, IReadOnlyList<SupplierInvoiceDto>>,
    IQueryHandler<GetSupplierInvoiceQuery, SupplierInvoiceDetailDto>,
    ICommandHandler<CreateSupplierInvoiceCommand, SupplierInvoiceDetailDto>,
    ICommandHandler<MatchSupplierInvoiceCommand, SupplierInvoiceDetailDto>,
    ICommandHandler<SubmitInvoiceExceptionCommand, WorkflowInstanceDto>,
    ICommandHandler<CancelSupplierInvoiceCommand, SupplierInvoiceDetailDto>,
    IQueryHandler<GetPurchaseReportQuery, PurchaseReportDto>
{
    public async Task<Result<IReadOnlyList<SupplierInvoiceDto>>> Handle(ListSupplierInvoicesQuery query, CancellationToken cancellationToken)
    {
        var order = await db.PurchaseOrders.AsNoTracking().FirstOrDefaultAsync(o => o.Id == query.PurchaseOrderId, cancellationToken);
        if (order is null || !await access.CanAccessOrderAsync(db, PurchasePermissions.InvoiceManage, order, cancellationToken))
            return CommonErrors.NotFound(nameof(PurchaseOrder));
        var items = await db.SupplierInvoices.AsNoTracking().Where(i => i.PurchaseOrderId == order.Id).OrderBy(i => i.CreatedAt)
            .Select(SupplierInvoiceMappings.Projection).ToListAsync(cancellationToken);
        return Result.Success<IReadOnlyList<SupplierInvoiceDto>>(items);
    }

    public async Task<Result<SupplierInvoiceDetailDto>> Handle(GetSupplierInvoiceQuery query, CancellationToken cancellationToken)
    {
        var invoice = await LoadAsync(query.Id, cancellationToken);
        return invoice.IsFailure ? invoice.Error : await DetailAsync(invoice.Value, cancellationToken);
    }

    public async Task<Result<SupplierInvoiceDetailDto>> Handle(CreateSupplierInvoiceCommand command, CancellationToken cancellationToken)
    {
        var order = await db.PurchaseOrders.AsNoTracking().FirstOrDefaultAsync(o => o.Id == command.PurchaseOrderId, cancellationToken);
        if (order is null || !await access.CanAccessOrderAsync(db, PurchasePermissions.InvoiceManage, order, cancellationToken))
            return CommonErrors.NotFound(nameof(PurchaseOrder));
        if (!order.IsOpenForReceipt) return PurchaseErrors.OrderNotOpen;
        if (!string.Equals(order.CurrencyCode, Currency.Code(command.CurrencyCode), StringComparison.Ordinal)) return PurchaseErrors.InvoiceMismatch;
        var number = command.Number.Trim();
        if (await db.SupplierInvoices.AnyAsync(i => i.SupplierId == order.SupplierId && i.Number == number && i.Status != SupplierInvoiceStatus.Cancelled,
                cancellationToken))
            return PurchaseErrors.InvoiceDuplicate;

        var invoice = SupplierInvoice.Create(currentUser.CompanyId, order.SupplierId, order.Id, number, command.IssuedDate, command.Amount, command.CurrencyCode);
        db.SupplierInvoices.Add(invoice);
        await db.SaveChangesAsync(cancellationToken);
        return await DetailAsync(invoice, cancellationToken);
    }

    public async Task<Result<SupplierInvoiceDetailDto>> Handle(MatchSupplierInvoiceCommand command, CancellationToken cancellationToken)
    {
        var loaded = await LoadAsync(command.Id, cancellationToken, PurchasePermissions.InvoiceManage);
        if (loaded.IsFailure) return loaded.Error;
        var invoice = loaded.Value;
        // A6 (rà soát 2026-12-11): hóa đơn đang giữ (On_Hold) được đối chiếu lại sau khi nhận thêm hàng.
        if (invoice.Status is SupplierInvoiceStatus.Received or SupplierInvoiceStatus.On_Hold)
        {
            // A5: khóa theo đơn hàng (sp_getapplock trong giao dịch) – hai hóa đơn cùng đơn đối chiếu song song không cùng thấy phần "còn lại",
            // tổng đã lập hóa đơn không vượt giá trị đã nhận. Khóa lạc quan đơn hàng chặn thêm hủy phiếu nhận song song (412).
            await serialLock.RunExclusiveAsync(db, $"PUR:Invoice_Match:{invoice.PurchaseOrderId}", async () =>
            {
                // BR-PUR-01: hóa đơn ≤ giá trị đã nhận/nghiệm thu − đã lập hóa đơn + dung sai cấu hình; ngoài dung sai giữ để xử lý (UAT-070).
                var (received, invoiced, tolerance) = await MatchFiguresAsync(invoice, cancellationToken);
                var within = invoice.Amount <= received - invoiced + tolerance;
                var before = invoice.Status;
                invoice.ApplyMatch(within);
                db.RecordAccess("Supplier_Invoice", invoice.Id, within ? "Match" : "Match_On_Hold",
                    new { invoice.Amount, received, invoiced, tolerance, difference = invoice.Amount - (received - invoiced), from = before.ToString() });
                db.LockForUpdate(invoice);
                var order = await db.PurchaseOrders.FirstAsync(o => o.Id == invoice.PurchaseOrderId, cancellationToken);
                db.LockForUpdate(order);
                return await db.SaveChangesAsync(cancellationToken); // kết quả đối chiếu lưu trước khi gọi FIN (lỗi FIN không mất kết quả)
            }, cancellationToken);
        }
        if (invoice.Status == SupplierInvoiceStatus.Matched)
        {
            var moved = await transfer.TransferAsync(invoice, cancellationToken);
            if (moved.IsFailure) return moved.Error;
        }
        // Đã chuyển FIN: gọi lại trả kết quả hiện có (idempotent), không lập đề nghị thứ hai.
        else if (invoice.Status is not (SupplierInvoiceStatus.On_Hold or SupplierInvoiceStatus.Transferred)) return PurchaseErrors.InvoiceNotOpen;
        return await DetailAsync(invoice, cancellationToken);
    }

    public async Task<Result<WorkflowInstanceDto>> Handle(SubmitInvoiceExceptionCommand command, CancellationToken cancellationToken)
    {
        var loaded = await LoadAsync(command.Id, cancellationToken, PurchasePermissions.InvoiceSubmit);
        if (loaded.IsFailure) return loaded.Error;
        if (loaded.Value.Status != SupplierInvoiceStatus.On_Hold) return PurchaseErrors.InvoiceNotOnHold;
        // Ngoại lệ phải có lý do và người có quyền duyệt (FR-FIN-006 tinh thần, UAT-070).
        db.RecordAccess("Supplier_Invoice", loaded.Value.Id, "Exception_Requested", new { reason = command.Reason.Trim() });
        await db.SaveChangesAsync(cancellationToken);
        return await workflow.SubmitAsync(InvoiceWorkflow.Type, loaded.Value.Id, cancellationToken);
    }

    public async Task<Result<SupplierInvoiceDetailDto>> Handle(CancelSupplierInvoiceCommand command, CancellationToken cancellationToken)
    {
        var loaded = await LoadAsync(command.Id, cancellationToken, PurchasePermissions.InvoiceManage);
        if (loaded.IsFailure) return loaded.Error;
        var version = db.CheckAndTrackVersion(loaded.Value, command.RowVersion);
        if (version.IsFailure) return version.Error;
        // Hóa đơn FIN trả về (Matched) có thể còn đề nghị chi ở dòng ngân sách khác chưa bị từ chối: không hủy hóa đơn khi còn đề nghị hiệu lực.
        var order = await db.PurchaseOrders.AsNoTracking().FirstAsync(o => o.Id == loaded.Value.PurchaseOrderId, cancellationToken);
        var budgetLines = (await book.LinesAsync(order.Id, cancellationToken)).Select(l => l.BudgetLineId!.Value).Distinct().ToList();
        if ((await transfer.PayablesAsync([loaded.Value.Id], budgetLines, cancellationToken)).Any(p => p.Status is not ("Cancelled" or "Rejected")))
            return PurchaseErrors.InvoiceNotOpen;
        loaded.Value.Cancel();
        await db.SaveChangesAsync(cancellationToken);
        return await DetailAsync(loaded.Value, cancellationToken);
    }

    public async Task<Result<PurchaseReportDto>> Handle(GetPurchaseReportQuery query, CancellationToken cancellationToken)
    {
        var scope = await access.ScopeAsync(PurchasePermissions.ReportRead, cancellationToken);
        var departments = scope?.Departments.ToList();
        var me = currentUser.UserId;
        var orders = await db.PurchaseOrders.AsNoTracking()
            .Where(o => o.Status != PurchaseOrderStatus.Superseded && o.Status != PurchaseOrderStatus.Cancelled)
            .Where(o => query.PurchaseOrderId == null || o.Id == query.PurchaseOrderId)
            .Where(o => query.PurchaseRequestId == null || o.PurchaseRequestId == query.PurchaseRequestId)
            .Where(o => scope == null || o.CreatedByUserId == me
                || db.PurchaseRequests.Any(r => r.Id == o.PurchaseRequestId && departments!.Contains(r.DepartmentId)))
            .OrderBy(o => o.Number).ToListAsync(cancellationToken);
        var requestIds = orders.Select(o => o.PurchaseRequestId).OfType<Guid>().Distinct().ToList();
        var requests = await db.PurchaseRequests.AsNoTracking().Where(r => requestIds.Contains(r.Id)).ToDictionaryAsync(r => r.Id, cancellationToken);
        var estimates = await db.PurchaseRequestLines.AsNoTracking().Where(l => requestIds.Contains(l.PurchaseRequestId))
            .GroupBy(l => l.PurchaseRequestId).Select(g => new { g.Key, Sum = g.Sum(l => l.EstimatedAmount) }).ToDictionaryAsync(x => x.Key, x => x.Sum, cancellationToken);
        var supplierPartners = await db.Suppliers.AsNoTracking().ToDictionaryAsync(s => s.Id, s => s.PartnerId, cancellationToken);
        var names = await partners.GetPartnersAsync(supplierPartners.Values.Distinct().ToList(), cancellationToken);

        var rows = new List<PurchaseReportRowDto>();
        foreach (var order in orders)
        {
            var lines = await book.LinesAsync(order.Id, cancellationToken);
            var received = await book.ReceiptsAsync(lines.Select(l => l.Id).ToList(), cancellationToken);
            var invoices = await db.SupplierInvoices.AsNoTracking().Where(i => i.PurchaseOrderId == order.Id && i.Status != SupplierInvoiceStatus.Cancelled)
                .ToListAsync(cancellationToken);
            var payables = await transfer.PayablesAsync(invoices.Where(i => i.Status == SupplierInvoiceStatus.Transferred).Select(i => i.Id).ToList(),
                lines.Select(l => l.BudgetLineId!.Value).Distinct().ToList(), cancellationToken);
            var request = order.PurchaseRequestId is { } rid ? requests.GetValueOrDefault(rid) : null;
            rows.Add(new PurchaseReportRowDto(request?.Id, request?.Number, request is null ? 0 : estimates.GetValueOrDefault(request.Id), order.Id,
                order.Number, order.VersionNumber, order.Status.ToString(), names.GetValueOrDefault(supplierPartners.GetValueOrDefault(order.SupplierId))?.Name ?? "",
                order.CurrencyCode, lines.Sum(l => l.Value), lines.Sum(l => OrderBook.ReceivedValue(l, received[l.Id])),
                invoices.Where(i => i.CountsAsInvoiced).Sum(i => i.Amount), payables.Where(p => p.Status != "Cancelled").Sum(p => p.Amount),
                payables.Sum(p => p.PaidAmount),
                lines.Select(l => new PurchaseReportLineDto(l.Description, l.Quantity, l.UnitPrice, received[l.Id].AcceptedQuantity, received[l.Id].ServiceAmount))
                    .ToList(),
                payables));
        }
        return new PurchaseReportDto(clock.GetUtcNow(),
        [
            "Đơn mua: phiên bản đang hiệu lực hoặc đã đóng (bỏ Superseded, Cancelled)",
            "Đã nhận: Goods_Receipt Posted (số lượng đạt × đơn giá) + Service_Acceptance Accepted",
            "Đã lập hóa đơn: Supplier_Invoice Matched, Transferred",
            "Đề nghị chi/đã chi: Finance_Request lập từ hóa đơn (trừ Cancelled), Payment Recorded/Reconciled",
        ], rows);
    }

    private async Task<(decimal Received, decimal Invoiced, decimal Tolerance)> MatchFiguresAsync(SupplierInvoice invoice, CancellationToken cancellationToken) =>
        (await book.ReceivedAmountAsync(invoice.PurchaseOrderId!.Value, cancellationToken),
         await book.InvoicedAsync(invoice.PurchaseOrderId.Value, invoice.Id, cancellationToken),
         options.Value.MatchTolerance.For(invoice.Amount));

    private async Task<Result<SupplierInvoice>> LoadAsync(Guid id, CancellationToken cancellationToken, string permission = PurchasePermissions.InvoiceManage)
    {
        var invoice = await db.SupplierInvoices.FirstOrDefaultAsync(i => i.Id == id, cancellationToken);
        if (invoice is null) return CommonErrors.NotFound(nameof(SupplierInvoice));
        var order = await db.PurchaseOrders.AsNoTracking().FirstAsync(o => o.Id == invoice.PurchaseOrderId, cancellationToken);
        return await access.CanAccessOrderAsync(db, permission, order, cancellationToken) ? invoice : CommonErrors.NotFound(nameof(SupplierInvoice));
    }

    private async Task<SupplierInvoiceDetailDto> DetailAsync(SupplierInvoice invoice, CancellationToken cancellationToken)
    {
        var (received, invoiced, tolerance) = await MatchFiguresAsync(invoice, cancellationToken);
        var budgetLines = await db.PurchaseOrderLines.AsNoTracking().Where(l => l.PurchaseOrderId == invoice.PurchaseOrderId)
            .Select(l => l.BudgetLineId!.Value).Distinct().ToListAsync(cancellationToken);
        return new SupplierInvoiceDetailDto(invoice.ToDto(), received, invoiced, tolerance,
            await transfer.PayablesAsync([invoice.Id], budgetLines, cancellationToken));
    }
}

/// <summary>CSV báo cáo mua sắm (API-PUR-06 Format=csv).</summary>
public static class PurchaseReportCsv
{
    public static byte[] Write(PurchaseReportDto report)
    {
        static string N(decimal v) => v.ToString("0.####", CultureInfo.InvariantCulture);
        return Csv.Write(new[]
            {
                new[] { "Purchase_Request_Number", "Purchase_Order_Number", "Purchase_Order_Version_Number", "Purchase_Order_Status", "Supplier",
                    "Currency", "Request_Estimated", "Ordered", "Received", "Invoiced", "Payable", "Paid", "As_Of" },
            }
            .Concat(report.Rows.Select(r => new[]
            {
                r.RequestNumber, r.OrderNumber, r.VersionNumber.ToString(CultureInfo.InvariantCulture), r.OrderStatus, r.SupplierName, r.CurrencyCode,
                N(r.RequestEstimatedTotal), N(r.OrderedAmount), N(r.ReceivedAmount), N(r.InvoicedAmount), N(r.PayableAmount), N(r.PaidAmount),
                report.AsOf.ToString("O"),
            })));
    }
}

/// <summary>
/// Hóa đơn bị giữ là hồ sơ nguồn quy trình duyệt ngoại lệ (Resource_Type = "Supplier_Invoice"). Duyệt → Matched; từ chối → giữ On_Hold.
/// Không tự chuyển FIN trong Worker: người mua hàng gọi lại Match để lập đề nghị chi, nên người lập đề nghị là người thật (Worker chạy với danh
/// nghĩa người duyệt ngoại lệ – người đó sẽ bị chặn tự duyệt chi, BR-WF-01).
/// </summary>
internal sealed class InvoiceWorkflow(IPurchaseDbContext db, ILogger<InvoiceWorkflow> logger)
    : IWorkflowResourceProvider, IWorkflowOutcomeHandler
{
    public const string Type = "Supplier_Invoice";

    public string ResourceType => Type;

    public static string VersionOf(SupplierInvoice i) => i.WorkflowVersion();

    public async Task<Result<WorkflowResourceSnapshot>> GetSnapshotAsync(Guid resourceId, CancellationToken cancellationToken = default)
    {
        var invoice = await db.SupplierInvoices.AsNoTracking().FirstOrDefaultAsync(i => i.Id == resourceId, cancellationToken);
        if (invoice is null) return CommonErrors.NotFound(nameof(SupplierInvoice));
        if (invoice.Status != SupplierInvoiceStatus.On_Hold) return PurchaseErrors.InvoiceNotOnHold;
        return new WorkflowResourceSnapshot(VersionOf(invoice), invoice.CreatedByUserId, invoice.Amount);
    }

    public async Task ApplyAsync(WorkflowCompletion completion, CancellationToken cancellationToken = default)
    {
        if (completion.Outcome != WorkflowOutcome.Approved) return; // từ chối/trả lại: hóa đơn tiếp tục bị giữ
        var invoice = await db.SupplierInvoices.FirstOrDefaultAsync(i => i.Id == completion.ResourceId, cancellationToken);
        if (invoice is null || invoice.Status != SupplierInvoiceStatus.On_Hold) return;
        if (VersionOf(invoice) != completion.ResourceVersion)
        {
            logger.LogWarning("Hóa đơn {InvoiceId} đã đổi sau khi trình ngoại lệ (quy trình {InstanceId}).", invoice.Id, completion.InstanceId);
            return;
        }
        invoice.ApproveException();
        await db.SaveChangesAsync(cancellationToken);
    }
}
