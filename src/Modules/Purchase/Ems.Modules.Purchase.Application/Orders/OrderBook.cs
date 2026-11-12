using Ems.Modules.Finance.Contracts;
using Ems.Modules.Purchase.Domain;
using Ems.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace Ems.Modules.Purchase.Application.Orders;

/// <summary>Khối lượng đã nhận đạt, bị từ chối và giá trị dịch vụ đã nghiệm thu của một dòng đơn mua.</summary>
internal sealed record LineReceipt(decimal AcceptedQuantity, decimal RejectedQuantity, decimal ServiceAmount)
{
    public static readonly LineReceipt None = new(0, 0, 0);
}

/// <summary>
/// Sổ đơn mua: phiên bản đang hiệu lực, khối lượng nhận/nghiệm thu, giá trị đối chiếu và cam kết ngân sách ở FIN (CL05 <c>Purchase_Receive_Partial()</c>).
/// Cam kết ngân sách theo khoản mục, khóa nguồn = mã phiên bản 1 của đơn mua (ổn định qua các phiên bản).
/// </summary>
internal sealed class OrderBook(IPurchaseDbContext db, IFinanceModuleApi finance)
{
    public static readonly PurchaseOrderStatus[] OpenStatuses =
        [PurchaseOrderStatus.Approved, PurchaseOrderStatus.Partially_Received, PurchaseOrderStatus.Received];

    public Task<Guid> RootIdAsync(string number, CancellationToken cancellationToken) =>
        db.PurchaseOrders.Where(o => o.Number == number && o.VersionNumber == 1).Select(o => o.Id).FirstAsync(cancellationToken);

    public Task<PurchaseOrder?> ActiveAsync(string number, CancellationToken cancellationToken) =>
        db.PurchaseOrders.FirstOrDefaultAsync(o => o.Number == number && OpenStatuses.Contains(o.Status), cancellationToken);

    public Task<List<PurchaseOrderLine>> LinesAsync(Guid orderId, CancellationToken cancellationToken) =>
        db.PurchaseOrderLines.Where(l => l.PurchaseOrderId == orderId).OrderBy(l => l.CreatedAt).ToListAsync(cancellationToken);

    public async Task<IReadOnlyDictionary<Guid, LineReceipt>> ReceiptsAsync(IReadOnlyCollection<Guid> lineIds, CancellationToken cancellationToken)
    {
        var goods = await (from l in db.GoodsReceiptLines.AsNoTracking()
                           join r in db.GoodsReceipts.AsNoTracking() on l.GoodsReceiptId equals r.Id
                           where lineIds.Contains(l.PurchaseOrderLineId) && r.Status == GoodsReceiptStatus.Posted
                           group l by l.PurchaseOrderLineId into g
                           select new { g.Key, Accepted = g.Sum(x => x.AcceptedQuantity), Rejected = g.Sum(x => x.RejectedQuantity) })
            .ToDictionaryAsync(x => x.Key, cancellationToken);
        var services = await db.ServiceAcceptances.AsNoTracking()
            .Where(a => lineIds.Contains(a.PurchaseOrderLineId) && a.Status == ServiceAcceptanceStatus.Accepted)
            .GroupBy(a => a.PurchaseOrderLineId).Select(g => new { g.Key, Sum = g.Sum(a => a.AcceptedAmount) })
            .ToDictionaryAsync(x => x.Key, x => x.Sum, cancellationToken);
        return lineIds.Distinct().ToDictionary(id => id, id => new LineReceipt(goods.GetValueOrDefault(id)?.Accepted ?? 0,
            goods.GetValueOrDefault(id)?.Rejected ?? 0, services.GetValueOrDefault(id)));
    }

    /// <summary>Giá trị đã nhận đạt/nghiệm thu của dòng (căn cứ đối chiếu hóa đơn – BR-PUR-01).</summary>
    public static decimal ReceivedValue(PurchaseOrderLine line, LineReceipt receipt) =>
        Math.Round(receipt.AcceptedQuantity * line.UnitPrice, 4, MidpointRounding.AwayFromZero) + receipt.ServiceAmount;

