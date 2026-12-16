using Ems.BuildingBlocks.Application.Errors;
using Ems.BuildingBlocks.Application.Persistence;
using Ems.BuildingBlocks.Application.Security;
using Ems.Modules.Finance.Contracts;
using Ems.Modules.Finance.Domain;
using Ems.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace Ems.Modules.Finance.Application;

/// <summary>
/// Ngân sách và đề nghị chi cho mua sắm qua Contracts (FR-FIN-002, BR-FIN-01, WF03). Mọi lệnh khóa dòng khoản mục bị đổi (Row_Version) nên
/// song song với lệnh giữ khác không vượt khả dụng (UAT-X-017).
/// </summary>
internal sealed class FinanceModuleApi(IFinanceDbContext db, BudgetLedger ledger, ICurrentUser currentUser, TimeProvider clock) : IFinanceModuleApi
{
    public Task<IReadOnlyList<AdvanceBalanceDto>> GetEmployeeAdvanceBalancesAsync(Guid employeeId, CancellationToken cancellationToken = default) =>
        Requests.AdvanceBalances.ComputeAsync(db, employeeId, Ems.SharedKernel.Time.EmsTime.ToLocalDate(clock.GetUtcNow()), clock.GetUtcNow(), cancellationToken);

    public async Task<IReadOnlyList<PartnerReceivable>> GetPartnerReceivablesAsync(Guid partnerId, CancellationToken cancellationToken = default)
    {
        var debts = await db.Debts.AsNoTracking().Where(d => d.PartnerId == partnerId && d.Type == DebtType.Receivable)
            .OrderBy(d => d.DueDate).ToListAsync(cancellationToken);
        var ids = debts.Select(d => d.Id).ToList();
        var settled = await db.DebtSettlements.AsNoTracking().Where(s => ids.Contains(s.DebtId)).GroupBy(s => s.DebtId)
            .Select(g => new { g.Key, Sum = g.Sum(s => s.Amount) }).ToDictionaryAsync(x => x.Key, x => x.Sum, cancellationToken);
        return debts.Select(d =>
        {
            var paid = settled.GetValueOrDefault(d.Id);
            return new PartnerReceivable(d.Id, d.SourceType, d.SourceId, d.Amount, paid, d.Status == DebtStatus.Cancelled ? 0 : d.Amount - paid,
                d.CurrencyCode, d.DueDate, d.Status.ToString());
        }).ToList();
    }

    public async Task<IReadOnlyList<ProjectBudgetFigure>> GetProjectBudgetsAsync(Guid projectId, CancellationToken cancellationToken = default)
    {
        var budgets = await db.Budgets.AsNoTracking().Where(b => b.ProjectId == projectId && b.Status != BudgetStatus.Superseded)
            .OrderBy(b => b.Code).ThenBy(b => b.VersionNumber).ToListAsync(cancellationToken);
        var budgetIds = budgets.Select(b => b.Id).ToList();
        var lines = await db.BudgetLines.AsNoTracking().Where(l => budgetIds.Contains(l.BudgetId)).ToListAsync(cancellationToken);
        var figures = await ledger.FiguresAsync(lines.Select(l => l.Id).ToList(), cancellationToken);
        return budgets.Select(b =>
        {
            var own = lines.Where(l => l.BudgetId == b.Id).ToList();
            return new ProjectBudgetFigure(b.Id, b.Code, b.VersionNumber, b.Status.ToString(), b.CurrencyCode, own.Sum(l => l.TotalAmount),
                own.Sum(l => figures[l.Id].Committed), own.Sum(l => figures[l.Id].Actual));
        }).ToList();
    }

    public async Task<Result> CheckBudgetAsync(IReadOnlyList<BudgetAmount> amounts, string? currencyCode, CancellationToken cancellationToken = default)
    {
        foreach (var group in (await ledger.CurrentAsync(amounts, cancellationToken)).GroupBy(a => a.BudgetLineId))
        {
            var line = await db.BudgetLines.AsNoTracking().FirstOrDefaultAsync(l => l.Id == group.Key, cancellationToken);
            if (line is null) return CommonErrors.NotFound(nameof(BudgetLine));
            var usable = await ledger.CheckUsableAsync(line, currencyCode, cancellationToken);
            if (usable.IsFailure) return usable;
            if (group.Sum(a => a.Amount) > await ledger.AvailableAsync(line, cancellationToken)) return FinanceErrors.BudgetInsufficient;
        }
        return Result.Success();
    }

