using Ems.BuildingBlocks.Application.Errors;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Paging;
using Ems.BuildingBlocks.Application.Persistence;
using Ems.BuildingBlocks.Application.Security;
using Ems.BuildingBlocks.Application.Validation;
using Ems.BuildingBlocks.Application.Workflow;
using Ems.Modules.Finance.Contracts;
using Ems.Modules.Finance.Domain;
using Ems.Modules.HumanResource.Contracts;
using Ems.Modules.Platform.Contracts;
using Ems.Modules.Purchase.Contracts;
using Ems.SharedKernel.Results;
using Ems.SharedKernel.Time;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Ems.Modules.Finance.Application.Requests;

// FR-FIN-003 (lập đề nghị, duyệt, thực hiện, đối chiếu), FR-FIN-004 (tạm ứng, hạn hoàn, quyết toán), FR-FIN-006 (kiểm tra trùng),
// FR-FIN-002 (giữ ngân sách khi lập khoản chi), API-FIN-07.

[RequirePermission(FinancePermissions.RequestRead)]
/// <summary>Search: theo mã/họ tên nhân viên hoặc mã/tên đối tác của đề nghị.</summary>
/// <param name="Unpaid">Đã duyệt hoặc chi một phần – thẻ trang chủ FIN.Requests_Unpaid.</param>
public sealed record ListFinanceRequestsQuery(PageRequest Page, FinanceRequestType? Type, FinanceRequestStatus? Status, Guid? EmployeeId, Guid? PartnerId,
    string? Search = null, bool Unpaid = false)
    : IQuery<PagedResult<FinanceRequestDto>>;

[RequirePermission(FinancePermissions.RequestRead)]
public sealed record GetFinanceRequestQuery(Guid Id) : IQuery<FinanceRequestDetailDto>;

[RequirePermission(FinancePermissions.RequestCreate)]
public sealed record CreateFinanceRequestCommand(string Type, Guid? EmployeeId, Guid? PartnerId, decimal Amount, string CurrencyCode, DateOnly? DueDate,
    Guid? BudgetLineId, string? DuplicateOverrideReason) : ICommand<FinanceRequestDetailDto>;

[RequirePermission(FinancePermissions.RequestCreate)]
public sealed record UpdateFinanceRequestCommand(Guid Id, byte[] RowVersion, Guid? EmployeeId, Guid? PartnerId, decimal Amount, string CurrencyCode,
    DateOnly? DueDate) : ICommand<FinanceRequestDetailDto>;

[RequirePermission(FinancePermissions.RequestSubmit)]
public sealed record SubmitFinanceRequestCommand(Guid Id) : ICommand<WorkflowInstanceDto>;

/// <summary>Hủy đề nghị nháp hoặc đã duyệt mà chưa chi: giải phóng cam kết ngân sách, hủy công nợ chưa phân bổ.</summary>
[RequirePermission(FinancePermissions.RequestCreate)]
public sealed record CancelFinanceRequestCommand(Guid Id, byte[] RowVersion) : ICommand<FinanceRequestDetailDto>;

/// <summary>FR-FIN-004: số còn phải thu/phải trả của nhân viên sau tạm ứng, quyết toán, hoàn ứng một phần.</summary>
[RequirePermission(FinancePermissions.RequestRead)]
public sealed record GetAdvanceBalanceQuery(Guid EmployeeId) : IQuery<IReadOnlyList<AdvanceBalanceDto>>;

internal sealed class CreateFinanceRequestValidator : AbstractValidator<CreateFinanceRequestCommand>
{
    public CreateFinanceRequestValidator()
    {
        RuleFor(x => x.Type).Must(t => Enum.TryParse<FinanceRequestType>(t, true, out _))
            .WithMessage(_ => Texts.F("Loại đề nghị: {0}.", string.Join(", ", Enum.GetNames<FinanceRequestType>())));
        RuleFor(x => x.Amount).GreaterThan(0);
        RuleFor(x => x.DuplicateOverrideReason).MaximumLength(1000);
    }
}

