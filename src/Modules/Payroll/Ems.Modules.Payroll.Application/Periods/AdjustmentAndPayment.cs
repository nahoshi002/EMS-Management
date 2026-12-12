using System.Globalization;
using Ems.BuildingBlocks.Application.Errors;
using Ems.BuildingBlocks.Application.Imports;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Persistence;
using Ems.BuildingBlocks.Application.Security;
using Ems.BuildingBlocks.Application.Validation;
using Ems.BuildingBlocks.Application.Workflow;
using Ems.Modules.HumanResource.Contracts;
using Ems.Modules.Payroll.Contracts;
using Ems.Modules.Payroll.Domain;
using Ems.Modules.Platform.Contracts;
using Ems.SharedKernel.Results;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Ems.Modules.Payroll.Application.Periods;

// FR-PAY-005 (điều chỉnh liên kết kỳ gốc và kỳ hạch toán; bảng đã duyệt giữ nguyên), FR-PAY-007 (lập danh sách chi, nhận kết quả, đối chiếu).

[RequirePermission(PayrollPermissions.LineRead)]
public sealed record ListPayrollAdjustmentsQuery(Guid PeriodId) : IQuery<IReadOnlyList<PayrollAdjustmentViewDto>>;

/// <summary>Điều chỉnh cho dòng của kỳ đã duyệt (dương = truy lĩnh, âm = khấu trừ bổ sung).</summary>
[RequirePermission(PayrollPermissions.AdjustmentCreate)]
public sealed record CreatePayrollAdjustmentCommand(Guid PayrollLineId, decimal Amount, string Reason) : ICommand<PayrollAdjustmentDto>;

[RequirePermission(PayrollPermissions.AdjustmentSubmit)]
public sealed record SubmitPayrollAdjustmentCommand(Guid Id) : ICommand<WorkflowInstanceDto>;

[RequirePermission(PayrollPermissions.PaymentManage)]
public sealed record ListPaymentBatchesQuery(Guid PeriodId) : IQuery<IReadOnlyList<PaymentBatchDto>>;

/// <summary>Lập lô đề nghị chi cho kỳ đã duyệt (không còn lô chưa có kết quả).</summary>
[RequirePermission(PayrollPermissions.PaymentManage)]
public sealed record CreatePaymentBatchCommand(Guid PeriodId, string Number) : ICommand<PaymentBatchDto>;

/// <summary>Rà soát A1: dòng chi của lô (số tiền chi ở lô này, kết quả từng người).</summary>
[RequirePermission(PayrollPermissions.PaymentManage)]
public sealed record ListPaymentBatchLinesQuery(Guid BatchId) : IQuery<IReadOnlyList<PaymentBatchLineViewDto>>;

/// <summary>Danh sách chi của lô (mã, tên nhân viên, số tiền chi ở lô) dạng CSV – ghi Audit_Log.</summary>
[RequirePermission(PayrollPermissions.PaymentManage)]
public sealed record ExportPaymentBatchQuery(Guid BatchId) : IQuery<byte[]>;

/// <summary>Ghi kết quả: <paramref name="UnpaidEmployeeIds"/> rỗng = đã chi đủ; còn người chưa nhận = chi một phần.</summary>
[RequirePermission(PayrollPermissions.PaymentManage)]
public sealed record ReconcilePaymentBatchCommand(Guid BatchId, byte[] RowVersion, IReadOnlyList<Guid> UnpaidEmployeeIds, string? Note) : ICommand<PaymentBatchDto>;

[RequirePermission(PayrollPermissions.PaymentManage)]
public sealed record CancelPaymentBatchCommand(Guid BatchId, byte[] RowVersion) : ICommand<PaymentBatchDto>;

internal sealed class CreatePayrollAdjustmentValidator : AbstractValidator<CreatePayrollAdjustmentCommand>
{
    public CreatePayrollAdjustmentValidator() => RuleFor(x => x.Reason).RequiredText(1000);
}

internal sealed class CreatePaymentBatchValidator : AbstractValidator<CreatePaymentBatchCommand>
{
    public CreatePaymentBatchValidator() => RuleFor(x => x.Number).RequiredText(50);
}

