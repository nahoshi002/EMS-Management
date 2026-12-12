using System.Security.Cryptography;
using Ems.SharedKernel.Contracts;
using Ems.SharedKernel.Results;

namespace Ems.Modules.Finance.Contracts;

// ---- API cho phân hệ khác (PUR) – gọi chéo chỉ qua Contracts ----

public sealed record BudgetAmount(Guid BudgetLineId, decimal Amount);

/// <summary>Đề nghị chi lập từ hóa đơn nhà cung cấp và tình trạng chi (FR-PUR-008 truy tới khoản thanh toán).</summary>
public sealed record InvoicePayableInfo(Guid FinanceRequestId, Guid BudgetLineId, decimal Amount, string Status, decimal PaidAmount);

/// <summary>
/// Ngân sách và đề nghị chi cho mua sắm (FR-FIN-002, WF03). Mỗi lệnh ghi trong giao dịch riêng của FIN, idempotent theo khóa nguồn;
/// phân hệ gọi tự bù trừ (gọi lại với tổng của trạng thái trước) khi bước của mình thất bại.
/// </summary>
public interface IFinanceModuleApi
{
    /// <summary>FR-HR-007, SQ02: số dư tạm ứng của nhân viên theo tiền tệ (không theo phạm vi quyền FIN – HR hiển thị khoản còn treo khi bàn giao).</summary>
    Task<IReadOnlyList<AdvanceBalanceDto>> GetEmployeeAdvanceBalancesAsync(Guid employeeId, CancellationToken cancellationToken = default);

    /// <summary>Kiểm tra khả dụng, không giữ (nhu cầu mua). <paramref name="currencyCode"/> null = không so tiền tệ.</summary>
    Task<Result> CheckBudgetAsync(IReadOnlyList<BudgetAmount> amounts, string? currencyCode, CancellationToken cancellationToken = default);

    /// <summary>Đặt tổng cam kết của đơn mua theo khoản mục (tăng phải còn khả dụng, giảm không thấp hơn phần đã chuyển hóa đơn).</summary>
    Task<Result> CommitPurchaseOrderAsync(Guid purchaseOrderKey, IReadOnlyList<BudgetAmount> totals, string currencyCode,
        CancellationToken cancellationToken = default);

    /// <summary>Đóng/hủy đơn mua: giải phóng phần cam kết chưa chuyển sang hóa đơn.</summary>
    Task<Result> ReleasePurchaseOrderAsync(Guid purchaseOrderKey, CancellationToken cancellationToken = default);