internal sealed class FinanceRequestHandlers(
    IFinanceDbContext db,
    ICurrentUser currentUser,
    FinAccess access,
    BudgetLedger ledger,
    IPermissionService permissions,
    IHumanResourceModuleApi humanResource,
    IPurchaseModuleApi purchase,
    IWorkflowModuleApi workflow,
    TimeProvider clock) :
    IQueryHandler<ListFinanceRequestsQuery, PagedResult<FinanceRequestDto>>,
    IQueryHandler<GetFinanceRequestQuery, FinanceRequestDetailDto>,
    ICommandHandler<CreateFinanceRequestCommand, FinanceRequestDetailDto>,
    ICommandHandler<UpdateFinanceRequestCommand, FinanceRequestDetailDto>,
    ICommandHandler<SubmitFinanceRequestCommand, WorkflowInstanceDto>,
    ICommandHandler<CancelFinanceRequestCommand, FinanceRequestDetailDto>,
    IQueryHandler<GetAdvanceBalanceQuery, IReadOnlyList<AdvanceBalanceDto>>
{
    private static readonly SortMap<FinanceRequest> Sort = new SortMap<FinanceRequest>().Add("createdAt", r => r.CreatedAt)
        .Add("dueDate", r => r.DueDate).Add("amount", r => r.Amount).Default("-createdAt");

    public async Task<Result<PagedResult<FinanceRequestDto>>> Handle(ListFinanceRequestsQuery query, CancellationToken cancellationToken)
    {
        var scope = await access.RequestsAsync(FinancePermissions.RequestRead, cancellationToken);
        var ids = scope?.EmployeeIds.ToList();
        var me = currentUser.UserId;
        var search = query.Search?.Trim();
        var people = string.IsNullOrEmpty(search) ? null : await humanResource.FindEmployeeIdsAsync(search, 500, cancellationToken);
        var partners = string.IsNullOrEmpty(search) ? null : await purchase.FindPartnerIdsAsync(search, 500, cancellationToken);
        return await db.FinanceRequests.AsNoTracking()
            .WhereIf(query.Unpaid, r => r.Status == FinanceRequestStatus.Approved || r.Status == FinanceRequestStatus.Partially_Paid)
            .WhereIf(people is not null, r => (r.EmployeeId != null && people!.Contains(r.EmployeeId.Value))
                || (r.PartnerId != null && partners!.Contains(r.PartnerId.Value)))
            .WhereIf(scope is not null, r => r.CreatedByUserId == me || (r.EmployeeId != null && ids!.Contains(r.EmployeeId.Value)))
            .WhereIf(query.Type is not null, r => r.Type == query.Type)
            .WhereIf(query.Status is not null, r => r.Status == query.Status)
            .WhereIf(query.EmployeeId is not null, r => r.EmployeeId == query.EmployeeId)
            .WhereIf(query.PartnerId is not null, r => r.PartnerId == query.PartnerId)
            .ToPageAsync(query.Page, Sort, FinanceRequestMappings.Projection, cancellationToken);
    }

    public async Task<Result<FinanceRequestDetailDto>> Handle(GetFinanceRequestQuery query, CancellationToken cancellationToken)
    {
        var request = await db.FinanceRequests.AsNoTracking().FirstOrDefaultAsync(r => r.Id == query.Id, cancellationToken);
        if (request is null || !await access.CanAccessRequestAsync(FinancePermissions.RequestRead, request, cancellationToken))
            return CommonErrors.NotFound(nameof(FinanceRequest));
        return await DetailAsync(request, cancellationToken);
    }

    public async Task<Result<FinanceRequestDetailDto>> Handle(CreateFinanceRequestCommand command, CancellationToken cancellationToken)
    {
        var type = Enum.Parse<FinanceRequestType>(command.Type, true);
        var payee = await CheckPayeeAsync(command.EmployeeId, command.PartnerId, cancellationToken);
        if (payee.IsFailure) return payee.Error;
        var request = FinanceRequest.Create(currentUser.CompanyId, type, command.EmployeeId, command.PartnerId, command.Amount, command.CurrencyCode,
            command.DueDate);
        if (command.BudgetLineId is not null && !request.UsesBudget) return FinanceErrors.BudgetOnlyForSpending;

        // FR-FIN-006: cùng loại, cùng đối tượng, cùng số tiền và tiền tệ, chưa bị từ chối/hủy → báo trùng trước khi lập.
        var duplicates = await db.FinanceRequests.AsNoTracking()
            .Where(r => r.Type == request.Type && r.EmployeeId == request.EmployeeId && r.PartnerId == request.PartnerId && r.Amount == request.Amount
                && r.CurrencyCode == request.CurrencyCode && r.Status != FinanceRequestStatus.Rejected && r.Status != FinanceRequestStatus.Cancelled)
            .Select(r => r.Id).Take(5).ToListAsync(cancellationToken);
        var duplicate = await DuplicateGateAsync(Texts.T("đề nghị"), duplicates, command.DuplicateOverrideReason, cancellationToken);
        if (duplicate.IsFailure) return duplicate.Error;

        db.FinanceRequests.Add(request);
        if (command.BudgetLineId is { } lineId)
        {
            var reserved = await ledger.ReserveAsync(currentUser.CompanyId, lineId, BudgetReservation.FinanceRequestSource, request.Id, request.Amount,
                request.CurrencyCode, cancellationToken);
            if (reserved.IsFailure) return reserved.Error;
        }
        if (duplicates.Count > 0)
            db.RecordAccess("Finance_Request", request.Id, "Duplicate_Override", new { duplicates, reason = command.DuplicateOverrideReason });
        var saved = await ledger.SaveAsync(cancellationToken);
        if (saved.IsFailure) return saved.Error;
        return await DetailAsync(request, cancellationToken);
    }

    public async Task<Result<FinanceRequestDetailDto>> Handle(UpdateFinanceRequestCommand command, CancellationToken cancellationToken)
    {
        var request = await db.FinanceRequests.FirstOrDefaultAsync(r => r.Id == command.Id, cancellationToken);
        if (request is null || !await access.CanAccessRequestAsync(FinancePermissions.RequestCreate, request, cancellationToken))
            return CommonErrors.NotFound(nameof(FinanceRequest));
        var version = db.CheckAndTrackVersion(request, command.RowVersion);
        if (version.IsFailure) return version.Error;
        if (!request.IsDraft) return FinanceErrors.RequestNotDraft;
        if (await FromInvoiceAsync(request, cancellationToken)) return FinanceErrors.RequestFromInvoice; // khớp hóa đơn đã đối chiếu (BR-PUR-01)
        if (request.IsFromPayroll) return FinanceErrors.RequestFromPayroll; // C5: khớp lô chi lương
        var payee = await CheckPayeeAsync(command.EmployeeId, command.PartnerId, cancellationToken);
        if (payee.IsFailure) return payee.Error;

        request.Update(command.EmployeeId, command.PartnerId, command.Amount, command.CurrencyCode, command.DueDate);
        if (await ReservationOfAsync(request.Id, cancellationToken) is { } reservation)
        {
            var changed = await ledger.ChangeAsync(reservation, request.Amount, request.CurrencyCode, cancellationToken);
            if (changed.IsFailure) return changed.Error;
        }
        var saved = await ledger.SaveAsync(cancellationToken);
        if (saved.IsFailure) return saved.Error;
        return await DetailAsync(request, cancellationToken);
    }

    public async Task<Result<WorkflowInstanceDto>> Handle(SubmitFinanceRequestCommand command, CancellationToken cancellationToken)
    {
        var request = await db.FinanceRequests.AsNoTracking().FirstOrDefaultAsync(r => r.Id == command.Id, cancellationToken);
        if (request is null || !await access.CanAccessRequestAsync(FinancePermissions.RequestSubmit, request, cancellationToken))
            return CommonErrors.NotFound(nameof(FinanceRequest));
        return await workflow.SubmitAsync(FinanceRequestWorkflow.Type, request.Id, cancellationToken);
    }

    public async Task<Result<FinanceRequestDetailDto>> Handle(CancelFinanceRequestCommand command, CancellationToken cancellationToken)
    {
        var request = await db.FinanceRequests.FirstOrDefaultAsync(r => r.Id == command.Id, cancellationToken);
        if (request is null || !await access.CanAccessRequestAsync(FinancePermissions.RequestCreate, request, cancellationToken))
            return CommonErrors.NotFound(nameof(FinanceRequest));
        var version = db.CheckAndTrackVersion(request, command.RowVersion);
        if (version.IsFailure) return version.Error;

        if (await FromInvoiceAsync(request, cancellationToken)) return FinanceErrors.RequestFromInvoice;
        var paid = await db.Payments.Where(p => p.FinanceRequestId == request.Id && p.Status != PaymentStatus.Cancelled).SumAsync(p => p.Amount, cancellationToken);
        request.Cancel(paid);
        if (await ReservationOfAsync(request.Id, cancellationToken) is { } reservation)
        {
            reservation.Cancel();
            await ledger.LockLineAsync(reservation.BudgetLineId, cancellationToken);
        }
        foreach (var debt in await db.Debts.Where(d => d.SourceType == FinanceRequestWorkflow.Type && d.SourceId == request.Id && d.Status != DebtStatus.Cancelled)
                     .ToListAsync(cancellationToken))
            debt.Cancel(await db.DebtSettlements.Where(s => s.DebtId == debt.Id).SumAsync(s => s.Amount, cancellationToken));
        await db.SaveChangesAsync(cancellationToken);
        return await DetailAsync(request, cancellationToken);
    }

    public async Task<Result<IReadOnlyList<AdvanceBalanceDto>>> Handle(GetAdvanceBalanceQuery query, CancellationToken cancellationToken)
    {
        if (!await access.CanActForEmployeeAsync(FinancePermissions.RequestRead, query.EmployeeId, cancellationToken))
            return CommonErrors.NotFound("Employee");
        var result = await AdvanceBalances.ComputeAsync(db, query.EmployeeId, clock.GetLocalToday(), clock.GetUtcNow(), cancellationToken);
        return Result.Success<IReadOnlyList<AdvanceBalanceDto>>(result);
    }

    /// <summary>Đề nghị chi do PUR lập từ hóa đơn đã đối chiếu (mã suy ra từ hóa đơn + dòng ngân sách) – PUR là nguồn xác định.</summary>
    private async Task<bool> FromInvoiceAsync(FinanceRequest request, CancellationToken cancellationToken) =>
        request.Type == FinanceRequestType.Payment_Request && request.PartnerId is { } partner
        && await purchase.FindInvoicePayableAsync(request.Id, partner, cancellationToken) is not null;

    private async Task<Result> CheckPayeeAsync(Guid? employeeId, Guid? partnerId, CancellationToken cancellationToken)
    {
        if (employeeId is { } employee && employee != Guid.Empty)
        {
            if (!await humanResource.EmployeeExistsAsync(employee, cancellationToken)
                || !await access.CanActForEmployeeAsync(FinancePermissions.RequestCreate, employee, cancellationToken))
                return CommonErrors.NotFound("Employee");
        }
        if (partnerId is { } partner && partner != Guid.Empty
            && (!(await purchase.GetPartnersAsync([partner], cancellationToken)).TryGetValue(partner, out var info) || !info.IsActive))
            return FinanceErrors.PartnerNotUsable;
        return Result.Success();
    }

    private async Task<Result> DuplicateGateAsync(string what, IReadOnlyList<Guid> duplicates, string? reason, CancellationToken cancellationToken)
    {
        if (duplicates.Count == 0) return Result.Success();
        if (string.IsNullOrWhiteSpace(reason)) return FinanceErrors.DuplicateSuspected(what, duplicates);
        return await permissions.HasPermissionAsync(FinancePermissions.DuplicateOverride, cancellationToken)
            ? Result.Success() : FinanceErrors.OverrideNotAllowed;
    }

    private Task<BudgetReservation?> ReservationOfAsync(Guid requestId, CancellationToken cancellationToken) =>
        db.BudgetReservations.FirstOrDefaultAsync(r => r.SourceType == BudgetReservation.FinanceRequestSource && r.SourceId == requestId, cancellationToken);

    private async Task<FinanceRequestDetailDto> DetailAsync(FinanceRequest request, CancellationToken cancellationToken)
    {
        var paid = await db.Payments.AsNoTracking().Where(p => p.FinanceRequestId == request.Id && p.Status != PaymentStatus.Cancelled)
            .SumAsync(p => p.Amount, cancellationToken);
        var reservation = await db.BudgetReservations.AsNoTracking()
            .Where(r => r.SourceType == BudgetReservation.FinanceRequestSource && r.SourceId == request.Id)
            .Select(BudgetReservationMappings.Projection).FirstOrDefaultAsync(cancellationToken);
        var debt = await db.Debts.AsNoTracking().Where(d => d.SourceType == FinanceRequestWorkflow.Type && d.SourceId == request.Id)
            .Select(d => (Guid?)d.Id).FirstOrDefaultAsync(cancellationToken);
        var remaining = request.Type == FinanceRequestType.Advance_Settlement ? 0 : request.Amount - paid;
        return new FinanceRequestDetailDto(request.ToDto(), paid, remaining, reservation, debt);
    }
}