    public static ReceiptProgress Progress(IReadOnlyList<PurchaseOrderLine> lines, Func<PurchaseOrderLine, LineReceipt> receiptOf)
    {
        var active = lines.Where(l => l.Quantity > 0).ToList();
        if (active.Count > 0 && active.All(l => l.IsComplete(receiptOf(l).AcceptedQuantity, receiptOf(l).ServiceAmount))) return ReceiptProgress.Complete;
        return lines.Any(l => receiptOf(l) is { } r && (r.AcceptedQuantity > 0 || r.ServiceAmount > 0)) ? ReceiptProgress.Partial : ReceiptProgress.None;
    }

    public async Task<ReceiptProgress> ProgressAsync(Guid orderId, CancellationToken cancellationToken)
    {
        var lines = await LinesAsync(orderId, cancellationToken);
        var receipts = await ReceiptsAsync(lines.Select(l => l.Id).ToList(), cancellationToken);
        return Progress(lines, l => receipts[l.Id]);
    }

    public async Task<decimal> ReceivedAmountAsync(Guid orderId, CancellationToken cancellationToken)
    {
        var lines = await LinesAsync(orderId, cancellationToken);
        var receipts = await ReceiptsAsync(lines.Select(l => l.Id).ToList(), cancellationToken);
        return lines.Sum(l => ReceivedValue(l, receipts[l.Id]));
    }

    public Task<decimal> InvoicedAsync(Guid orderId, Guid? exceptInvoiceId, CancellationToken cancellationToken) =>
        db.SupplierInvoices.Where(i => i.PurchaseOrderId == orderId && i.Id != exceptInvoiceId
                                       && (i.Status == SupplierInvoiceStatus.Matched || i.Status == SupplierInvoiceStatus.Transferred))
            .SumAsync(i => i.Amount, cancellationToken);

    public async Task<bool> HasActivityAsync(Guid orderId, CancellationToken cancellationToken)
    {
        var lineIds = db.PurchaseOrderLines.Where(l => l.PurchaseOrderId == orderId).Select(l => l.Id);
        return await db.GoodsReceipts.AnyAsync(r => r.PurchaseOrderId == orderId && r.Status == GoodsReceiptStatus.Posted, cancellationToken)
            || await db.ServiceAcceptances.AnyAsync(a => lineIds.Contains(a.PurchaseOrderLineId) && a.Status == ServiceAcceptanceStatus.Accepted, cancellationToken)
            || await db.SupplierInvoices.AnyAsync(i => i.PurchaseOrderId == orderId && i.Status != SupplierInvoiceStatus.Cancelled, cancellationToken);
    }

    /// <summary>Tổng giá trị theo khoản mục ngân sách của các dòng còn số lượng.</summary>
    public static IReadOnlyList<BudgetAmount> Totals(IEnumerable<PurchaseOrderLine> lines) =>
        lines.Where(l => l.Quantity > 0).GroupBy(l => l.BudgetLineId!.Value).Select(g => new BudgetAmount(g.Key, g.Sum(l => l.Value))).ToList();

    /// <summary>Giữ cam kết theo phiên bản <paramref name="order"/> (FR-FIN-002 – chốt 2026-11-11: giữ khi trình đơn mua).</summary>
    public async Task<Result> CommitAsync(PurchaseOrder order, CancellationToken cancellationToken) =>
        await finance.CommitPurchaseOrderAsync(await RootIdAsync(order.Number, cancellationToken),
            Totals(await LinesAsync(order.Id, cancellationToken)), order.CurrencyCode, cancellationToken);

    /// <summary>
    /// Đưa cam kết ở FIN về đúng phiên bản đang hiệu lực (bù trừ khi trình thất bại, bị từ chối, hủy bản nháp); không còn phiên bản hiệu lực
    /// (hủy/đóng) → giải phóng phần chưa chuyển sang hóa đơn.
    /// </summary>
    public async Task<Result> ResyncAsync(string number, CancellationToken cancellationToken)
    {
        var active = await ActiveAsync(number, cancellationToken);
        return active is not null
            ? await CommitAsync(active, cancellationToken)
            : await finance.ReleasePurchaseOrderAsync(await RootIdAsync(number, cancellationToken), cancellationToken);
    }
}
