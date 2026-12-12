using System.Text.RegularExpressions;
using Ems.SharedKernel.Domain;
using Ems.SharedKernel.Results;

namespace Ems.Modules.Finance.Domain;

/// <summary>
/// Ngân sách theo kỳ và phạm vi (FR-FIN-001). <code>Draft ─(SYS duyệt)→ Active ─→ Superseded | Closed</code>
/// Điều chỉnh = phiên bản mới cùng mã (Budget_Version_Number + 1) chỉ đổi số điều chỉnh theo khoản mục; duyệt xong bản cũ Superseded và
/// cam kết chuyển sang dòng cùng khoản mục của bản mới (chốt 2026-11-11). Kỳ ngân sách [Start_Date, End_Date] tính cả ngày cuối.
/// </summary>
public sealed partial class Budget
{
    public static Budget Create(Guid companyId, string code, int versionNumber, Guid? departmentId, DateOnly startDate, DateOnly endDate,
        string currencyCode, Guid? projectId = null)
    {
        Guard.Against(endDate < startDate, FinanceErrors.BudgetPeriodInvalid);
        return new Budget
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            Code = Guard.Required(code, "code", 30),
            VersionNumber = versionNumber,
            DepartmentId = departmentId,
            ProjectId = projectId, // FR-FIN-001 ngân sách theo dự án; không đổi qua các phiên bản điều chỉnh

            StartDate = startDate,
            EndDate = endDate,
            CurrencyCode = Money.Currency(currencyCode),
            Status = BudgetStatus.Draft,
        };
    }

    public bool IsDraft => Status == BudgetStatus.Draft;

    public bool IsRevision => VersionNumber > 1;

    /// <summary>Ngày thuộc kỳ ngân sách (cả ngày cuối).</summary>
    public bool Covers(DateOnly date) => StartDate <= date && date <= EndDate;

    /// <summary>Sửa đầu mục của bản nháp gốc; bản điều chỉnh giữ nguyên phạm vi, kỳ và tiền tệ của bản trước.</summary>
    public void Update(Guid? departmentId, DateOnly startDate, DateOnly endDate, string currencyCode)
    {
        Guard.Against(!IsDraft, FinanceErrors.BudgetNotDraft);
        Guard.Against(IsRevision, FinanceErrors.RevisionHeaderFixed);
        Guard.Against(endDate < startDate, FinanceErrors.BudgetPeriodInvalid);
        DepartmentId = departmentId;
        StartDate = startDate;
        EndDate = endDate;
        CurrencyCode = Money.Currency(currencyCode);
    }

    public void Activate()
    {
        Guard.Against(!IsDraft, FinanceErrors.BudgetNotDraft);
        Status = BudgetStatus.Active;
    }

    public void Supersede()
    {
        Guard.Against(Status != BudgetStatus.Active, FinanceErrors.BudgetNotActive);
        Status = BudgetStatus.Superseded;
    }

    public void Close()
    {
        Guard.Against(Status != BudgetStatus.Active, FinanceErrors.BudgetNotActive);
        Status = BudgetStatus.Closed;
    }
}

/// <summary>Khoản mục ngân sách: số được duyệt (gốc) và số điều chỉnh được duyệt – báo cáo tách riêng hai số (FR-FIN-001).</summary>
public sealed partial class BudgetLine
{
    public static BudgetLine Create(Guid companyId, Guid budgetId, string categoryCode, decimal approvedAmount, decimal adjustmentAmount)
    {
        var line = new BudgetLine
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            BudgetId = Guard.Required(budgetId, "budgetId"),
            CategoryCode = Guard.Required(categoryCode, "categoryCode", 50).ToUpperInvariant(),
        };
        line.SetAmounts(approvedAmount, adjustmentAmount);
        return line;
    }

    /// <summary>Ngân sách duyệt + điều chỉnh.</summary>
    public decimal TotalAmount => ApprovedAmount + AdjustmentAmount;

    public void SetAmounts(decimal approvedAmount, decimal adjustmentAmount)
    {
        Guard.Against(approvedAmount < 0 || approvedAmount + adjustmentAmount < 0, FinanceErrors.BudgetAmountInvalid);
        ApprovedAmount = approvedAmount;
        AdjustmentAmount = adjustmentAmount;
    }
}