/// <summary>
/// Đề nghị là hồ sơ nguồn quy trình duyệt (Resource_Type = "Finance_Request"). Từ chối → Rejected, giải phóng cam kết ngân sách.
/// Duyệt → Approved (chưa phải đã chuyển tiền – FR-FIN-003); đề nghị chi/thu với đối tác lập khoản phải trả/phải thu (FR-FIN-005).
/// </summary>
internal sealed class FinanceRequestWorkflow(IFinanceDbContext db, BudgetLedger ledger, IPurchaseModuleApi purchase, TimeProvider clock,
    ILogger<FinanceRequestWorkflow> logger)
    : IWorkflowResourceProvider, IWorkflowOutcomeHandler
{
    public const string Type = "Finance_Request";

    public string ResourceType => Type;

    public static string VersionOf(FinanceRequest r) => r.WorkflowVersion();

    public async Task<Result<WorkflowResourceSnapshot>> GetSnapshotAsync(Guid resourceId, CancellationToken cancellationToken = default)
    {
        var request = await db.FinanceRequests.AsNoTracking().FirstOrDefaultAsync(r => r.Id == resourceId, cancellationToken);
        if (request is null) return CommonErrors.NotFound(nameof(FinanceRequest));
        if (!request.IsDraft) return FinanceErrors.RequestNotDraft;
        if (await db.BudgetReservations.AnyAsync(r => r.SourceType == BudgetReservation.FinanceRequestSource && r.SourceId == request.Id
                && r.Status != BudgetReservationStatus.Open,
                cancellationToken))
            return FinanceErrors.ReservationNotOpen;
        // Người lập không tự duyệt cuối (BR-WF-01); số tiền dùng cho điều kiện hạn mức duyệt (NV-02 minAmount).
        return new WorkflowResourceSnapshot(VersionOf(request), request.CreatedByUserId, request.Amount);
    }

    public async Task ApplyAsync(WorkflowCompletion completion, CancellationToken cancellationToken = default)
    {
        var request = await db.FinanceRequests.FirstOrDefaultAsync(r => r.Id == completion.ResourceId, cancellationToken);
        if (request is null || !request.IsDraft) return;
        var reservation = await db.BudgetReservations.FirstOrDefaultAsync(
            r => r.SourceType == BudgetReservation.FinanceRequestSource && r.SourceId == request.Id, cancellationToken);
        if (completion.Outcome == WorkflowOutcome.Rejected)
        {
            // Đề nghị lập từ hóa đơn (chốt 2026-11-12): hóa đơn về PUR (Matched) trước – gọi lại an toàn nếu bước ghi FIN dưới lỗi và được xử lý lại;
            // phần cam kết đã chuyển từ đơn mua quay lại đơn mua.
            var source = request.PartnerId is { } partner ? await purchase.FindInvoicePayableAsync(request.Id, partner, cancellationToken) : null;
            if (source is not null)
            {
                var returned = await purchase.ReturnInvoicePayableAsync(source.InvoiceId, cancellationToken);
                if (returned.IsFailure) throw new InvalidOperationException($"Không trả được hóa đơn {source.InvoiceId} về mua sắm: {returned.Error.Code}");
            }
            request.Reject();
            if (reservation is not null)
            {
                if (source is not null
                    && await db.BudgetReservations.FirstOrDefaultAsync(r => r.SourceType == BudgetReservation.PurchaseOrderSource
                        && r.SourceId == source.PurchaseOrderKey && r.BudgetLineId == reservation.BudgetLineId, cancellationToken) is { } order)
                    order.TransferBack(reservation.OpenAmount);
                reservation.Cancel();
                await ledger.LockLineAsync(reservation.BudgetLineId, cancellationToken);
            }
        }
        else if (completion.Outcome == WorkflowOutcome.Approved && VersionOf(request) == completion.ResourceVersion)
        {
            request.Approve();
            if (request.PartnerId is { } partner && request.Type is FinanceRequestType.Payment_Request or FinanceRequestType.Receipt_Request)
                db.Debts.Add(Debt.Create(request.CompanyId, partner, Type, request.Id,
                    request.Type == FinanceRequestType.Payment_Request ? DebtType.Payable : DebtType.Receivable,
                    request.Amount, request.CurrencyCode, request.DueDate ?? clock.GetLocalToday()));
        }
        else
        {
            if (completion.Outcome == WorkflowOutcome.Approved)
                logger.LogWarning("Đề nghị {RequestId} đã đổi sau khi trình (quy trình {InstanceId}).", request.Id, completion.InstanceId);
            return;
        }
        await db.SaveChangesAsync(cancellationToken);
    }
}