internal sealed class AdjustmentAndPaymentHandlers(
    IPayrollDbContext db,
    ICurrentUser currentUser,
    PayAccess access,
    IHumanResourceModuleApi humanResource,
    IWorkflowModuleApi workflow,
    TimeProvider clock) :
    IQueryHandler<ListPayrollAdjustmentsQuery, IReadOnlyList<PayrollAdjustmentViewDto>>,
    ICommandHandler<CreatePayrollAdjustmentCommand, PayrollAdjustmentDto>,
    ICommandHandler<SubmitPayrollAdjustmentCommand, WorkflowInstanceDto>,
    IQueryHandler<ListPaymentBatchesQuery, IReadOnlyList<PaymentBatchDto>>,
    ICommandHandler<CreatePaymentBatchCommand, PaymentBatchDto>,
    IQueryHandler<ListPaymentBatchLinesQuery, IReadOnlyList<PaymentBatchLineViewDto>>,
    IQueryHandler<ExportPaymentBatchQuery, byte[]>,
    ICommandHandler<ReconcilePaymentBatchCommand, PaymentBatchDto>,
    ICommandHandler<CancelPaymentBatchCommand, PaymentBatchDto>
{
    public async Task<Result<IReadOnlyList<PayrollAdjustmentViewDto>>> Handle(ListPayrollAdjustmentsQuery query, CancellationToken cancellationToken)
    {
        var allowed = await access.EmployeesAsync(PayrollPermissions.LineRead, cancellationToken);
        var items = await (from a in db.PayrollAdjustments.AsNoTracking()
                           join l in db.PayrollLines.AsNoTracking() on a.PayrollLineId equals l.Id
                           where l.PayrollPeriodId == query.PeriodId && (allowed == null || allowed.Contains(l.EmployeeId))
                           orderby a.CreatedAt
                           select a).Select(PayrollAdjustmentMappings.Projection).ToListAsync(cancellationToken);
        var pending = await workflow.GetPendingResourceIdsAsync(AdjustmentWorkflow.Type, items.Select(a => a.Id).ToList(), cancellationToken);
        // Lý do điều chỉnh tự sinh (C7 – thực lĩnh âm) lưu dạng đa ngôn ngữ (ADR-0013).
        return Result.Success<IReadOnlyList<PayrollAdjustmentViewDto>>(items
            .Select(a => PayrollAdjustmentViewDto.From(a with { Reason = LocalizedText.Render(a.Reason)! }, pending.Contains(a.Id))).ToList());
    }

    public async Task<Result<PayrollAdjustmentDto>> Handle(CreatePayrollAdjustmentCommand command, CancellationToken cancellationToken)
    {
        var line = await db.PayrollLines.AsNoTracking().FirstOrDefaultAsync(l => l.Id == command.PayrollLineId, cancellationToken);
        if (line is null || !await access.CanAccessAsync(PayrollPermissions.AdjustmentCreate, line.EmployeeId, cancellationToken))
            return CommonErrors.NotFound(nameof(PayrollLine));
        var period = await db.PayrollPeriods.AsNoTracking().FirstAsync(p => p.Id == line.PayrollPeriodId, cancellationToken);
        if (!period.IsApproved) return PayrollErrors.PeriodNotApproved; // kỳ nháp: sửa đầu vào và tính lại

        var adjustment = PayrollAdjustment.Create(currentUser.CompanyId, line.Id, command.Amount, command.Reason);
        db.PayrollAdjustments.Add(adjustment);
        await db.SaveChangesAsync(cancellationToken);
        return adjustment.ToDto();
    }

    public async Task<Result<WorkflowInstanceDto>> Handle(SubmitPayrollAdjustmentCommand command, CancellationToken cancellationToken)
    {
        var employee = await (from a in db.PayrollAdjustments join l in db.PayrollLines on a.PayrollLineId equals l.Id where a.Id == command.Id
                              select (Guid?)l.EmployeeId).FirstOrDefaultAsync(cancellationToken);
        if (employee is null || !await access.CanAccessAsync(PayrollPermissions.AdjustmentSubmit, employee.Value, cancellationToken))
            return CommonErrors.NotFound(nameof(PayrollAdjustment));
        return await workflow.SubmitAsync(AdjustmentWorkflow.Type, command.Id, cancellationToken);
    }

    public async Task<Result<IReadOnlyList<PaymentBatchDto>>> Handle(ListPaymentBatchesQuery query, CancellationToken cancellationToken)
    {
        var companyWide = await access.RequireCompanyWideAsync(PayrollPermissions.PaymentManage, cancellationToken);
        if (companyWide.IsFailure) return companyWide.Error;
        var items = await db.PaymentBatches.AsNoTracking().Where(b => b.PayrollPeriodId == query.PeriodId).OrderBy(b => b.CreatedAt)
            .Select(PaymentBatchMappings.Projection).ToListAsync(cancellationToken);
        return Result.Success<IReadOnlyList<PaymentBatchDto>>(items);
    }

    public async Task<Result<PaymentBatchDto>> Handle(CreatePaymentBatchCommand command, CancellationToken cancellationToken)
    {
        var companyWide = await access.RequireCompanyWideAsync(PayrollPermissions.PaymentManage, cancellationToken);
        if (companyWide.IsFailure) return companyWide.Error;
        var period = await db.PayrollPeriods.FirstOrDefaultAsync(p => p.Id == command.PeriodId, cancellationToken);
        if (period is null) return CommonErrors.NotFound(nameof(PayrollPeriod));
        if (await db.PaymentBatches.AnyAsync(b => b.PayrollPeriodId == period.Id && b.Status == PaymentBatchStatus.Requested, cancellationToken))
            return PayrollErrors.BatchOpen;
        period.PaymentRequested();

        // Rà soát A1: lô chỉ gồm phần thực lĩnh dương CHƯA chi của từng dòng lương (người đã chi ở lô trước – kể cả đối soát tay hoặc qua lệnh ngân hàng
        // – không có trong lô bổ sung); tổng các lô của một dòng không vượt thực lĩnh (PaymentBatchLine.Create kiểm). Thực lĩnh âm không chi (C7).
        var lines = await db.PayrollLines.Where(l => l.PayrollPeriodId == period.Id && l.NetAmount > 0).ToListAsync(cancellationToken);
        var paid = await PaymentLedger.PaidByLineAsync(db, period.Id, cancellationToken);
        var batch = PaymentBatch.Create(currentUser.CompanyId, period.Id, command.Number);
        db.PaymentBatches.Add(batch);
        var batchLines = lines.Select(l => (Line: l, Paid: paid.GetValueOrDefault(l.Id))).Where(x => x.Line.NetAmount - x.Paid > 0)
            .Select(x => PaymentBatchLine.Create(currentUser.CompanyId, batch.Id, x.Line, x.Line.NetAmount - x.Paid, x.Paid)).ToList();
        if (batchLines.Count == 0) return PayrollErrors.BatchNothingToPay;
        db.PaymentBatchLines.AddRange(batchLines);
        batch.RequestFinance(); // C5: đề nghị chi nháp bên FIN qua Outbox, cùng transaction
        db.LockForUpdate(period);
        await db.SaveChangesAsync(cancellationToken);
        return batch.ToDto();
    }

    public async Task<Result<IReadOnlyList<PaymentBatchLineViewDto>>> Handle(ListPaymentBatchLinesQuery query, CancellationToken cancellationToken)
    {
        var companyWide = await access.RequireCompanyWideAsync(PayrollPermissions.PaymentManage, cancellationToken);
        if (companyWide.IsFailure) return companyWide.Error;
        var lines = await db.PaymentBatchLines.AsNoTracking().Where(l => l.PaymentBatchId == query.BatchId).ToListAsync(cancellationToken);
        var contacts = (await humanResource.GetEmployeeContactsAsync(lines.Select(l => l.EmployeeId).Distinct().ToList(), DateOnly.MinValue, cancellationToken))
            .ToDictionary(c => c.EmployeeId);
        return Result.Success<IReadOnlyList<PaymentBatchLineViewDto>>(lines
            .Select(l => new PaymentBatchLineViewDto(l.Id, l.PaymentBatchId, l.PayrollLineId, l.EmployeeId, contacts.GetValueOrDefault(l.EmployeeId)?.Code,
                contacts.GetValueOrDefault(l.EmployeeId)?.Name, l.Amount, l.Status.ToString()))
            .OrderBy(l => l.EmployeeCode, StringComparer.Ordinal).ToList());
    }

    public async Task<Result<byte[]>> Handle(ExportPaymentBatchQuery query, CancellationToken cancellationToken)
    {
        var companyWide = await access.RequireCompanyWideAsync(PayrollPermissions.PaymentManage, cancellationToken);
        if (companyWide.IsFailure) return companyWide.Error;
        var batch = await db.PaymentBatches.AsNoTracking().FirstOrDefaultAsync(b => b.Id == query.BatchId, cancellationToken);
        if (batch is null) return CommonErrors.NotFound(nameof(PaymentBatch));
        // Rà soát A1: danh sách = dòng chi của lô (phần chưa chi ở lô trước), không phải mọi dòng lương của kỳ.
        var lines = await db.PaymentBatchLines.AsNoTracking()
            .Where(l => l.PaymentBatchId == batch.Id && l.Status != PaymentBatchLineStatus.Cancelled).ToListAsync(cancellationToken);
        var contacts = (await humanResource.GetEmployeeContactsAsync(lines.Select(l => l.EmployeeId).ToList(), DateOnly.MinValue, cancellationToken))
            .ToDictionary(c => c.EmployeeId);
        db.RecordAccess("Payment_Batch", batch.Id, "Export", new { batch.Number, rows = lines.Count, total = lines.Sum(l => l.Amount) });
        await db.SaveChangesAsync(cancellationToken);
        return Csv.Write(new[] { new[] { "Payment_Batch_Number", "Employee_ID", "Employee_Code", "Employee_Name", "Payment_Batch_Line_Amount" } }
            .Concat(lines.OrderBy(l => contacts.GetValueOrDefault(l.EmployeeId)?.Code).Select(l => new[]
            {
                batch.Number, l.EmployeeId.ToString(), contacts.GetValueOrDefault(l.EmployeeId)?.Code, contacts.GetValueOrDefault(l.EmployeeId)?.Name,
                l.Amount.ToString("0.####", CultureInfo.InvariantCulture),
            })));
    }

    public async Task<Result<PaymentBatchDto>> Handle(ReconcilePaymentBatchCommand command, CancellationToken cancellationToken)
    {
        var companyWide = await access.RequireCompanyWideAsync(PayrollPermissions.PaymentManage, cancellationToken);
        if (companyWide.IsFailure) return companyWide.Error;
        var batch = await db.PaymentBatches.FirstOrDefaultAsync(b => b.Id == command.BatchId, cancellationToken);
        if (batch is null) return CommonErrors.NotFound(nameof(PaymentBatch));
        var version = db.CheckAndTrackVersion(batch, command.RowVersion);
        if (version.IsFailure) return version.Error;
        if (!batch.IsOpen) return PayrollErrors.BatchNotRequested;
        // Rà soát A2: còn lệnh ngân hàng chờ duyệt / chưa rõ kết quả → ghi kết quả tay có thể làm chi trùng – đối soát với ngân hàng trước (409).
        if (await PaymentLedger.HasOpenBankOrderAsync(db, batch.Id, cancellationToken)) return PayrollErrors.BatchBankOrdersOpen;
        var period = await db.PayrollPeriods.FirstAsync(p => p.Id == batch.PayrollPeriodId, cancellationToken);

        // Rà soát A1: kết quả theo từng dòng chi. Người ngân hàng đã báo chi thành công luôn ghi đã chi (không để lô sau chi lại).
        var bankPaid = await PaymentLedger.BankPaidEmployeesAsync(db, [batch.Id], cancellationToken);
        var unpaid = command.UnpaidEmployeeIds.ToHashSet();
        var lines = await db.PaymentBatchLines.Where(l => l.PaymentBatchId == batch.Id && l.Status == PaymentBatchLineStatus.Pending)
            .ToListAsync(cancellationToken);
        foreach (var line in lines)
            if (unpaid.Contains(line.EmployeeId) && !bankPaid.Contains(line.EmployeeId)) line.MarkUnpaid();
            else line.MarkPaid();
        var batchFullyPaid = lines.All(l => l.Status == PaymentBatchLineStatus.Paid);
        batch.Reconcile(batchFullyPaid, clock.GetUtcNow());
        period.PaymentResult(await PaymentLedger.PeriodFullyPaidAsync(db, period.Id, lines, cancellationToken)); // A4: chỉ khi kỳ đã duyệt / đang chi
        db.RecordAccess("Payment_Batch", batch.Id, "Reconcile", new
        {
            batch.Number, fullyPaid = batchFullyPaid, unpaid = lines.Where(l => l.Status == PaymentBatchLineStatus.Unpaid).Select(l => l.EmployeeId),
            note = command.Note,
        });
        await db.SaveChangesAsync(cancellationToken);
        return batch.ToDto();
    }

    public async Task<Result<PaymentBatchDto>> Handle(CancelPaymentBatchCommand command, CancellationToken cancellationToken)
    {
        var companyWide = await access.RequireCompanyWideAsync(PayrollPermissions.PaymentManage, cancellationToken); // A2: như lập/ghi kết quả lô
        if (companyWide.IsFailure) return companyWide.Error;
        var batch = await db.PaymentBatches.FirstOrDefaultAsync(b => b.Id == command.BatchId, cancellationToken);
        if (batch is null) return CommonErrors.NotFound(nameof(PaymentBatch));
        var version = db.CheckAndTrackVersion(batch, command.RowVersion);
        if (version.IsFailure) return version.Error;
        if (!batch.IsOpen) return PayrollErrors.BatchNotRequested;
        // Rà soát A2: còn lệnh ngân hàng mở (chưa gửi xong, chờ duyệt, Unknown) → không hủy; đã có khoản ngân hàng chi thành công → ghi kết quả, không hủy.
        if (await PaymentLedger.HasOpenBankOrderAsync(db, batch.Id, cancellationToken)) return PayrollErrors.BatchBankOrdersOpen;
        if ((await PaymentLedger.BankPaidEmployeesAsync(db, [batch.Id], cancellationToken)).Count > 0) return PayrollErrors.BatchHasPaidLines;
        batch.Cancel();
        foreach (var line in await db.PaymentBatchLines.Where(l => l.PaymentBatchId == batch.Id && l.Status == PaymentBatchLineStatus.Pending)
                     .ToListAsync(cancellationToken))
            line.Cancel();
        db.RecordAccess("Payment_Batch", batch.Id, "Cancel", new { batch.Number });
        await db.SaveChangesAsync(cancellationToken);
        return batch.ToDto();
    }
}