/// <summary>
/// Cam kết ngân sách theo chứng từ nguồn (FR-FIN-002, CL04 <c>Budget_Reservation_Release()</c>). Còn mở = Amount − Released_Amount.
/// Thực hiện chi giải phóng phần cam kết tương ứng (BR-FIN-01); hủy/từ chối chứng từ giải phóng toàn bộ phần còn lại.
/// </summary>
public sealed partial class BudgetReservation
{
    public const string FinanceRequestSource = "Finance_Request";

    /// <summary>Cam kết đơn mua: Source_ID = mã phiên bản 1 của đơn mua (ổn định qua các phiên bản), một dòng mỗi khoản mục.</summary>
    public const string PurchaseOrderSource = "Purchase_Order";

    public static BudgetReservation Create(Guid companyId, Guid budgetLineId, string sourceType, Guid sourceId, decimal amount)
    {
        Guard.Against(amount <= 0, FinanceErrors.AmountNotPositive);
        return new BudgetReservation
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            BudgetLineId = Guard.Required(budgetLineId, "budgetLineId"),
            SourceType = Guard.Required(sourceType, "sourceType", 80),
            SourceId = Guard.Required(sourceId, "sourceId"),
            Amount = amount,
            Status = BudgetReservationStatus.Open,
        };
    }

    public bool IsOpen => Status == BudgetReservationStatus.Open;

    /// <summary>Phần cam kết còn giữ.</summary>
    public decimal OpenAmount => IsOpen ? Amount - ReleasedAmount : 0;

    /// <summary>Chứng từ nháp đổi số tiền (chưa thực hiện chi).</summary>
    public void ChangeAmount(decimal amount)
    {
        Guard.Against(!IsOpen || ReleasedAmount != 0, FinanceErrors.ReservationNotOpen);
        Guard.Against(amount <= 0, FinanceErrors.AmountNotPositive);
        Amount = amount;
    }

    /// <summary>Thực hiện chi <paramref name="paid"/>: giải phóng phần cam kết tương ứng (BR-FIN-01).</summary>
    public void Consume(decimal paid)
    {
        Guard.Against(Status == BudgetReservationStatus.Cancelled, FinanceErrors.ReservationNotOpen);
        ReleasedAmount = Math.Min(Amount, ReleasedAmount + paid);
        Status = ReleasedAmount >= Amount ? BudgetReservationStatus.Released : BudgetReservationStatus.Open;
    }

    /// <summary>Hủy thanh toán chưa đối soát: phần đã giải phóng do khoản chi đó quay lại cam kết.</summary>
    public void Unconsume(decimal paid)
    {
        Guard.Against(Status == BudgetReservationStatus.Cancelled, FinanceErrors.ReservationNotOpen);
        ReleasedAmount = Math.Max(0, ReleasedAmount - paid);
        Status = ReleasedAmount >= Amount ? BudgetReservationStatus.Released : BudgetReservationStatus.Open;
    }

    /// <summary>Chứng từ bị từ chối/hủy: giải phóng toàn bộ phần còn mở.</summary>
    public void Cancel()
    {
        if (!IsOpen) return;
        ReleasedAmount = Amount;
        Status = BudgetReservationStatus.Cancelled;
    }

    /// <summary>
    /// Đặt tổng cam kết của chứng từ nguồn (vd đơn mua theo khoản mục, FR-FIN-002): không thấp hơn phần đã giải phóng;
    /// tổng 0 = hủy cam kết chưa dùng.
    /// </summary>
    public void SetTotal(decimal amount)
    {
        Guard.Against(amount < ReleasedAmount, FinanceErrors.CommitmentBelowReleased);
        Amount = amount;
        Status = amount == 0 ? BudgetReservationStatus.Cancelled
            : ReleasedAmount >= amount ? BudgetReservationStatus.Released : BudgetReservationStatus.Open;
    }

    /// <summary>Chuyển phần cam kết sang chứng từ kế tiếp (vd hóa đơn đã đối chiếu → đề nghị chi): giải phóng ở đây, giữ ở chứng từ mới.</summary>
    public decimal TransferOut(decimal amount)
    {
        var moved = Math.Min(amount, OpenAmount);
        ReleasedAmount += moved;
        if (ReleasedAmount >= Amount && Amount > 0) Status = BudgetReservationStatus.Released;
        return moved;
    }

    /// <summary>Đề nghị nhận cam kết bị từ chối: phần đã chuyển đi quay lại cam kết ở đây (không vượt phần đã giải phóng).</summary>
    public decimal TransferBack(decimal amount)
    {
        Guard.Against(Status == BudgetReservationStatus.Cancelled, FinanceErrors.ReservationNotOpen);
        var back = Math.Min(amount, ReleasedAmount);
        ReleasedAmount -= back;
        Status = ReleasedAmount >= Amount && Amount > 0 ? BudgetReservationStatus.Released : BudgetReservationStatus.Open;
        return back;
    }

    /// <summary>Đề nghị lập từ hóa đơn được mở lại: cam kết đã hủy mở lại với số tiền mới (khóa nguồn + khoản mục là duy nhất).</summary>
    public void Reopen(decimal amount)
    {
        Guard.Against(Status != BudgetReservationStatus.Cancelled, FinanceErrors.ReservationNotOpen);
        Guard.Against(amount <= 0, FinanceErrors.AmountNotPositive);
        Amount = amount;
        ReleasedAmount = 0;
        Status = BudgetReservationStatus.Open;
    }

    /// <summary>Phiên bản điều chỉnh có hiệu lực: cam kết chuyển sang dòng cùng khoản mục.</summary>
    public void MoveTo(Guid budgetLineId) => BudgetLineId = Guard.Required(budgetLineId, "budgetLineId");
}