    /// <summary>
    /// Hóa đơn đã đối chiếu: lập đề nghị chi nháp cho nhà cung cấp theo từng khoản mục, chuyển phần cam kết tương ứng của đơn mua sang đề nghị
    /// (không tính trùng – BR-FIN-01). Gọi lại với cùng hóa đơn không tạo đề nghị thứ hai.
    /// </summary>
    Task<Result<IReadOnlyList<InvoicePayableInfo>>> CreateInvoicePayablesAsync(Guid invoiceId, Guid purchaseOrderKey, Guid partnerId,
        IReadOnlyList<BudgetAmount> amounts, string currencyCode, DateOnly? dueDate, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<InvoicePayableInfo>> GetPayablesAsync(IReadOnlyCollection<Guid> financeRequestIds, CancellationToken cancellationToken = default);

    /// <summary>
    /// FR-PRJ-006: ngân sách gắn dự án (phiên bản hiện hành của từng mã, bỏ bản đã thay thế) với tổng duyệt + điều chỉnh, cam kết mở, đã chi
    /// – mỗi giao dịch FIN đếm một lần theo sổ FIN (BR-FIN-01). Quyền xem do PRJ kiểm tra.
    /// </summary>
    Task<IReadOnlyList<ProjectBudgetFigure>> GetProjectBudgetsAsync(Guid projectId, CancellationToken cancellationToken = default);

    /// <summary>
    /// FR-CRM-005: khoản phải thu (Debt Receivable) của đối tác, số đã thu và còn lại. Phân hệ gọi phải kiểm tra người xem có quyền xem công nợ FIN
    /// (FIN.Debt.Read phạm vi Company) – người không có quyền tài chính không thấy.
    /// </summary>
    Task<IReadOnlyList<PartnerReceivable>> GetPartnerReceivablesAsync(Guid partnerId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Chốt C5 (2026-12-12, SQ03 "Lập đề nghị chi trả"): lô chi lương đã lập → đề nghị chi nháp (Payment_Request, người nhận = nhiều nhân viên theo lô
    /// nên không ghi người nhận). Mã đề nghị suy ra từ mã lô (<see cref="FinanceKeys.PayrollBatchRequestId"/>) – gọi lại không lập đề nghị thứ hai.
    /// Ghi trong transaction riêng của FIN (gọi từ Worker qua Outbox).
    /// </summary>
    Task<Result<Guid>> CreatePayrollPaymentRequestAsync(Guid paymentBatchId, string batchNumber, decimal amount, string currencyCode,
        CancellationToken cancellationToken = default);

    /// <summary>Lô chi lương bị hủy: hủy đề nghị chi lập từ lô nếu còn nháp/đã duyệt chưa chi; đã chi thì giữ nguyên (FIN xử lý). Không có đề nghị → thành công.</summary>
    Task<Result> CancelPayrollPaymentRequestAsync(Guid paymentBatchId, CancellationToken cancellationToken = default);
}

public sealed record PartnerReceivable(Guid DebtId, string SourceType, Guid SourceId, decimal Amount, decimal SettledAmount, decimal Balance,
    string CurrencyCode, DateOnly DueDate, string Status);

public static class FinancePermissionCodes
{
    /// <summary>Quyền xem công nợ (để phân hệ khác quyết định hiển thị khoản phải thu – FR-CRM-005).</summary>
    public const string DebtRead = "FIN.Debt.Read";
}

public sealed record ProjectBudgetFigure(Guid BudgetId, string Code, int VersionNumber, string Status, string CurrencyCode, decimal TotalAmount,
    decimal CommittedAmount, decimal ActualAmount);

public static class FinanceKeys
{
    /// <summary>Mã đề nghị chi của (hóa đơn, khoản mục) – xác định, để chống lập trùng và để PUR truy vết.</summary>
    public static Guid InvoiceRequestId(Guid invoiceId, Guid budgetLineId)
    {
        var bytes = SHA256.HashData([.. invoiceId.ToByteArray(), .. budgetLineId.ToByteArray()])[..16];
        bytes[7] = (byte)((bytes[7] & 0x0F) | 0x80); // phiên bản 8 (tùy biến) theo RFC 9562
        bytes[8] = (byte)((bytes[8] & 0x3F) | 0x80);
        return new Guid(bytes);
    }

    /// <summary>Mã đề nghị chi lập từ lô chi lương (C5) – xác định theo mã lô, để chống lập trùng và để PAY truy vết.</summary>
    public static Guid PayrollBatchRequestId(Guid paymentBatchId)
    {
        var bytes = SHA256.HashData([.. "PAY-BATCH:"u8.ToArray(), .. paymentBatchId.ToByteArray()])[..16];
        bytes[7] = (byte)((bytes[7] & 0x0F) | 0x80);
        bytes[8] = (byte)((bytes[8] & 0x3F) | 0x80);
        return new Guid(bytes);
    }
}

// ---- Ngân sách (FR-FIN-001, 002, 008) ----

public sealed record BudgetLineInput(string CategoryCode, decimal ApprovedAmount, decimal AdjustmentAmount);

/// <summary>API-FIN-02. <paramref name="ProjectId"/>: dự án đang thực hiện (PRJ); giữ nguyên qua các phiên bản điều chỉnh.</summary>
public sealed record CreateBudgetRequest(string Code, Guid? DepartmentId, Guid? ProjectId, DateOnly StartDate, DateOnly EndDate, string CurrencyCode,
    IReadOnlyList<BudgetLineInput> Lines);

/// <summary>API-FIN-04. Bản điều chỉnh: chỉ đổi <c>AdjustmentAmount</c> và thêm khoản mục mới (số duyệt gốc = 0); phạm vi, kỳ, tiền tệ bị bỏ qua.</summary>
public sealed record UpdateBudgetRequest(Guid? DepartmentId, DateOnly StartDate, DateOnly EndDate, string CurrencyCode, IReadOnlyList<BudgetLineInput> Lines);

/// <summary>Số liệu khoản mục: gốc, điều chỉnh, cam kết mở, đã chi, khả dụng (BR-FIN-01).</summary>
public sealed record BudgetLineFigureDto(Guid Id, string CategoryCode, decimal ApprovedAmount, decimal AdjustmentAmount, decimal TotalAmount,
    decimal CommittedAmount, decimal ActualAmount, decimal AvailableAmount);

public sealed record BudgetDetailDto(BudgetDto Budget, IReadOnlyList<BudgetLineFigureDto> Lines) : IVersionedDto
{
    public string RowVersion => Budget.RowVersion;
}

/// <summary>Chứng từ nguồn của cam kết – để tổng hợp truy được về giao dịch gốc (FR-FIN-008).</summary>
public sealed record ReservationSourceDto(Guid ReservationId, string SourceType, Guid SourceId, decimal Amount, decimal ReleasedAmount, string Status,
    decimal PaidAmount);

public sealed record BudgetReportRowDto(Guid BudgetId, string BudgetCode, int VersionNumber, Guid? DepartmentId, string? DepartmentName,
    DateOnly StartDate, DateOnly EndDate, string CurrencyCode, string CategoryCode, decimal ApprovedAmount, decimal AdjustmentAmount,
    decimal TotalAmount, decimal CommittedAmount, decimal ActualAmount, decimal AvailableAmount, IReadOnlyList<ReservationSourceDto> Sources);

/// <summary>API-FIN-06: ngân sách so với thực hiện. Ghi rõ thời điểm và trạng thái được tính (FR-FIN-008).</summary>
public sealed record BudgetReportDto(DateTimeOffset AsOf, IReadOnlyList<string> CountedStatuses, IReadOnlyList<BudgetReportRowDto> Rows);

// ---- Đề nghị thu chi, tạm ứng (FR-FIN-003, 004, 006) ----

/// <summary>
/// API-FIN-07. <paramref name="BudgetLineId"/>: giữ ngân sách cho khoản chi (409 khi vượt khả dụng).
/// <paramref name="DuplicateOverrideReason"/>: lý do bỏ qua cảnh báo trùng (cần quyền FIN.Duplicate.Override – FR-FIN-006).
/// </summary>
public sealed record CreateFinanceRequestRequest(string Type, Guid? EmployeeId, Guid? PartnerId, decimal Amount, string CurrencyCode, DateOnly? DueDate,
    Guid? BudgetLineId, string? DuplicateOverrideReason);

public sealed record UpdateFinanceRequestRequest(Guid? EmployeeId, Guid? PartnerId, decimal Amount, string CurrencyCode, DateOnly? DueDate);

public sealed record FinanceRequestDetailDto(FinanceRequestDto Request, decimal PaidAmount, decimal RemainingAmount, BudgetReservationDto? Reservation,
    Guid? DebtId) : IVersionedDto
{
    public string RowVersion => Request.RowVersion;
}

/// <summary>
/// Số dư tạm ứng của nhân viên theo tiền tệ (FR-FIN-004): đã tạm ứng + đã chi hoàn cho nhân viên − chi phí quyết toán được duyệt − tiền hoàn lại.
/// <c>Balance</c> &gt; 0 = nhân viên còn phải hoàn (phải thu); &lt; 0 = công ty còn phải trả.
/// </summary>
public sealed record AdvanceBalanceDto(Guid EmployeeId, string CurrencyCode, decimal AdvancesPaid, decimal ReimbursementsPaid, decimal SettlementsApproved,
    decimal RefundsReceived, decimal Balance, string Position, IReadOnlyList<Guid> OverdueAdvanceIds, DateTimeOffset AsOf);

// ---- Thanh toán, công nợ (FR-FIN-003, 005, 007) ----

/// <summary>
/// API-FIN-08 ghi thanh toán thực tế theo đề nghị đã duyệt: đối tác lấy từ đề nghị, công nợ của đề nghị được phân bổ tự động
/// (thanh toán gộp nhiều công nợ làm khi có nguồn công nợ khác, vd hóa đơn PUR).
/// </summary>
public sealed record RecordPaymentRequest(Guid FinanceRequestId, string Reference, decimal Amount, string CurrencyCode, DateTimeOffset OccurredAt,
    string? DuplicateOverrideReason);

public sealed record CancelPaymentRequest(string Reason);

/// <summary><paramref name="Direction"/> = In | Out.</summary>
public sealed record PaymentDetailDto(PaymentDto Payment, string Direction, IReadOnlyList<DebtSettlementDto> Settlements) : IVersionedDto
{
    public string RowVersion => Payment.RowVersion;
}

public sealed record DebtBalanceDto(DebtDto Debt, decimal SettledAmount, decimal Balance, int DaysOverdue) : IVersionedDto
{
    public string RowVersion => Debt.RowVersion;
}

// ---- Báo cáo quản trị (FR-FIN-008) ----

public sealed record CashFlowRowDto(string Month, string CurrencyCode, decimal Inflow, decimal Outflow, decimal Net);

/// <summary>Đề nghị đã duyệt chưa chi/thu hết (dòng tiền dự kiến) theo tiền tệ.</summary>
public sealed record PlannedCashDto(string CurrencyCode, decimal PlannedInflow, decimal PlannedOutflow);

public sealed record CashFlowDto(DateOnly From, DateOnly To, DateTimeOffset AsOf, IReadOnlyList<string> CountedStatuses, IReadOnlyList<CashFlowRowDto> Rows,
    IReadOnlyList<PlannedCashDto> Planned);

public sealed record DebtAgingRowDto(string Type, string CurrencyCode, decimal NotDue, decimal Days1To30, decimal Days31To60, decimal Days61To90,
    decimal Over90, decimal Total);

public sealed record DebtAgingDto(DateOnly AsOf, IReadOnlyList<string> CountedStatuses, IReadOnlyList<DebtAgingRowDto> Rows);