/// <summary>
/// Sổ chi của kỳ lương (rà soát A1, A2): phần đã chi theo từng dòng lương = tổng dòng chi Paid của các lô; với lô cũ (trước khi có dòng chi) lấy thêm dòng
/// lệnh ngân hàng đã chi – lấy số lớn hơn để không chi trùng.
/// </summary>
internal static class PaymentLedger
{
    public static async Task<Dictionary<Guid, decimal>> PaidByLineAsync(IPayrollDbContext db, Guid periodId, CancellationToken cancellationToken)
    {
        var batchIds = await db.PaymentBatches.AsNoTracking().Where(b => b.PayrollPeriodId == periodId).Select(b => b.Id).ToListAsync(cancellationToken);
        var byLine = (await db.PaymentBatchLines.AsNoTracking()
                .Where(l => batchIds.Contains(l.PaymentBatchId) && l.Status == PaymentBatchLineStatus.Paid)
                .Select(l => new { l.PayrollLineId, l.Amount }).ToListAsync(cancellationToken))
            .GroupBy(l => l.PayrollLineId).ToDictionary(g => g.Key, g => g.Sum(l => l.Amount));
        var byBank = (await (from l in db.BankTransferLines.AsNoTracking()
                             join o in db.BankTransferOrders.AsNoTracking() on l.BankTransferOrderId equals o.Id
                             where batchIds.Contains(o.PaymentBatchId) && l.Status == BankTransferLineStatus.Paid
                             select new { l.EmployeeId, l.Amount }).ToListAsync(cancellationToken))
            .GroupBy(l => l.EmployeeId).ToDictionary(g => g.Key, g => g.Sum(l => l.Amount));
        var lines = await db.PayrollLines.AsNoTracking().Where(l => l.PayrollPeriodId == periodId).Select(l => new { l.Id, l.EmployeeId })
            .ToListAsync(cancellationToken);
        return lines.ToDictionary(l => l.Id, l => Math.Max(byLine.GetValueOrDefault(l.Id), byBank.GetValueOrDefault(l.EmployeeId)));
    }