/// <summary>
/// Đề nghị thu/chi, tạm ứng, quyết toán tạm ứng (FR-FIN-003, FR-FIN-004, CL04 <c>Finance_Request_Submit()</c>).
/// <code>Draft ─(SYS duyệt)→ Approved ─thanh toán→ Partially_Paid ─→ Paid ; Draft ─→ Rejected ; Draft|Approved (chưa chi) ─→ Cancelled</code>
/// Được duyệt không đồng nghĩa đã chuyển tiền (FR-FIN-003). Quyết toán tạm ứng không phát sinh thanh toán: chỉ ghi chi phí có chứng từ.
/// </summary>
public sealed partial class FinanceRequest
{
    public static FinanceRequest Create(Guid companyId, FinanceRequestType type, Guid? employeeId, Guid? partnerId, decimal amount,
        string currencyCode, DateOnly? dueDate)
    {
        var request = new FinanceRequest { CompanyId = Guard.Required(companyId, "companyId"), Type = type, Status = FinanceRequestStatus.Draft };
        request.Set(employeeId, partnerId, amount, currencyCode, dueDate);
        return request;
    }

    /// <summary>
    /// Đề nghị chi nháp lập từ hóa đơn nhà cung cấp đã đối chiếu (FR-PUR-006 → WF03 bước 5). Mã định danh suy ra từ (hóa đơn, khoản mục)
    /// để gọi lại không tạo đề nghị thứ hai (sổ 06 không có cột liên kết đề nghị ↔ hóa đơn).
    /// </summary>
    public static FinanceRequest CreateFromInvoice(Guid id, Guid companyId, Guid partnerId, decimal amount, string currencyCode, DateOnly? dueDate)
    {
        var request = Create(companyId, FinanceRequestType.Payment_Request, null, partnerId, amount, currencyCode, dueDate);
        request.Id = Guard.Required(id, "id");
        return request;
    }

    /// <summary>
    /// Chốt C5 (2026-12-12): đề nghị chi nháp lập từ lô chi lương đã lập (SQ03). Người nhận là nhiều nhân viên theo danh sách lô (giữ ở PAY) nên đề nghị
    /// không ghi người nhận – chỉ đường này tạo được đề nghị chi không có người nhận. Mã suy ra từ mã lô (gọi lại không lập lần hai).
    /// </summary>
    public static FinanceRequest CreateFromPayrollBatch(Guid id, Guid companyId, decimal amount, string currencyCode)
    {
        Guard.Against(amount <= 0, FinanceErrors.AmountNotPositive);
        return new FinanceRequest
        {
            Id = Guard.Required(id, "id"),
            CompanyId = Guard.Required(companyId, "companyId"),
            Type = FinanceRequestType.Payment_Request,
            Status = FinanceRequestStatus.Draft,
            Amount = amount,
            CurrencyCode = Money.Currency(currencyCode),
        };
    }

