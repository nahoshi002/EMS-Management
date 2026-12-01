using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Ems.BuildingBlocks.Application.Errors;
using Ems.BuildingBlocks.Application.Imports;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Paging;
using Ems.BuildingBlocks.Application.Persistence;
using Ems.BuildingBlocks.Application.Security;
using Ems.BuildingBlocks.Application.Validation;
using Ems.Modules.Finance.Application.Requests;
using Ems.Modules.Finance.Contracts;
using Ems.Modules.Finance.Domain;
using Ems.Modules.Platform.Contracts;
using Ems.Modules.Purchase.Contracts;
using Ems.SharedKernel.Results;
using Ems.SharedKernel.Time;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace Ems.Modules.Finance.Application.Payments;

// FR-FIN-003 (thực hiện và đối chiếu), FR-FIN-005 (công nợ, thanh toán từng phần), FR-FIN-006 (trùng), FR-FIN-007 (xuất kế toán),
// FR-FIN-008 (dòng tiền, tuổi nợ), BR-FIN-01, BR-FIN-02, API-FIN-08, API-FIN-09.

[RequirePermission(FinancePermissions.PaymentRead)]
/// <summary>Search: theo số tham chiếu chứng từ thanh toán.</summary>
public sealed record ListPaymentsQuery(PageRequest Page, Guid? FinanceRequestId, PaymentStatus? Status, string? Search = null) : IQuery<PagedResult<PaymentDto>>;

[RequirePermission(FinancePermissions.PaymentRead)]
public sealed record GetPaymentQuery(Guid Id) : IQuery<PaymentDetailDto>;

/// <summary>API-FIN-08: ghi thanh toán thực tế theo đề nghị đã duyệt.</summary>
[RequirePermission(FinancePermissions.PaymentManage)]
public sealed record RecordPaymentCommand(Guid FinanceRequestId, string Reference, decimal Amount, string CurrencyCode, DateTimeOffset OccurredAt,
    string? DuplicateOverrideReason) : ICommand<PaymentDetailDto>;

/// <summary>Đối soát với sao kê/chứng từ ngân hàng (CL04 <c>Payment_Reconcile()</c>).</summary>
[RequirePermission(FinancePermissions.PaymentManage)]
public sealed record ReconcilePaymentCommand(Guid Id, byte[] RowVersion) : ICommand<PaymentDetailDto>;

[RequirePermission(FinancePermissions.PaymentManage)]
public sealed record CancelPaymentCommand(Guid Id, byte[] RowVersion, string Reason) : ICommand<PaymentDetailDto>;

/// <summary>FR-FIN-007: tệp chứng từ cho phần mềm kế toán (thanh toán đã đối soát chưa xuất), mỗi dòng một mã tham chiếu duy nhất.</summary>
[RequirePermission(FinancePermissions.AccountingExport)]
public sealed record ExportAccountingCommand : ICommand<AccountingExportFile>;

public sealed record AccountingExportFile(byte[] Content, int Exported, int Skipped);

/// <summary>API-FIN-09.</summary>
[RequirePermission(FinancePermissions.DebtRead)]
/// <summary>Search: theo mã/tên/mã số thuế đối tác.</summary>
/// <param name="Overdue">Còn mở/thanh toán một phần và quá hạn – thẻ trang chủ FIN.Debts_Overdue.</param>
public sealed record ListDebtsQuery(PageRequest Page, Guid? PartnerId, DebtType? Type, DebtStatus? Status, string? Search = null, bool Overdue = false)
    : IQuery<PagedResult<DebtBalanceDto>>;

[RequirePermission(FinancePermissions.DebtRead)]
public sealed record ListDebtSettlementsQuery(Guid DebtId) : IQuery<IReadOnlyList<DebtSettlementDto>>;

[RequirePermission(FinancePermissions.ReportRead)]
public sealed record GetDebtAgingQuery(DateOnly? AsOf) : IQuery<DebtAgingDto>;

[RequirePermission(FinancePermissions.ReportRead)]
public sealed record GetCashFlowQuery(DateOnly From, DateOnly To) : IQuery<CashFlowDto>;