    public async Task<Result> CommitPurchaseOrderAsync(Guid purchaseOrderKey, IReadOnlyList<BudgetAmount> totals, string currencyCode,
        CancellationToken cancellationToken = default)
    {
        var existing = await PurchaseReservationsAsync(purchaseOrderKey, cancellationToken);
        totals = await ledger.CurrentAsync(totals, cancellationToken); // cam kết đã chuyển sang dòng của bản điều chỉnh ngân sách
        foreach (var target in totals.GroupBy(t => t.BudgetLineId).Select(g => (Line: g.Key, Amount: g.Sum(t => t.Amount))))
        {
            var line = await db.BudgetLines.FirstOrDefaultAsync(l => l.Id == target.Line, cancellationToken);
            if (line is null) return CommonErrors.NotFound(nameof(BudgetLine));
            var reservation = existing.FirstOrDefault(r => r.BudgetLineId == target.Line);
            // Phần tăng so với tổng cam kết hiện có phải còn khả dụng (khả dụng đã trừ phần còn mở của chính cam kết này).
            var increase = target.Amount - (reservation?.Amount ?? 0);
            if (increase > 0)
            {
                var usable = await ledger.CheckUsableAsync(line, currencyCode, cancellationToken);
                if (usable.IsFailure) return usable;
                if (increase > await ledger.AvailableAsync(line, cancellationToken)) return FinanceErrors.BudgetInsufficient;
            }
            if (reservation is null)
            {
                if (target.Amount <= 0) continue;
                db.BudgetReservations.Add(BudgetReservation.Create(currentUser.CompanyId, line.Id, BudgetReservation.PurchaseOrderSource, purchaseOrderKey,
                    target.Amount));
            }
            else
            {
                if (target.Amount < reservation.ReleasedAmount) return FinanceErrors.CommitmentBelowReleased;
                reservation.SetTotal(target.Amount);
            }
            db.LockForUpdate(line);
        }
        // Khoản mục không còn trong đơn mua: chỉ giữ phần đã chuyển sang hóa đơn.
        foreach (var reservation in existing.Where(r => totals.All(t => t.BudgetLineId != r.BudgetLineId) && r.Amount != r.ReleasedAmount))
        {
            reservation.SetTotal(reservation.ReleasedAmount);
            await ledger.LockLineAsync(reservation.BudgetLineId, cancellationToken);
        }
        return await ledger.SaveAsync(cancellationToken);
    }

    public async Task<Result> ReleasePurchaseOrderAsync(Guid purchaseOrderKey, CancellationToken cancellationToken = default)
    {
        foreach (var reservation in (await PurchaseReservationsAsync(purchaseOrderKey, cancellationToken)).Where(r => r.Amount != r.ReleasedAmount))
        {
            reservation.SetTotal(reservation.ReleasedAmount);
            await ledger.LockLineAsync(reservation.BudgetLineId, cancellationToken);
        }
        return await ledger.SaveAsync(cancellationToken);
    }

    public async Task<Result<IReadOnlyList<InvoicePayableInfo>>> CreateInvoicePayablesAsync(Guid invoiceId, Guid purchaseOrderKey, Guid partnerId,
        IReadOnlyList<BudgetAmount> amounts, string currencyCode, DateOnly? dueDate, CancellationToken cancellationToken = default)
    {
        var commitments = await PurchaseReservationsAsync(purchaseOrderKey, cancellationToken);
        var ids = new List<Guid>();
        foreach (var part in amounts.Where(a => a.Amount > 0).GroupBy(a => a.BudgetLineId).Select(g => (Line: g.Key, Amount: g.Sum(a => a.Amount))))
        {
            var id = FinanceKeys.InvoiceRequestId(invoiceId, part.Line); // khóa theo dòng PUR đã chọn (ổn định qua điều chỉnh ngân sách)
            ids.Add(id);
            var existingRequest = await db.FinanceRequests.FirstOrDefaultAsync(r => r.Id == id, cancellationToken);
            if (existingRequest is not null && existingRequest.Status != FinanceRequestStatus.Rejected) continue; // gọi lại: không lập lần hai

            var currentLine = await ledger.CurrentLineIdAsync(part.Line, cancellationToken);
            var line = await db.BudgetLines.FirstOrDefaultAsync(l => l.Id == currentLine, cancellationToken);
            if (line is null) return CommonErrors.NotFound(nameof(BudgetLine));
            var commitment = commitments.FirstOrDefault(r => r.BudgetLineId == currentLine);
            var moved = commitment?.TransferOut(part.Amount) ?? 0;
            var extra = part.Amount - moved; // phần trong dung sai vượt cam kết đơn mua: phải còn khả dụng
            if (extra > 0)
            {
                var usable = await ledger.CheckUsableAsync(line, currencyCode, cancellationToken);
                if (usable.IsFailure) return usable.Error;
                if (extra > await ledger.AvailableAsync(line, cancellationToken)) return FinanceErrors.BudgetInsufficient;
            }
            if (existingRequest is not null)
            {
                // FIN đã từ chối, PUR đối chiếu lại (chốt 2026-11-12): mở lại cùng đề nghị và cam kết của nó.
                existingRequest.ReopenFromInvoice(part.Amount);
                var held = await db.BudgetReservations.FirstOrDefaultAsync(r => r.SourceType == BudgetReservation.FinanceRequestSource && r.SourceId == id,
                    cancellationToken);
                if (held is null)
                    db.BudgetReservations.Add(BudgetReservation.Create(currentUser.CompanyId, line.Id, BudgetReservation.FinanceRequestSource, id, part.Amount));
                else
                {
                    held.MoveTo(line.Id);
                    held.Reopen(part.Amount);
                }
            }
            else
            {
                db.FinanceRequests.Add(FinanceRequest.CreateFromInvoice(id, currentUser.CompanyId, partnerId, part.Amount, currencyCode, dueDate));
                db.BudgetReservations.Add(BudgetReservation.Create(currentUser.CompanyId, line.Id, BudgetReservation.FinanceRequestSource, id, part.Amount));
            }
            db.LockForUpdate(line);
            db.RecordAccess("Finance_Request", id, "From_Supplier_Invoice", new { invoiceId, purchaseOrderKey, moved, extra });
        }
        var saved = await ledger.SaveAsync(cancellationToken);
        if (saved.IsFailure) return saved.Error;
        return Result.Success(await GetPayablesAsync(ids, cancellationToken));
    }