/// <summary>FR-FIN-004: số dư tạm ứng theo nhân viên và tiền tệ (đã chi tạm ứng + hoàn ứng − quyết toán duyệt − thu hoàn). Dùng chung cho API và Contracts.</summary>
internal static class AdvanceBalances
{
    public static async Task<IReadOnlyList<AdvanceBalanceDto>> ComputeAsync(IFinanceDbContext db, Guid employeeId, DateOnly today, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var query = new { EmployeeId = employeeId };
        var requests = await db.FinanceRequests.AsNoTracking().Where(r => r.EmployeeId == query.EmployeeId).ToListAsync(cancellationToken);
        var ids = requests.Select(r => (Guid?)r.Id).ToList();
        var paid = await db.Payments.AsNoTracking().Where(p => ids.Contains(p.FinanceRequestId) && p.Status != PaymentStatus.Cancelled)
            .GroupBy(p => p.FinanceRequestId!.Value).Select(g => new { g.Key, Sum = g.Sum(p => p.Amount) })
            .ToDictionaryAsync(x => x.Key, x => x.Sum, cancellationToken);
        decimal Paid(FinanceRequestType type, string currency) =>
            requests.Where(r => r.Type == type && r.CurrencyCode == currency).Sum(r => paid.GetValueOrDefault(r.Id));

        var result = requests.Select(r => r.CurrencyCode).Distinct().OrderBy(c => c).Select(currency =>
        {
            var advances = Paid(FinanceRequestType.Advance, currency);
            var reimbursed = Paid(FinanceRequestType.Payment_Request, currency);
            var refunds = Paid(FinanceRequestType.Receipt_Request, currency);
            var settled = requests.Where(r => r.Type == FinanceRequestType.Advance_Settlement && r.CurrencyCode == currency
                && r.Status == FinanceRequestStatus.Approved).Sum(r => r.Amount);
            var balance = advances + reimbursed - settled - refunds;
            var overdue = balance > 0
                ? requests.Where(r => r.Type == FinanceRequestType.Advance && r.CurrencyCode == currency && r.DueDate < today
                    && paid.GetValueOrDefault(r.Id) > 0).Select(r => r.Id).ToList()
                : [];
            return new AdvanceBalanceDto(query.EmployeeId, currency, advances, reimbursed, settled, refunds, balance,
                balance > 0 ? "Receivable" : balance < 0 ? "Payable" : "Settled", overdue, now);
        }).ToList();
        return result;
    }
}