    /// <summary>Đề nghị chi lập từ lô chi lương (C5): đề nghị chi không có người nhận (xem <see cref="CreateFromPayrollBatch"/>).</summary>
    public bool IsFromPayroll => Type == FinanceRequestType.Payment_Request && EmployeeId is null && PartnerId is null;

    public bool IsDraft => Status == FinanceRequestStatus.Draft;

    /// <summary>Đã duyệt, còn nhận thanh toán.</summary>
    public bool IsPayable => Type != FinanceRequestType.Advance_Settlement
        && Status is FinanceRequestStatus.Approved or FinanceRequestStatus.Partially_Paid;

    /// <summary>Tiền ra khỏi công ty (chi, tạm ứng); Receipt_Request là thu.</summary>
    public bool IsOutflow => Type is FinanceRequestType.Payment_Request or FinanceRequestType.Advance;

    /// <summary>Loại có thể giữ ngân sách (khoản chi).</summary>
    public bool UsesBudget => IsOutflow;

    public void Update(Guid? employeeId, Guid? partnerId, decimal amount, string currencyCode, DateOnly? dueDate)
    {
        Guard.Against(!IsDraft, FinanceErrors.RequestNotDraft);
        Set(employeeId, partnerId, amount, currencyCode, dueDate);
    }

    private void Set(Guid? employeeId, Guid? partnerId, decimal amount, string currencyCode, DateOnly? dueDate)
    {
        Guard.Against(amount <= 0, FinanceErrors.AmountNotPositive);
        var employee = employeeId is { } e && e != Guid.Empty ? e : (Guid?)null;
        var partner = partnerId is { } p && p != Guid.Empty ? p : (Guid?)null;
        switch (Type)
        {
            case FinanceRequestType.Advance or FinanceRequestType.Advance_Settlement:
                // FR-FIN-004: tạm ứng theo người nhận (nhân viên) và hạn hoàn.
                Guard.Against(employee is null || partner is not null, FinanceErrors.AdvanceNeedsEmployee);
                Guard.Against(Type == FinanceRequestType.Advance && dueDate is null, FinanceErrors.AdvanceNeedsDueDate);
                break;
            default:
                Guard.Against((employee is null) == (partner is null), FinanceErrors.RequestNeedsOnePayee);
                break;
        }
        EmployeeId = employee;
        PartnerId = partner;
        Amount = amount;
        CurrencyCode = Money.Currency(currencyCode);
        DueDate = dueDate;
    }

    public void Approve() => Move(FinanceRequestStatus.Draft, FinanceRequestStatus.Approved);

    public void Reject() => Move(FinanceRequestStatus.Draft, FinanceRequestStatus.Rejected);

    /// <summary>
    /// PUR đối chiếu lại hóa đơn mà FIN đã từ chối đề nghị (chốt 2026-11-12): cùng mã đề nghị (suy ra từ hóa đơn + dòng ngân sách) mở lại thành nháp
    /// với số tiền mới, phải trình duyệt lại.
    /// </summary>
    public void ReopenFromInvoice(decimal amount)
    {
        Guard.Against(Status != FinanceRequestStatus.Rejected, FinanceErrors.RequestNotDraft);
        Guard.Against(amount <= 0, FinanceErrors.AmountNotPositive);
        Amount = amount;
        Status = FinanceRequestStatus.Draft;
    }

    /// <summary>Hủy khi còn nháp hoặc đã duyệt mà chưa có thanh toán.</summary>
    public void Cancel(decimal paidAmount)
    {
        Guard.Against(Status is not (FinanceRequestStatus.Draft or FinanceRequestStatus.Approved) || paidAmount != 0, FinanceErrors.RequestNotCancellable);
        Status = FinanceRequestStatus.Cancelled;
    }

    /// <summary>Cập nhật theo tổng thanh toán thực tế còn hiệu lực (BR-FIN-02: không vượt số tiền đề nghị).</summary>
    public void ApplyPaid(decimal paidAmount)
    {
        Guard.Against(Status is not (FinanceRequestStatus.Approved or FinanceRequestStatus.Partially_Paid or FinanceRequestStatus.Paid),
            FinanceErrors.RequestNotPayable);
        Guard.Against(paidAmount > Amount, FinanceErrors.PaymentExceedsRequest);
        Status = paidAmount >= Amount ? FinanceRequestStatus.Paid
            : paidAmount > 0 ? FinanceRequestStatus.Partially_Paid : FinanceRequestStatus.Approved;
    }