    /// <summary>Mọi dòng thực lĩnh dương của kỳ đã chi đủ, tính cả kết quả vừa ghi (chưa lưu) của <paramref name="current"/>.</summary>
    public static async Task<bool> PeriodFullyPaidAsync(IPayrollDbContext db, Guid periodId, IReadOnlyCollection<PaymentBatchLine> current,
        CancellationToken cancellationToken)
    {
        var paid = await PaidByLineAsync(db, periodId, cancellationToken);
        var extra = current.Where(l => l.Status == PaymentBatchLineStatus.Paid).GroupBy(l => l.PayrollLineId).ToDictionary(g => g.Key, g => g.Sum(l => l.Amount));
        var payable = await db.PayrollLines.AsNoTracking().Where(l => l.PayrollPeriodId == periodId && l.NetAmount > 0).Select(l => new { l.Id, l.NetAmount })
            .ToListAsync(cancellationToken);
        return payable.All(l => paid.GetValueOrDefault(l.Id) + extra.GetValueOrDefault(l.Id) >= l.NetAmount);
    }

    /// <summary>Lô còn lệnh ngân hàng chưa có kết quả cuối (Prepared, Sending, Pending_Bank_Approval, Unknown).</summary>
    public static Task<bool> HasOpenBankOrderAsync(IPayrollDbContext db, Guid batchId, CancellationToken cancellationToken) =>
        db.BankTransferOrders.AnyAsync(o => o.PaymentBatchId == batchId
                                            && (o.Status == BankTransferOrderStatus.Prepared || o.Status == BankTransferOrderStatus.Sending
                                                || o.Status == BankTransferOrderStatus.Pending_Bank_Approval
                                                || o.Status == BankTransferOrderStatus.Unknown), cancellationToken);

