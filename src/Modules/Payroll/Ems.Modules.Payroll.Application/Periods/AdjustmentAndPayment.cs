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

/// <summary>Danh sách chi của lô (mã, tên nhân viên, thực lĩnh) dạng CSV – ghi Audit_Log.</summary>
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
        return Result.Success<IReadOnlyList<PayrollAdjustmentViewDto>>(items.Select(a => PayrollAdjustmentViewDto.From(a, pending.Contains(a.Id))).ToList());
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
        var batch = PaymentBatch.Create(currentUser.CompanyId, period.Id, command.Number);
        db.PaymentBatches.Add(batch);
        db.LockForUpdate(period);
        await db.SaveChangesAsync(cancellationToken);
        return batch.ToDto();
    }

    public async Task<Result<byte[]>> Handle(ExportPaymentBatchQuery query, CancellationToken cancellationToken)
    {
        var companyWide = await access.RequireCompanyWideAsync(PayrollPermissions.PaymentManage, cancellationToken);
        if (companyWide.IsFailure) return companyWide.Error;
        var batch = await db.PaymentBatches.AsNoTracking().FirstOrDefaultAsync(b => b.Id == query.BatchId, cancellationToken);
        if (batch is null) return CommonErrors.NotFound(nameof(PaymentBatch));
        var lines = await db.PayrollLines.AsNoTracking().Where(l => l.PayrollPeriodId == batch.PayrollPeriodId && l.NetAmount > 0).ToListAsync(cancellationToken);
        var contacts = (await humanResource.GetEmployeeContactsAsync(lines.Select(l => l.EmployeeId).ToList(), DateOnly.MinValue, cancellationToken))
            .ToDictionary(c => c.EmployeeId);
        db.RecordAccess("Payment_Batch", batch.Id, "Export", new { batch.Number, rows = lines.Count, total = lines.Sum(l => l.NetAmount) });
        await db.SaveChangesAsync(cancellationToken);
        return Csv.Write(new[] { new[] { "Payment_Batch_Number", "Employee_ID", "Employee_Code", "Employee_Name", "Payroll_Line_Net_Amount" } }
            .Concat(lines.OrderBy(l => contacts.GetValueOrDefault(l.EmployeeId)?.Code).Select(l => new[]
            {
                batch.Number, l.EmployeeId.ToString(), contacts.GetValueOrDefault(l.EmployeeId)?.Code, contacts.GetValueOrDefault(l.EmployeeId)?.Name,
                l.NetAmount.ToString("0.####", CultureInfo.InvariantCulture),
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
        var period = await db.PayrollPeriods.FirstAsync(p => p.Id == batch.PayrollPeriodId, cancellationToken);

        var fullyPaid = command.UnpaidEmployeeIds.Count == 0;
        batch.Reconcile(fullyPaid, clock.GetUtcNow());
        period.PaymentResult(fullyPaid);
        // Sổ 06 không có dòng chi tiết của lô: người chưa nhận được ghi Audit_Log làm căn cứ lập lô bổ sung.
        db.RecordAccess("Payment_Batch", batch.Id, "Reconcile", new { batch.Number, fullyPaid, unpaid = command.UnpaidEmployeeIds, note = command.Note });
        await db.SaveChangesAsync(cancellationToken);
        return batch.ToDto();
    }

    public async Task<Result<PaymentBatchDto>> Handle(CancelPaymentBatchCommand command, CancellationToken cancellationToken)
    {
        var batch = await db.PaymentBatches.FirstOrDefaultAsync(b => b.Id == command.BatchId, cancellationToken);
        if (batch is null) return CommonErrors.NotFound(nameof(PaymentBatch));
        var version = db.CheckAndTrackVersion(batch, command.RowVersion);
        if (version.IsFailure) return version.Error;
        batch.Cancel();
        await db.SaveChangesAsync(cancellationToken);
        return batch.ToDto();
    }
}

/// <summary>Điều chỉnh là hồ sơ nguồn quy trình duyệt (Resource_Type = "Payroll_Adjustment"). Từ chối → Rejected; duyệt → Approved, chờ kỳ hạch toán.</summary>
internal sealed class AdjustmentWorkflow(IPayrollDbContext db, ILogger<AdjustmentWorkflow> logger) : IWorkflowResourceProvider, IWorkflowOutcomeHandler
{
    public const string Type = "Payroll_Adjustment";

    public string ResourceType => Type;

    public static string VersionOf(PayrollAdjustment a) => $"{Convert.ToBase64String(a.RowVersion)}|{(a.UpdatedAt ?? a.CreatedAt).UtcTicks}";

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