    private void Move(FinanceRequestStatus from, FinanceRequestStatus to)
    {
        Guard.Against(Status != from, FinanceErrors.RequestNotDraft);
        Status = to;
    }
}

/// <summary>
/// Thanh toán thực tế (API-FIN-08, CL04 <c>Payment_Reconcile()</c>). <code>Recorded ─đối soát→ Reconciled ; Recorded ─→ Cancelled</code>
/// Chiều tiền suy ra từ đề nghị (chi/tạm ứng = ra, thu = vào) hoặc từ loại công nợ được phân bổ.
/// </summary>
public sealed partial class Payment
{
    public static Payment Create(Guid companyId, Guid? financeRequestId, Guid? partnerId, string reference, decimal amount, string currencyCode,
        DateTimeOffset occurredAt)
    {
        Guard.Against(amount <= 0, FinanceErrors.AmountNotPositive);
        return new Payment
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            FinanceRequestId = financeRequestId,
            PartnerId = partnerId,
            Reference = Guard.Required(reference, "reference", 100),
            Amount = amount,
            CurrencyCode = Money.Currency(currencyCode),
            OccurredAt = occurredAt,
            Status = PaymentStatus.Recorded,
        };
    }

    public bool IsEffective => Status != PaymentStatus.Cancelled;

    public void Reconcile()
    {
        Guard.Against(Status != PaymentStatus.Recorded, FinanceErrors.PaymentNotRecorded);
        Status = PaymentStatus.Reconciled;
    }

    /// <summary>Chỉ hủy khi chưa đối soát (đã đối soát/xuất kế toán thì điều chỉnh bằng chứng từ ngược).</summary>
    public void Cancel()
    {
        Guard.Against(Status != PaymentStatus.Recorded, FinanceErrors.PaymentNotRecorded);
        Status = PaymentStatus.Cancelled;
    }
}

/// <summary>Khoản phải thu/phải trả đối tác (FR-FIN-005, CL04 <c>Debt_Update_Balance()</c>). Số dư = Amount − tổng phân bổ.</summary>
public sealed partial class Debt
{
    public static Debt Create(Guid companyId, Guid partnerId, string sourceType, Guid sourceId, DebtType type, decimal amount, string currencyCode,
        DateOnly dueDate)
    {
        Guard.Against(amount <= 0, FinanceErrors.AmountNotPositive);
        return new Debt
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            PartnerId = Guard.Required(partnerId, "partnerId"),
            SourceType = Guard.Required(sourceType, "sourceType", 80),
            SourceId = Guard.Required(sourceId, "sourceId"),
            Type = type,
            Amount = amount,
            CurrencyCode = Money.Currency(currencyCode),
            DueDate = dueDate,
            Status = DebtStatus.Open,
        };
    }

    public bool IsOpen => Status is DebtStatus.Open or DebtStatus.Partially_Settled;

    /// <summary>BR-FIN-02: tổng phân bổ không vượt số tiền công nợ.</summary>
    public void UpdateBalance(decimal settledAmount)
    {
        Guard.Against(Status == DebtStatus.Cancelled, FinanceErrors.DebtNotOpen);
        Guard.Against(settledAmount > Amount || settledAmount < 0, FinanceErrors.SettlementExceedsDebt);
        Status = settledAmount >= Amount ? DebtStatus.Settled : settledAmount > 0 ? DebtStatus.Partially_Settled : DebtStatus.Open;
    }

    public void Cancel(decimal settledAmount)
    {
        Guard.Against(settledAmount != 0 || !IsOpen, FinanceErrors.DebtNotOpen);
        Status = DebtStatus.Cancelled;
    }
}

/// <summary>Phân bổ khoản thu/chi vào công nợ – chỉ thêm (quy tắc 10); hủy thanh toán ghi dòng âm đối ứng.</summary>
public sealed partial class DebtSettlement
{
    public static DebtSettlement Create(Guid companyId, Guid debtId, Guid paymentId, decimal amount)
    {
        Guard.Against(amount == 0, FinanceErrors.AmountNotPositive);
        return new DebtSettlement
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            DebtId = Guard.Required(debtId, "debtId"),
            PaymentId = Guard.Required(paymentId, "paymentId"),
            Amount = amount,
        };
    }
}