    /// <summary>Nhân viên có dòng "đã chi" trong lệnh ngân hàng của các lô.</summary>
    public static async Task<HashSet<Guid>> BankPaidEmployeesAsync(IPayrollDbContext db, IReadOnlyCollection<Guid> batchIds, CancellationToken cancellationToken) =>
        (await (from l in db.BankTransferLines.AsNoTracking()
                join o in db.BankTransferOrders.AsNoTracking() on l.BankTransferOrderId equals o.Id
                where batchIds.Contains(o.PaymentBatchId) && l.Status == BankTransferLineStatus.Paid
                select l.EmployeeId).ToListAsync(cancellationToken)).ToHashSet();
}

/// <summary>Điều chỉnh là hồ sơ nguồn quy trình duyệt (Resource_Type = "Payroll_Adjustment"). Từ chối → Rejected; duyệt → Approved, chờ kỳ hạch toán.</summary>
internal sealed class AdjustmentWorkflow(IPayrollDbContext db, ILogger<AdjustmentWorkflow> logger) : IWorkflowResourceProvider, IWorkflowOutcomeHandler
{
    public const string Type = "Payroll_Adjustment";

    public string ResourceType => Type;

    public static string VersionOf(PayrollAdjustment a) => a.WorkflowVersion();

    public async Task<Result<WorkflowResourceSnapshot>> GetSnapshotAsync(Guid resourceId, CancellationToken cancellationToken = default)
    {
        var adjustment = await db.PayrollAdjustments.AsNoTracking().FirstOrDefaultAsync(a => a.Id == resourceId, cancellationToken);
        if (adjustment is null) return CommonErrors.NotFound(nameof(PayrollAdjustment));
        if (!adjustment.IsDraft) return PayrollErrors.AdjustmentNotDraft;
        return new WorkflowResourceSnapshot(VersionOf(adjustment), adjustment.CreatedByUserId, Math.Abs(adjustment.Amount));
    }

    public async Task ApplyAsync(WorkflowCompletion completion, CancellationToken cancellationToken = default)
    {
        var adjustment = await db.PayrollAdjustments.FirstOrDefaultAsync(a => a.Id == completion.ResourceId, cancellationToken);
        if (adjustment is null || !adjustment.IsDraft) return;
        if (completion.Outcome == WorkflowOutcome.Rejected) adjustment.Reject();
        else if (completion.Outcome == WorkflowOutcome.Approved && VersionOf(adjustment) == completion.ResourceVersion) adjustment.Approve();
        else
        {
            if (completion.Outcome == WorkflowOutcome.Approved)
                logger.LogWarning("Điều chỉnh {AdjustmentId} đã đổi sau khi trình (quy trình {InstanceId}).", adjustment.Id, completion.InstanceId);
            return;
        }
        await db.SaveChangesAsync(cancellationToken);
    }
}