    public async Task<IReadOnlyList<InvoicePayableInfo>> GetPayablesAsync(IReadOnlyCollection<Guid> financeRequestIds,
        CancellationToken cancellationToken = default)
    {
        if (financeRequestIds.Count == 0) return [];
        var ids = financeRequestIds.ToList();
        var nullable = ids.Select(i => (Guid?)i).ToList();
        var requests = await db.FinanceRequests.AsNoTracking().Where(r => ids.Contains(r.Id)).ToListAsync(cancellationToken);
        var lines = await db.BudgetReservations.AsNoTracking()
            .Where(r => r.SourceType == BudgetReservation.FinanceRequestSource && ids.Contains(r.SourceId))
            .ToDictionaryAsync(r => r.SourceId, r => r.BudgetLineId, cancellationToken);
        var paid = await db.Payments.AsNoTracking().Where(p => nullable.Contains(p.FinanceRequestId) && p.Status != PaymentStatus.Cancelled)
            .GroupBy(p => p.FinanceRequestId!.Value).Select(g => new { g.Key, Sum = g.Sum(p => p.Amount) })
            .ToDictionaryAsync(x => x.Key, x => x.Sum, cancellationToken);
        return requests.Select(r => new InvoicePayableInfo(r.Id, lines.GetValueOrDefault(r.Id), r.Amount, r.Status.ToString(), paid.GetValueOrDefault(r.Id)))
            .ToList();
    }

    public async Task<Result<Guid>> CreatePayrollPaymentRequestAsync(Guid paymentBatchId, string batchNumber, decimal amount, string currencyCode,
        CancellationToken cancellationToken = default)
    {
        var id = FinanceKeys.PayrollBatchRequestId(paymentBatchId);
        if (await db.FinanceRequests.AnyAsync(r => r.Id == id, cancellationToken)) return id; // gọi lại (Worker nhận lại sự kiện): không lập lần hai
        db.FinanceRequests.Add(FinanceRequest.CreateFromPayrollBatch(id, currentUser.CompanyId, amount, currencyCode));
        db.RecordAccess("Finance_Request", id, "From_Payment_Batch", new { paymentBatchId, batchNumber, amount });
        await db.SaveChangesAsync(cancellationToken);
        return id;
    }

    public async Task<Result> CancelPayrollPaymentRequestAsync(Guid paymentBatchId, CancellationToken cancellationToken = default)
    {
        var id = FinanceKeys.PayrollBatchRequestId(paymentBatchId);
        var request = await db.FinanceRequests.FirstOrDefaultAsync(r => r.Id == id, cancellationToken);
        if (request is null || request.Status is FinanceRequestStatus.Cancelled or FinanceRequestStatus.Rejected) return Result.Success();
        var paid = await db.Payments.Where(p => p.FinanceRequestId == id && p.Status != PaymentStatus.Cancelled).SumAsync(p => p.Amount, cancellationToken);
        if (request.Status is not (FinanceRequestStatus.Draft or FinanceRequestStatus.Approved) || paid != 0)
            return Result.Success(); // đã có thanh toán: giữ nguyên, FIN đối soát với lô chi lương
        request.Cancel(paid);
        db.RecordAccess("Finance_Request", id, "Payment_Batch_Cancelled", new { paymentBatchId });
        await db.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }

    private Task<List<BudgetReservation>> PurchaseReservationsAsync(Guid purchaseOrderKey, CancellationToken cancellationToken) =>
        db.BudgetReservations.Where(r => r.SourceType == BudgetReservation.PurchaseOrderSource && r.SourceId == purchaseOrderKey)
            .ToListAsync(cancellationToken);
}