/// <summary>Tiền tệ: nhiều mã, KHÔNG quy đổi – giữ và phân bổ chỉ giữa cùng mã, báo cáo cộng theo từng mã (BR-FIN-02, chốt 2026-11-11).</summary>
public static partial class Money
{
    [GeneratedRegex("^[A-Z]{3}$")]
    private static partial Regex CurrencyPattern();

    public static string Currency(string? code)
    {
        var value = code?.Trim().ToUpperInvariant() ?? "";
        Guard.Against(!CurrencyPattern().IsMatch(value), FinanceErrors.CurrencyInvalid);
        return value;
    }
}

public static class FinanceErrors
{
    public static readonly Error CurrencyInvalid = Error.Validation("currencyCode", "Mã tiền tệ gồm 3 chữ cái (vd VND, USD).");

    public static readonly Error AmountNotPositive = Error.Validation("amount", "Số tiền phải lớn hơn 0.");

    public static readonly Error BudgetPeriodInvalid = Error.Validation("endDate", "Ngày kết thúc không được trước ngày bắt đầu.");

    public static readonly Error BudgetAmountInvalid = Error.Validation("lines",
        "Ngân sách duyệt không âm và ngân sách sau điều chỉnh không âm.");

    public static readonly Error BudgetNotDraft = Error.Conflict("FIN_BUDGET_NOT_DRAFT",
        "Ngân sách đã duyệt không sửa trực tiếp: điều chỉnh bằng phiên bản mới (FR-FIN-001).");

    public static readonly Error BudgetNotActive = Error.Conflict("FIN_BUDGET_NOT_ACTIVE", "Ngân sách không ở trạng thái đang dùng.");

    public static readonly Error RevisionHeaderFixed = Error.BusinessRule("FIN_REVISION_HEADER_FIXED",
        "Phiên bản điều chỉnh giữ phạm vi, kỳ, tiền tệ và số duyệt gốc; chỉ đổi số điều chỉnh theo khoản mục.");

    public static readonly Error RevisionOpen = Error.Conflict("FIN_REVISION_OPEN", "Đã có phiên bản điều chỉnh nháp của ngân sách này.");

    public static readonly Error BudgetBelowCommitted = Error.BusinessRule("FIN_BUDGET_BELOW_COMMITTED",
        "Ngân sách sau điều chỉnh thấp hơn phần đã cam kết và đã chi của khoản mục (BR-FIN-01).");

    public static readonly Error BudgetHasOpenReservations = Error.Conflict("FIN_BUDGET_HAS_OPEN_RESERVATIONS",
        "Còn cam kết mở trên ngân sách: hủy hoặc thực hiện chứng từ trước khi đóng.");

    public static readonly Error BudgetNotUsable = Error.BusinessRule("FIN_BUDGET_NOT_USABLE",
        "Khoản mục không thuộc ngân sách đang dùng, ngoài kỳ ngân sách hoặc khác tiền tệ.");

    public static readonly Error BudgetInsufficient = Error.Conflict("FIN_BUDGET_INSUFFICIENT",
        "Vượt ngân sách khả dụng (duyệt + điều chỉnh − cam kết mở − đã chi) – BR-FIN-01, FR-FIN-002.");

    public static readonly Error BudgetChangedConcurrently = Error.Conflict("FIN_BUDGET_CHANGED_CONCURRENTLY",
        "Khoản mục ngân sách vừa được giao dịch khác giữ/giải phóng: không ghi để tránh vượt ngân sách, kiểm tra khả dụng và thử lại (UAT-X-017).");

    public static readonly Error CommitmentBelowReleased = Error.BusinessRule("FIN_COMMITMENT_BELOW_RELEASED",
        "Cam kết mới thấp hơn phần đã chuyển sang hóa đơn/đề nghị chi của khoản mục.");

    public static readonly Error ProjectNotActive = Error.BusinessRule("FIN_PROJECT_NOT_ACTIVE",
        "Dự án chưa được duyệt kế hoạch hoặc đã đóng: không lập ngân sách cho dự án (FR-PRJ-001).");

    public static readonly Error ReservationNotOpen = Error.Conflict("FIN_RESERVATION_NOT_OPEN", "Cam kết ngân sách đã giải phóng hoặc đã hủy.");

