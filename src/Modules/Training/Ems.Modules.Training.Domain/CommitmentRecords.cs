using Ems.SharedKernel.Domain;
using Ems.SharedKernel.Results;

namespace Ems.Modules.Training.Domain;

/// <summary>
/// Cam kết đào tạo theo ghi danh (FR-TRN-006, UAT-092 – chốt 2026-11-13, bảng mở rộng).
/// <code>
/// Draft ─hiệu lực (có văn bản ký)→ Active ─hết hạn→ Fulfilled ; Active ─nghỉ việc trước hạn (Worker)→ Breached ; Draft/Active ─miễn (lý do)→ Waived
/// Breached ─khoản hoàn trả bị hủy (miễn)→ Waived
/// </code>
/// </summary>
public sealed partial class TrainingCommitment
{
    private static readonly StateMachine<TrainingCommitmentStatus> Transitions = new StateMachine<TrainingCommitmentStatus>("TRN_COMMITMENT")
        .Allow(TrainingCommitmentStatus.Draft, TrainingCommitmentStatus.Active, TrainingCommitmentStatus.Waived)
        .Allow(TrainingCommitmentStatus.Active, TrainingCommitmentStatus.Fulfilled, TrainingCommitmentStatus.Breached, TrainingCommitmentStatus.Waived)
        .Allow(TrainingCommitmentStatus.Breached, TrainingCommitmentStatus.Waived);

    public static TrainingCommitment Create(Guid companyId, Guid enrollmentId, int serviceMonths, decimal amount, string currencyCode, DateOnly startDate,
        Guid? signedDocumentId)
    {
        var commitment = new TrainingCommitment
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            TrainingEnrollmentId = Guard.Required(enrollmentId, "enrollmentId"),
            Status = TrainingCommitmentStatus.Draft,
        };
        commitment.Set(serviceMonths, amount, currencyCode, startDate, signedDocumentId);
        return commitment;
    }

    public bool IsDraft => Status == TrainingCommitmentStatus.Draft;

    public void Set(int serviceMonths, decimal amount, string currencyCode, DateOnly startDate, Guid? signedDocumentId)
    {
        Guard.Against(!IsDraft, CommitmentErrors.Locked);
        Guard.Against(serviceMonths is < 1 or > 240, CommitmentErrors.MonthsInvalid);
        Guard.Against(amount <= 0, CommitmentErrors.AmountInvalid);
        ServiceMonths = serviceMonths;
        Amount = amount;
        CurrencyCode = Guard.Required(currencyCode, "currencyCode", 3).ToUpperInvariant();
        StartDate = startDate;
        EndDate = startDate.AddMonths(serviceMonths);
        SignedDocumentId = signedDocumentId;
    }

    public void Activate()
    {
        Guard.Against(SignedDocumentId is null, CommitmentErrors.SignedDocumentRequired);
        Status = Transitions.Move(Status, TrainingCommitmentStatus.Active);
    }

    public void Fulfil() => Status = Transitions.Move(Status, TrainingCommitmentStatus.Fulfilled);

    public void Breach() => Status = Transitions.Move(Status, TrainingCommitmentStatus.Breached);

    public void Waive() => Status = Transitions.Move(Status, TrainingCommitmentStatus.Waived);

    /// <summary>
    /// Hoàn trả theo tỷ lệ thời gian còn lại (chốt 2026-11-13): số tiền × số ngày còn lại tính từ ngày nghỉ ÷ tổng số ngày cam kết, làm tròn 2 chữ số.
    /// Nghỉ trước ngày bắt đầu nghĩa vụ → toàn bộ; từ ngày kết thúc trở đi → 0.
    /// </summary>
    public decimal RepaymentOn(DateOnly leaveDate)
    {
        var total = EndDate.DayNumber - StartDate.DayNumber;
        if (total <= 0 || leaveDate >= EndDate) return 0;
        var remaining = EndDate.DayNumber - Math.Max(leaveDate.DayNumber, StartDate.DayNumber);
        return Math.Round(Amount * remaining / total, 2, MidpointRounding.AwayFromZero);
    }
}

