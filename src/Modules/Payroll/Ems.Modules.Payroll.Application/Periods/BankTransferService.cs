using Ems.BuildingBlocks.Application.Banking;
using Ems.Modules.HumanResource.Contracts;
using Ems.Modules.Payroll.Domain;
using Ems.SharedKernel.Banking;
using Ems.SharedKernel.Localization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Ems.Modules.Payroll.Application.Periods;

/// <summary>Kết quả gửi một lệnh cho Worker: Unknown → Outbox chờ đối soát (không tự gửi lại).</summary>
public enum BankSendOutcome
{
    Done,
    NeedsReconciliation,
}

/// <summary>
/// Gửi lệnh chi sang ngân hàng và đối soát trạng thái (bước 7 – 2026-12-06). Gọi ngân hàng NGOÀI transaction (quy tắc 8): ghi trạng thái "Đang gửi" trước (Row_Version
/// chặn hai Worker gửi trùng), gọi ngân hàng, rồi ghi kết quả. Mất phản hồi → Unknown, chờ đối soát; đối soát chỉ HỎI trạng thái, không gửi lại (G5).
/// </summary>
public sealed class BankTransferService(IPayrollDbContext db, IBankGateway banks, IHumanResourceModuleApi humanResource, TimeProvider clock,
    ILogger<BankTransferService> logger)
{
    /// <summary>Lệnh đang gửi quá lâu (Worker dừng giữa chừng) coi như không rõ kết quả.</summary>
    public static readonly TimeSpan StuckSending = TimeSpan.FromMinutes(10);

    public async Task<BankSendOutcome> SendAsync(Guid orderId, CancellationToken cancellationToken)
    {
        var order = await db.BankTransferOrders.FirstOrDefaultAsync(o => o.Id == orderId, cancellationToken);
        if (order is null || order.Status != BankTransferOrderStatus.Prepared) return BankSendOutcome.Done; // đã xử lý (idempotent)
        order.StartSending(clock.GetUtcNow());
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return BankSendOutcome.Done; // Worker khác đã nhận lệnh
        }

        var lines = await db.BankTransferLines.AsNoTracking().Where(l => l.BankTransferOrderId == order.Id).ToListAsync(cancellationToken);
        var request = new BankPaymentOrder(order.BankCode, order.ClientReference, $"Chi luong {order.ClientReference}",
            lines.Select(l => new BankPaymentLine(l.Id.ToString("N"), l.AccountNumber, l.HolderName, l.Amount, l.Content)).ToList());
        var result = await banks.SubmitAsync(request, CancellationToken.None);

        var now = clock.GetUtcNow();
        switch (result.Outcome)
        {
            case BankSubmitOutcome.Accepted:
                order.Accepted(result.BankReference, result.Message ?? Texts.T("Ngân hàng đã nhận lệnh – chờ duyệt trên cổng ngân hàng."));
                break;
            case BankSubmitOutcome.Rejected:
                order.Reject(result.Message, now);
                break;
            case BankSubmitOutcome.NotSent:
                order.MarkNotReceived(result.Message, now);
                break;
            default:
                order.MarkUnknown(result.Message);
                break;
        }
        db.RecordAccess("Bank_Transfer_Order", order.Id, "Send_" + result.Outcome, new { order.ClientReference, result.BankReference, result.Message });
        await db.SaveChangesAsync(CancellationToken.None);
        return result.Outcome == BankSubmitOutcome.Unknown ? BankSendOutcome.NeedsReconciliation : BankSendOutcome.Done;
    }

    /// <summary>
    /// Hỏi ngân hàng trạng thái lệnh và cập nhật từng dòng. <paramref name="force"/> = người dùng bấm "Đối soát" (kể cả lệnh đang gửi quá lâu).
    /// Ngân hàng báo hoàn tất nhưng chưa trả đủ kết quả từng dòng → giữ nguyên (không đoán dòng nào đã chi).
    /// </summary>
    public async Task CheckAsync(Guid orderId, bool force, CancellationToken cancellationToken)
    {
        var order = await db.BankTransferOrders.FirstOrDefaultAsync(o => o.Id == orderId, cancellationToken);
        if (order is null || order.IsFinal || order.Status == BankTransferOrderStatus.Prepared) return;
        var now = clock.GetUtcNow();
        if (order.Status == BankTransferOrderStatus.Sending)
        {
            if (order.SentAt is { } sent && now - sent < StuckSending) return; // đang gửi thật
            order.MarkUnknown(Texts.T("Gửi lệnh bị gián đoạn – không rõ kết quả, đối soát với ngân hàng."));
        }

        var status = await banks.GetStatusAsync(order.BankCode, order.ClientReference, cancellationToken);
        var lines = await db.BankTransferLines.Where(l => l.BankTransferOrderId == order.Id).ToListAsync(cancellationToken);
        var before = order.Status;
        switch (status.State)
        {
            case BankOrderState.NotFound when order.Status == BankTransferOrderStatus.Unknown:
                order.MarkNotReceived(status.Message ?? Texts.T("Ngân hàng không có lệnh này – có thể gửi lệnh mới."), now);
                break;
            case BankOrderState.Pending when order.Status == BankTransferOrderStatus.Unknown:
                order.Accepted(status.BankReference, status.Message);
                break;
            case BankOrderState.Rejected:
                foreach (var line in lines) line.MarkFailed(status.Message);
                order.Reject(status.Message, now);
                break;
            case BankOrderState.Completed:
                var results = (status.Lines ?? []).ToDictionary(r => r.LineReference, StringComparer.OrdinalIgnoreCase);
                if (lines.Any(l => !results.ContainsKey(l.Id.ToString("N"))))
                {
                    order.Checked(now, Texts.T("Ngân hàng báo hoàn tất nhưng chưa trả đủ kết quả từng dòng – đối soát lại sau."));
                    break;
                }
                foreach (var line in lines)
                {
                    var r = results[line.Id.ToString("N")];
                    if (r.Paid) line.MarkPaid(r.BankReference);
                    else line.MarkFailed(r.Reason);
                }
                if (order.Status == BankTransferOrderStatus.Unknown) order.Accepted(status.BankReference, null);
                order.Complete(status.BankReference, status.Message, now);
                break;
        }
        order.Checked(now, status.State == BankOrderState.Unavailable ? status.Message : null);
        if (order.Status != before)
            db.RecordAccess("Bank_Transfer_Order", order.Id, "Status_" + order.Status, new
            {
                order.ClientReference, status = status.State.ToString(), paid = lines.Count(l => l.Status == BankTransferLineStatus.Paid),
                failed = lines.Count(l => l.Status == BankTransferLineStatus.Failed), status.Message,
            });
        try
        {
            await db.SaveChangesAsync(CancellationToken.None);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            logger.LogInformation(ex, "Lệnh chi {OrderId} vừa được cập nhật ở nơi khác – bỏ lượt đối soát này.", order.Id);
        }
    }

    /// <summary>Lệnh + dòng (số tài khoản che 4 số cuối – chỉ để đối chiếu, không xuất đủ số ra màn hình).</summary>
    public async Task<IReadOnlyList<BankTransferOrderViewDto>> ViewsAsync(IReadOnlyList<BankTransferOrder> orders, CancellationToken cancellationToken)
    {
        if (orders.Count == 0) return [];
        var ids = orders.Select(o => o.Id).ToList();
        var lines = await db.BankTransferLines.AsNoTracking().Where(l => ids.Contains(l.BankTransferOrderId)).ToListAsync(cancellationToken);
        var contacts = (await humanResource.GetEmployeeContactsAsync(lines.Select(l => l.EmployeeId).Distinct().ToList(), DateOnly.MinValue, cancellationToken))
            .ToDictionary(c => c.EmployeeId);
        return orders.Select(o => new BankTransferOrderViewDto(o.Id, o.PaymentBatchId, o.BankCode, BankCatalog.Find(o.BankCode)?.ShortName ?? o.BankCode,
            o.Connector.ToString(), o.Provider, o.ClientReference, o.Status.ToString(), o.LineCount, o.TotalAmount, o.BankReference, o.Message, o.CreatedAt,
            o.SentAt, o.CheckedAt, o.CompletedAt,
            lines.Where(l => l.BankTransferOrderId == o.Id).OrderBy(l => contacts.GetValueOrDefault(l.EmployeeId)?.Code, StringComparer.Ordinal)
                .Select(l => new BankTransferLineViewDto(l.Id, l.EmployeeId, contacts.GetValueOrDefault(l.EmployeeId)?.Code ?? "",
                    contacts.GetValueOrDefault(l.EmployeeId)?.Name ?? "", BankText.Mask(l.AccountNumber), l.HolderName, l.Amount, l.Content, l.Status.ToString(),
                    l.BankReference, l.FailureReason)).ToList(),
            [])).ToList();
    }
}