    public static readonly Error RequestNotDraft = Error.Conflict("FIN_REQUEST_NOT_DRAFT", "Đề nghị đã trình/xử lý: không sửa.");

    public static readonly Error RequestFromInvoice = Error.Conflict("FIN_REQUEST_FROM_INVOICE",
        "Đề nghị chi lập từ hóa đơn đã đối chiếu (BR-PUR-01): không sửa/hủy ở FIN; từ chối qua quy trình duyệt để trả hóa đơn về mua sắm.");

    /// <summary>Chốt C5: số tiền đề nghị khớp lô chi lương ở PAY – không sửa ở FIN.</summary>
    public static readonly Error RequestFromPayroll = Error.Conflict("FIN_REQUEST_FROM_PAYROLL",
        "Đề nghị chi lập từ lô chi lương: số tiền theo lô chi ở phân hệ lương, không sửa ở tài chính.");

    public static readonly Error RequestNotCancellable = Error.Conflict("FIN_REQUEST_NOT_CANCELLABLE",
        "Chỉ hủy đề nghị nháp hoặc đã duyệt mà chưa có thanh toán.");

    public static readonly Error RequestNotPayable = Error.Conflict("FIN_REQUEST_NOT_PAYABLE",
        "Đề nghị chưa được duyệt, đã hủy/từ chối hoặc là quyết toán tạm ứng (không nhận thanh toán).");

    public static readonly Error RequestNeedsOnePayee = Error.Validation("partnerId", "Đề nghị thu/chi gắn đúng một đối tượng: đối tác hoặc nhân viên.");

    public static readonly Error AdvanceNeedsEmployee = Error.Validation("employeeId", "Tạm ứng và quyết toán tạm ứng gắn nhân viên nhận, không gắn đối tác (FR-FIN-004).");

    public static readonly Error AdvanceNeedsDueDate = Error.Validation("dueDate", "Tạm ứng phải có hạn hoàn (FR-FIN-004).");

    public static readonly Error BudgetOnlyForSpending = Error.Validation("budgetLineId", "Chỉ đề nghị chi và tạm ứng mới giữ ngân sách.");

    public static readonly Error PaymentExceedsRequest = Error.Conflict("FIN_PAYMENT_EXCEEDS_REQUEST",
        "Tổng thanh toán vượt số tiền hợp lệ của đề nghị (BR-FIN-02).");

    public static readonly Error PaymentNotRecorded = Error.Conflict("FIN_PAYMENT_NOT_RECORDED", "Thanh toán đã đối soát hoặc đã hủy.");

    public static readonly Error PaymentAllocationInvalid = Error.BusinessRule("FIN_PAYMENT_ALLOCATION_INVALID",
        "Thanh toán không theo đề nghị phải phân bổ hết vào công nợ đang mở cùng đối tác, cùng loại và cùng tiền tệ (BR-FIN-02).");

    public static readonly Error CurrencyMismatch = Error.BusinessRule("FIN_CURRENCY_MISMATCH",
        "Khác tiền tệ: chưa có chính sách tỷ giá, không giữ/phân bổ chéo tiền tệ (BR-FIN-02).");

    public static readonly Error SettlementExceedsDebt = Error.Conflict("FIN_SETTLEMENT_EXCEEDS_DEBT",
        "Tổng phân bổ vượt số dư công nợ (BR-FIN-02).");

    public static readonly Error DebtNotOpen = Error.Conflict("FIN_DEBT_NOT_OPEN", "Công nợ đã tất toán, đã hủy hoặc đã có phân bổ.");

    public static readonly Error PartnerNotUsable = Error.BusinessRule("FIN_PARTNER_NOT_USABLE", "Không có đối tác hoặc đối tác đã ngừng giao dịch.");

    public static readonly Error OverrideNotAllowed = Error.Forbidden("FIN_DUPLICATE_OVERRIDE_FORBIDDEN",
        "Bỏ qua cảnh báo trùng cần quyền FIN.Duplicate.Override (FR-FIN-006).");

    public static Error DuplicateSuspected(string what, IEnumerable<Guid> ids) => Error.Conflict("FIN_DUPLICATE_SUSPECTED",
        Texts.F("Nghi trùng {0}: {1}. Kiểm tra lại; nếu đúng là chứng từ khác, gửi lý do bỏ qua (FR-FIN-006).", what, string.Join(", ", ids)));
}