/// <summary>Khoản hoàn trả (FR-TRN-006, UAT-092): nháp → SYS → Approved (phải thu) → Collected; Cancelled = miễn (lý do).</summary>
public sealed partial class TrainingRepayment
{
    private static readonly StateMachine<TrainingRepaymentStatus> Transitions = new StateMachine<TrainingRepaymentStatus>("TRN_REPAYMENT")
        .Allow(TrainingRepaymentStatus.Draft, TrainingRepaymentStatus.Pending_Approval, TrainingRepaymentStatus.Cancelled)
        .Allow(TrainingRepaymentStatus.Pending_Approval, TrainingRepaymentStatus.Approved, TrainingRepaymentStatus.Draft)
        .Allow(TrainingRepaymentStatus.Approved, TrainingRepaymentStatus.Collected);

    public static TrainingRepayment Create(Guid companyId, Guid commitmentId, DateOnly basisDate, decimal calculated, string currencyCode) =>
        new()
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            TrainingCommitmentId = Guard.Required(commitmentId, "commitmentId"),
            BasisDate = basisDate,
            CalculatedAmount = calculated,
            Amount = calculated,
            CurrencyCode = Guard.Required(currencyCode, "currencyCode", 3),
            Status = TrainingRepaymentStatus.Draft,
        };

    public bool IsDraft => Status == TrainingRepaymentStatus.Draft;

    /// <summary>Nhân sự điều chỉnh số tiền trước khi trình; khác số tính → bắt buộc lý do.</summary>
    public void Adjust(decimal amount, string? note)
    {
        Guard.Against(!IsDraft, CommitmentErrors.RepaymentLocked);
        Guard.Against(amount <= 0, CommitmentErrors.AmountInvalid);
        Guard.Against(amount != CalculatedAmount && string.IsNullOrWhiteSpace(note), CommitmentErrors.AdjustReasonRequired);
        Amount = amount;
        Note = Guard.Optional(note, "note", 1000);
    }

    public void Submit() => Status = Transitions.Move(Status, TrainingRepaymentStatus.Pending_Approval);

    public void Approve() => Status = Transitions.Move(Status, TrainingRepaymentStatus.Approved);

    public void ReturnToDraft() => Status = Transitions.Move(Status, TrainingRepaymentStatus.Draft);

    public void Cancel(string reason)
    {
        Note = Guard.Required(reason, "reason", 1000);
        Status = Transitions.Move(Status, TrainingRepaymentStatus.Cancelled);
    }

    public void Collect(DateOnly collectedOn, Guid evidenceDocumentId)
    {
        CollectedOn = collectedOn;
        EvidenceDocumentId = Guard.Required(evidenceDocumentId, "evidenceDocumentId");
        Status = Transitions.Move(Status, TrainingRepaymentStatus.Collected);
    }
}

public static class CommitmentErrors
{
    public static readonly Error Locked = Error.Conflict("TRN_COMMITMENT_LOCKED", "Cam kết đã hiệu lực hoặc đã kết thúc: không sửa.");

    public static readonly Error MonthsInvalid = Error.Validation("serviceMonths", "Số tháng phục vụ từ 1 đến 240.");

    public static readonly Error AmountInvalid = Error.Validation("amount", "Số tiền phải lớn hơn 0.");

    public static readonly Error SignedDocumentRequired = Error.BusinessRule("TRN_COMMITMENT_DOCUMENT_REQUIRED",
        "Cam kết hiệu lực cần văn bản cam kết đã ký (DOC).");

    public static readonly Error EnrollmentNotApproved = Error.BusinessRule("TRN_COMMITMENT_ENROLLMENT_NOT_APPROVED",
        "Chỉ lập cam kết cho ghi danh đã được duyệt cử đi học.");

    public static readonly Error Exists = Error.Conflict("TRN_COMMITMENT_EXISTS", "Ghi danh đã có cam kết.");

    public static readonly Error RepaymentLocked = Error.Conflict("TRN_REPAYMENT_LOCKED", "Khoản hoàn trả đã trình hoặc đã kết thúc: không sửa.");

    public static readonly Error AdjustReasonRequired = Error.Validation("note", "Số tiền khác số tính theo tỷ lệ: ghi lý do điều chỉnh.");

    public static readonly Error EvidenceRequired = Error.BusinessRule("TRN_REPAYMENT_EVIDENCE_REQUIRED", "Ghi nhận đã thu cần chứng từ (DOC).");
}