internal sealed class RecordPaymentValidator : AbstractValidator<RecordPaymentCommand>
{
    public RecordPaymentValidator()
    {
        RuleFor(x => x.FinanceRequestId).RequiredId();
        RuleFor(x => x.Reference).RequiredText(100);
        RuleFor(x => x.Amount).GreaterThan(0);
        RuleFor(x => x.DuplicateOverrideReason).MaximumLength(1000);
    }
}

internal sealed class CancelPaymentValidator : AbstractValidator<CancelPaymentCommand>
{
    public CancelPaymentValidator() => RuleFor(x => x.Reason).RequiredText(1000);
}

internal sealed class GetCashFlowValidator : AbstractValidator<GetCashFlowQuery>
{
    public GetCashFlowValidator()
    {
        RuleFor(x => x.To).GreaterThanOrEqualTo(x => x.From).WithMessage(_ => Texts.T("Đến ngày không được trước từ ngày."));
        RuleFor(x => x).Must(x => x.To.DayNumber - x.From.DayNumber <= 366 * 3).WithName("To").WithMessage(_ => Texts.T("Tối đa 3 năm mỗi lần."));
    }
}

internal sealed class PaymentHandlers(
    IFinanceDbContext db,
    ICurrentUser currentUser,
    FinAccess access,
    BudgetLedger ledger,
    IPermissionService permissions,
    IPurchaseModuleApi purchase,
    IIntegrationLedger integration,
    TimeProvider clock) :
    IQueryHandler<ListPaymentsQuery, PagedResult<PaymentDto>>,
    IQueryHandler<GetPaymentQuery, PaymentDetailDto>,
    ICommandHandler<RecordPaymentCommand, PaymentDetailDto>,
    ICommandHandler<ReconcilePaymentCommand, PaymentDetailDto>,
    ICommandHandler<CancelPaymentCommand, PaymentDetailDto>,
    ICommandHandler<ExportAccountingCommand, AccountingExportFile>,
    IQueryHandler<ListDebtsQuery, PagedResult<DebtBalanceDto>>,
    IQueryHandler<ListDebtSettlementsQuery, IReadOnlyList<DebtSettlementDto>>,
    IQueryHandler<GetDebtAgingQuery, DebtAgingDto>,
    IQueryHandler<GetCashFlowQuery, CashFlowDto>
{
    /// <summary>Hệ thống đích trong sổ tích hợp (Integration_Message) – phần mềm kế toán, nhận qua tệp tới khi chốt NV-05.</summary>
    public const string AccountingSystem = "ACCOUNTING";

    private static readonly SortMap<Payment> PaymentSort = new SortMap<Payment>().Add("occurredAt", p => p.OccurredAt).Add("amount", p => p.Amount)
        .Default("-occurredAt");

    private static readonly SortMap<Debt> DebtSort = new SortMap<Debt>().Add("dueDate", d => d.DueDate).Add("amount", d => d.Amount).Default("dueDate");

    public async Task<Result<PagedResult<PaymentDto>>> Handle(ListPaymentsQuery query, CancellationToken cancellationToken)
    {
        var scope = await access.RequestsAsync(FinancePermissions.PaymentRead, cancellationToken);
        var ids = scope?.EmployeeIds.ToList();
        var me = currentUser.UserId;
        return await db.Payments.AsNoTracking()
            .WhereIf(!string.IsNullOrWhiteSpace(query.Search), p => p.Reference.Contains(query.Search!.Trim()))
            .WhereIf(scope is not null, p => db.FinanceRequests.Any(r => r.Id == p.FinanceRequestId
                && (r.CreatedByUserId == me || (r.EmployeeId != null && ids!.Contains(r.EmployeeId.Value)))))
            .WhereIf(query.FinanceRequestId is not null, p => p.FinanceRequestId == query.FinanceRequestId)
            .WhereIf(query.Status is not null, p => p.Status == query.Status)
            .ToPageAsync(query.Page, PaymentSort, PaymentMappings.Projection, cancellationToken);
    }

    public async Task<Result<PaymentDetailDto>> Handle(GetPaymentQuery query, CancellationToken cancellationToken)
    {
        var payment = await db.Payments.AsNoTracking().FirstOrDefaultAsync(p => p.Id == query.Id, cancellationToken);
        if (payment is null || !await CanSeeAsync(FinancePermissions.PaymentRead, payment, cancellationToken)) return CommonErrors.NotFound(nameof(Payment));
        return await DetailAsync(payment, cancellationToken);
    }

    public async Task<Result<PaymentDetailDto>> Handle(RecordPaymentCommand command, CancellationToken cancellationToken)
    {
        var request = await db.FinanceRequests.FirstOrDefaultAsync(r => r.Id == command.FinanceRequestId, cancellationToken);
        if (request is null || !await access.CanAccessRequestAsync(FinancePermissions.PaymentManage, request, cancellationToken))
            return CommonErrors.NotFound(nameof(FinanceRequest));
        if (!request.IsPayable) return FinanceErrors.RequestNotPayable; // được duyệt mới chi; duyệt chưa phải đã chi (FR-FIN-003)
        if (!string.Equals(request.CurrencyCode, Money.Currency(command.CurrencyCode), StringComparison.Ordinal)) return FinanceErrors.CurrencyMismatch;
        var paidBefore = await PaidAsync(request.Id, cancellationToken);
        if (paidBefore + command.Amount > request.Amount) return FinanceErrors.PaymentExceedsRequest; // BR-FIN-02

        // FR-FIN-006: cùng mã giao dịch, số tiền và tiền tệ của thanh toán còn hiệu lực → báo trùng trước khi ghi.
        var reference = command.Reference.Trim();
        var normalized = reference.ToUpperInvariant();
        var duplicates = await db.Payments.AsNoTracking()
            .Where(p => p.Reference.ToUpper() == normalized && p.Amount == command.Amount && p.CurrencyCode == request.CurrencyCode && p.Status != PaymentStatus.Cancelled)
            .Select(p => p.Id).Take(5).ToListAsync(cancellationToken);
        if (duplicates.Count > 0)
        {
            if (string.IsNullOrWhiteSpace(command.DuplicateOverrideReason)) return FinanceErrors.DuplicateSuspected(Texts.T("thanh toán"), duplicates);
            if (!await permissions.HasPermissionAsync(FinancePermissions.DuplicateOverride, cancellationToken)) return FinanceErrors.OverrideNotAllowed;
        }

        var payment = Payment.Create(currentUser.CompanyId, request.Id, request.PartnerId, reference, command.Amount, request.CurrencyCode,
            command.OccurredAt);
        db.Payments.Add(payment);
        request.ApplyPaid(paidBefore + payment.Amount);
        if (await ReservationOfAsync(request.Id, cancellationToken) is { } reservation)
        {
            reservation.Consume(payment.Amount); // thực hiện chi giải phóng phần cam kết tương ứng (BR-FIN-01)
            await ledger.LockLineAsync(reservation.BudgetLineId, cancellationToken);
        }
        if (await DebtOfAsync(request.Id, cancellationToken) is { } debt)
        {
            var settled = await SettledAsync(debt.Id, cancellationToken);
            db.DebtSettlements.Add(DebtSettlement.Create(currentUser.CompanyId, debt.Id, payment.Id, payment.Amount));
            debt.UpdateBalance(settled + payment.Amount); // FR-FIN-005: thanh toán từng phần cập nhật số dư
        }
        if (duplicates.Count > 0)
            db.RecordAccess("Payment", payment.Id, "Duplicate_Override", new { duplicates, reason = command.DuplicateOverrideReason });
        // Hai thanh toán song song cùng đề nghị không cùng vượt số đề nghị (BR-FIN-02): luôn ghi Row_Version đề nghị, lệnh sau → 412.
        db.LockForUpdate(request);
        await db.SaveChangesAsync(cancellationToken);
        return await DetailAsync(payment, cancellationToken);
    }

    public async Task<Result<PaymentDetailDto>> Handle(ReconcilePaymentCommand command, CancellationToken cancellationToken)
    {
        var payment = await db.Payments.FirstOrDefaultAsync(p => p.Id == command.Id, cancellationToken);
        if (payment is null || !await CanSeeAsync(FinancePermissions.PaymentManage, payment, cancellationToken)) return CommonErrors.NotFound(nameof(Payment));
        var version = db.CheckAndTrackVersion(payment, command.RowVersion);
        if (version.IsFailure) return version.Error;
        payment.Reconcile();
        await db.SaveChangesAsync(cancellationToken);
        return await DetailAsync(payment, cancellationToken);
    }

    public async Task<Result<PaymentDetailDto>> Handle(CancelPaymentCommand command, CancellationToken cancellationToken)
    {
        var payment = await db.Payments.FirstOrDefaultAsync(p => p.Id == command.Id, cancellationToken);
        if (payment is null || !await CanSeeAsync(FinancePermissions.PaymentManage, payment, cancellationToken)) return CommonErrors.NotFound(nameof(Payment));
        var version = db.CheckAndTrackVersion(payment, command.RowVersion);
        if (version.IsFailure) return version.Error;
        payment.Cancel();

        if (payment.FinanceRequestId is { } requestId)
        {
            var request = await db.FinanceRequests.FirstAsync(r => r.Id == requestId, cancellationToken);
            request.ApplyPaid(await PaidAsync(requestId, cancellationToken) - payment.Amount);
            if (await ReservationOfAsync(requestId, cancellationToken) is { } reservation)
            {
                reservation.Unconsume(payment.Amount);
                await ledger.LockLineAsync(reservation.BudgetLineId, cancellationToken);
            }
        }
        // Phân bổ chỉ thêm: ghi dòng âm đối ứng cho từng công nợ đã phân bổ từ thanh toán này.
        var allocations = await db.DebtSettlements.Where(s => s.PaymentId == payment.Id).GroupBy(s => s.DebtId)
            .Select(g => new { g.Key, Sum = g.Sum(s => s.Amount) }).ToListAsync(cancellationToken);
        foreach (var allocation in allocations.Where(a => a.Sum != 0))
        {
            var debt = await db.Debts.FirstAsync(d => d.Id == allocation.Key, cancellationToken);
            db.DebtSettlements.Add(DebtSettlement.Create(currentUser.CompanyId, debt.Id, payment.Id, -allocation.Sum));
            debt.UpdateBalance(await SettledAsync(debt.Id, cancellationToken) - allocation.Sum);
        }
        db.RecordAccess("Payment", payment.Id, "Cancel", new { reason = command.Reason });
        await db.SaveChangesAsync(cancellationToken);
        return await DetailAsync(payment, cancellationToken);
    }

    public async Task<Result<AccountingExportFile>> Handle(ExportAccountingCommand command, CancellationToken cancellationToken)
    {
        if (!await access.IsCompanyWideAsync(FinancePermissions.AccountingExport, cancellationToken)) return FinAccess.CompanyScopeRequired;
        var payments = await db.Payments.AsNoTracking().Where(p => p.Status == PaymentStatus.Reconciled).OrderBy(p => p.OccurredAt).Take(5000)
            .ToListAsync(cancellationToken);
        var requestIds = payments.Select(p => p.FinanceRequestId).OfType<Guid>().ToList();
        var requests = await db.FinanceRequests.AsNoTracking().Where(r => requestIds.Contains(r.Id)).ToDictionaryAsync(r => r.Id, cancellationToken);
        var partners = await purchase.GetPartnersAsync(payments.Select(p => p.PartnerId).OfType<Guid>().Distinct().ToList(), cancellationToken);

        // Sổ tích hợp ghi NGOÀI transaction nghiệp vụ: đã xuất thành công thì không xuất lần hai (FR-FIN-007, BR-INT-01);
        // tin nhắn cần đối soát thì bỏ qua tới khi người vận hành cho xuất lại.
        var rows = new List<(Guid MessageId, string?[] Line)>();
        var skipped = 0;
        foreach (var payment in payments)
        {
            var request = payment.FinanceRequestId is { } id ? requests.GetValueOrDefault(id) : null;
            var line = new[]
            {
                $"EMS-PAY-{payment.Id:N}", payment.Id.ToString(), payment.Reference, Direction(request), Amount(payment.Amount), payment.CurrencyCode,
                EmsTime.ToLocalDate(payment.OccurredAt).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), request?.Id.ToString(),
                request?.Type.ToString(), payment.PartnerId is { } p ? partners.GetValueOrDefault(p)?.Code : null, request?.EmployeeId?.ToString(),
            };
            var ticket = await integration.BeginOutboundAsync(AccountingSystem, $"Payment:{payment.Id:N}", Hash(line), cancellationToken);
            if (ticket.IsFailure || ticket.Value.AlreadyProcessed)
            {
                if (ticket.IsFailure) skipped++;
                continue;
            }
            rows.Add((ticket.Value.MessageId, line));
        }
        var content = Csv.Write(new[]
            {
                new[] { "Accounting_Reference", "Payment_ID", "Payment_Reference", "Direction", "Payment_Amount", "Payment_Currency_Code",
                    "Payment_Date", "Finance_Request_ID", "Finance_Request_Type", "Partner_Code", "Employee_ID" },
            }
            .Concat(rows.Select(r => r.Line)));
        foreach (var row in rows)
            await integration.CompleteOutboundAsync(row.MessageId, OutboundOutcome.Succeeded, "Đã đưa vào tệp xuất kế toán", cancellationToken);
        db.RecordAccess("Payment", null, "Accounting_Export", new { exported = rows.Count, skipped });
        await db.SaveChangesAsync(cancellationToken);
        return new AccountingExportFile(content, rows.Count, skipped);
    }

    public async Task<Result<PagedResult<DebtBalanceDto>>> Handle(ListDebtsQuery query, CancellationToken cancellationToken)
    {
        if (!await access.IsCompanyWideAsync(FinancePermissions.DebtRead, cancellationToken)) return FinAccess.CompanyScopeRequired;
        var partners = string.IsNullOrWhiteSpace(query.Search) ? null : await purchase.FindPartnerIdsAsync(query.Search, 500, cancellationToken);
        var today = clock.GetLocalToday();
        var page = await db.Debts.AsNoTracking()
            .WhereIf(query.Overdue, d => (d.Status == DebtStatus.Open || d.Status == DebtStatus.Partially_Settled) && d.DueDate < today)
            .WhereIf(partners is not null, d => partners!.Contains(d.PartnerId))
            .WhereIf(query.PartnerId is not null, d => d.PartnerId == query.PartnerId)
            .WhereIf(query.Type is not null, d => d.Type == query.Type)
            .WhereIf(query.Status is not null, d => d.Status == query.Status)
            .ToPageAsync(query.Page, DebtSort, DebtMappings.Projection, cancellationToken);
        if (page.IsFailure) return page.Error;
        var ids = page.Value.Items.Select(d => d.Id).ToList();
        var settled = await SettledByDebtAsync(ids, cancellationToken);
        return new PagedResult<DebtBalanceDto>(page.Value.Items.Select(d =>
            {
                var s = settled.GetValueOrDefault(d.Id);
                var balance = d.Status == nameof(DebtStatus.Cancelled) ? 0 : d.Amount - s;
                return new DebtBalanceDto(d, s, balance, balance > 0 && d.DueDate < today ? today.DayNumber - d.DueDate.DayNumber : 0);
            }).ToList(),
            page.Value.PageNumber, page.Value.PageSize, page.Value.TotalCount) { Fields = page.Value.Fields };
    }

    public async Task<Result<IReadOnlyList<DebtSettlementDto>>> Handle(ListDebtSettlementsQuery query, CancellationToken cancellationToken)
    {
        if (!await access.IsCompanyWideAsync(FinancePermissions.DebtRead, cancellationToken)) return FinAccess.CompanyScopeRequired;
        if (!await db.Debts.AnyAsync(d => d.Id == query.DebtId, cancellationToken)) return CommonErrors.NotFound(nameof(Debt));
        var items = await db.DebtSettlements.AsNoTracking().Where(s => s.DebtId == query.DebtId).OrderBy(s => s.CreatedAt)
            .Select(DebtSettlementMappings.Projection).ToListAsync(cancellationToken);
        return Result.Success<IReadOnlyList<DebtSettlementDto>>(items);
    }

    public async Task<Result<DebtAgingDto>> Handle(GetDebtAgingQuery query, CancellationToken cancellationToken)
    {
        if (!await access.IsCompanyWideAsync(FinancePermissions.ReportRead, cancellationToken)) return FinAccess.CompanyScopeRequired;
        var asOf = query.AsOf ?? clock.GetLocalToday();
        var debts = await db.Debts.AsNoTracking().Where(d => d.Status == DebtStatus.Open || d.Status == DebtStatus.Partially_Settled)
            .ToListAsync(cancellationToken);
        var settled = await SettledByDebtAsync(debts.Select(d => d.Id).ToList(), cancellationToken);
        var rows = debts.GroupBy(d => (d.Type, d.CurrencyCode)).OrderBy(g => g.Key.Type).ThenBy(g => g.Key.CurrencyCode).Select(g =>
        {
            decimal Bucket(int min, int max) => g.Where(d => Overdue(d) >= min && Overdue(d) <= max).Sum(d => d.Amount - settled.GetValueOrDefault(d.Id));
            int Overdue(Debt d) => asOf.DayNumber - d.DueDate.DayNumber;
            var total = g.Sum(d => d.Amount - settled.GetValueOrDefault(d.Id));
            return new DebtAgingRowDto(g.Key.Type.ToString(), g.Key.CurrencyCode, Bucket(int.MinValue, 0), Bucket(1, 30), Bucket(31, 60), Bucket(61, 90),
                Bucket(91, int.MaxValue), total);
        }).ToList();
        return new DebtAgingDto(asOf, ["Debt_Status ∈ {Open, Partially_Settled}; số dư = Debt_Amount − tổng Debt_Settlement"], rows);
    }

    public async Task<Result<CashFlowDto>> Handle(GetCashFlowQuery query, CancellationToken cancellationToken)
    {
        if (!await access.IsCompanyWideAsync(FinancePermissions.ReportRead, cancellationToken)) return FinAccess.CompanyScopeRequired;
        var start = EmsTime.StartOfLocalDayUtc(query.From);
        var end = EmsTime.StartOfLocalDayUtc(query.To.AddDays(1));
        var payments = await (from p in db.Payments.AsNoTracking()
                              join r in db.FinanceRequests.AsNoTracking() on p.FinanceRequestId equals r.Id
                              where p.Status != PaymentStatus.Cancelled && p.OccurredAt >= start && p.OccurredAt < end
                              select new { p.Amount, p.CurrencyCode, p.OccurredAt, r.Type }).ToListAsync(cancellationToken);
        var rows = payments.GroupBy(p => (Month: EmsTime.ToLocalDate(p.OccurredAt).ToString("yyyy-MM", CultureInfo.InvariantCulture), p.CurrencyCode))
            .OrderBy(g => g.Key.Month).ThenBy(g => g.Key.CurrencyCode)
            .Select(g =>
            {
                var inflow = g.Where(p => p.Type == FinanceRequestType.Receipt_Request).Sum(p => p.Amount);
                var outflow = g.Where(p => p.Type != FinanceRequestType.Receipt_Request).Sum(p => p.Amount);
                return new CashFlowRowDto(g.Key.Month, g.Key.CurrencyCode, inflow, outflow, inflow - outflow);
            }).ToList();

        // Dòng tiền dự kiến: đề nghị đã duyệt còn phải chi/thu (FR-FIN-003: duyệt ≠ đã chuyển tiền).
        var open = await db.FinanceRequests.AsNoTracking()
            .Where(r => r.Type != FinanceRequestType.Advance_Settlement
                && (r.Status == FinanceRequestStatus.Approved || r.Status == FinanceRequestStatus.Partially_Paid))
            .Select(r => new
            {
                r.Type, r.CurrencyCode,
                Remaining = r.Amount - db.Payments.Where(p => p.FinanceRequestId == r.Id && p.Status != PaymentStatus.Cancelled).Sum(p => (decimal?)p.Amount) ?? 0,
            }).ToListAsync(cancellationToken);
        var planned = open.GroupBy(r => r.CurrencyCode).OrderBy(g => g.Key).Select(g => new PlannedCashDto(g.Key,
            g.Where(r => r.Type == FinanceRequestType.Receipt_Request).Sum(r => r.Remaining),
            g.Where(r => r.Type != FinanceRequestType.Receipt_Request).Sum(r => r.Remaining))).ToList();
        return new CashFlowDto(query.From, query.To, clock.GetUtcNow(),
            ["Thực tế: Payment_Status ∈ {Recorded, Reconciled} theo Payment_Occurred_At (giờ VN)",
             "Dự kiến: Finance_Request_Status ∈ {Approved, Partially_Paid}, phần chưa thanh toán"], rows, planned);
    }

    private static string Direction(FinanceRequest? request) => request is { IsOutflow: false } ? "In" : "Out";

    private static string Amount(decimal value) => value.ToString("0.####", CultureInfo.InvariantCulture);

    private static string Hash(string?[] line) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join("\u001f", line))));

    private async Task<bool> CanSeeAsync(string permission, Payment payment, CancellationToken cancellationToken)
    {
        if (await access.RequestsAsync(permission, cancellationToken) is not { } scope) return true;
        if (payment.FinanceRequestId is not { } id) return false;
        var request = await db.FinanceRequests.AsNoTracking().FirstOrDefaultAsync(r => r.Id == id, cancellationToken);
        return request is not null && scope.Allows(request);
    }

    private Task<decimal> PaidAsync(Guid requestId, CancellationToken cancellationToken) =>
        db.Payments.Where(p => p.FinanceRequestId == requestId && p.Status != PaymentStatus.Cancelled).SumAsync(p => p.Amount, cancellationToken);

    private Task<decimal> SettledAsync(Guid debtId, CancellationToken cancellationToken) =>
        db.DebtSettlements.Where(s => s.DebtId == debtId).SumAsync(s => s.Amount, cancellationToken);

    private Task<Dictionary<Guid, decimal>> SettledByDebtAsync(IReadOnlyCollection<Guid> debtIds, CancellationToken cancellationToken) =>
        db.DebtSettlements.AsNoTracking().Where(s => debtIds.Contains(s.DebtId)).GroupBy(s => s.DebtId)
            .Select(g => new { g.Key, Sum = g.Sum(s => s.Amount) }).ToDictionaryAsync(x => x.Key, x => x.Sum, cancellationToken);

    private Task<BudgetReservation?> ReservationOfAsync(Guid requestId, CancellationToken cancellationToken) =>
        db.BudgetReservations.FirstOrDefaultAsync(r => r.SourceType == BudgetReservation.FinanceRequestSource && r.SourceId == requestId, cancellationToken);

    private Task<Debt?> DebtOfAsync(Guid requestId, CancellationToken cancellationToken) =>
        db.Debts.FirstOrDefaultAsync(d => d.SourceType == FinanceRequestWorkflow.Type && d.SourceId == requestId && d.Status != DebtStatus.Cancelled,
            cancellationToken);

    private async Task<PaymentDetailDto> DetailAsync(Payment payment, CancellationToken cancellationToken)
    {
        var request = payment.FinanceRequestId is { } id ? await db.FinanceRequests.AsNoTracking().FirstOrDefaultAsync(r => r.Id == id, cancellationToken) : null;
        var settlements = await db.DebtSettlements.AsNoTracking().Where(s => s.PaymentId == payment.Id).OrderBy(s => s.CreatedAt)
            .Select(DebtSettlementMappings.Projection).ToListAsync(cancellationToken);
        return new PaymentDetailDto(payment.ToDto(), Direction(request), settlements);
    }
}
