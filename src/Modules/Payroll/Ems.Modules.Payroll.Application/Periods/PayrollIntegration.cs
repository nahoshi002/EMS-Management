using Ems.Modules.Finance.Contracts;
using Ems.Modules.Payroll.Domain;
using Ems.Modules.TimeAttendance.Contracts;
using Ems.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Ems.Modules.Payroll.Application.Periods;

/// <summary>
/// Chốt C6 (chủ nghiệp vụ 2026-12-12): bảng lương đã duyệt (hoặc đang chi, đã chi, đã khóa) dùng một phiên bản của kỳ công → TIME không được mở khóa kỳ
/// công đó (sai sót sau khi lương đã duyệt xử lý bằng điều chỉnh lương – BR-PAY-01, FR-PAY-005). Bảng lương nháp hoặc đã hủy không chặn.
/// </summary>
internal sealed class PayrollAttendanceUnlockCheck(IPayrollDbContext db) : IAttendancePeriodUnlockCheck
{
    public async Task<Result> CanUnlockAsync(IReadOnlyCollection<Guid> periodVersionIds, CancellationToken cancellationToken = default)
    {
        var ids = periodVersionIds.ToList();
        var approved = await db.PayrollPeriods.AsNoTracking()
            .Where(p => ids.Contains(p.AttendancePeriodId) && p.Status != PayrollPeriodStatus.Draft && p.Status != PayrollPeriodStatus.Cancelled)
            .Select(p => p.Code).FirstOrDefaultAsync(cancellationToken);
        return approved is null ? Result.Success() : PayrollErrors.AttendanceUsedByApprovedPayroll(approved);
    }
}

/// <summary>
/// Chốt C5 (chủ nghiệp vụ 2026-12-12): lô chi lương đã lập (kỳ lương đã duyệt – SQ03 "Lập đề nghị chi trả") → đề nghị chi nháp bên FIN. Worker gọi
/// qua Outbox (sự kiện <see cref="PaymentBatchRequested"/>, <see cref="PaymentBatchCancelled"/>) – ngoài transaction PAY (quy tắc 8), FIN ghi trong
/// transaction riêng và idempotent theo mã lô (gọi lại không lập đề nghị thứ hai).
/// </summary>
public sealed class PaymentBatchFinanceSync(IPayrollDbContext db, IFinanceModuleApi finance, ILogger<PaymentBatchFinanceSync> logger)
{
    /// <summary>Đồng tiền chi lương (bảng lương tính theo đồng Việt Nam).</summary>
    public const string Currency = "VND";

    /// <returns>true = xong (kể cả khi không cần làm gì); false = thử lại sau.</returns>
    public async Task<bool> RequestedAsync(Guid batchId, CancellationToken cancellationToken)
    {
        var batch = await db.PaymentBatches.AsNoTracking().FirstOrDefaultAsync(b => b.Id == batchId, cancellationToken);
        if (batch is null || batch.Status == PaymentBatchStatus.Cancelled) return true; // lô đã hủy trước khi Worker chạy: không lập đề nghị
        var total = await db.PaymentBatchLines.AsNoTracking().Where(l => l.PaymentBatchId == batchId)
            .SumAsync(l => l.Amount, cancellationToken);
        if (total <= 0) return true;
        var result = await finance.CreatePayrollPaymentRequestAsync(batch.Id, batch.Number, total, Currency, cancellationToken);
        if (result.IsFailure)
            logger.LogWarning("Không lập được đề nghị chi FIN cho lô chi lương {BatchId}: {Code}", batchId, result.Error.Code);
        return result.IsSuccess;
    }

    public async Task<bool> CancelledAsync(Guid batchId, CancellationToken cancellationToken)
    {
        var result = await finance.CancelPayrollPaymentRequestAsync(batchId, cancellationToken);
        if (result.IsFailure)
            logger.LogWarning("Không hủy được đề nghị chi FIN của lô chi lương {BatchId}: {Code}", batchId, result.Error.Code);
        return result.IsSuccess;
    }
}
