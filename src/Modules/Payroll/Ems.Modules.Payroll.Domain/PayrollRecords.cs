using System.Text.Json;
using System.Text.Json.Serialization;
using Ems.SharedKernel.Domain;

namespace Ems.Modules.Payroll.Domain;

/// <summary>
/// Chính sách thu nhập có phiên bản (FR-PAY-001, 002). <code>Draft ─chạy thử đạt→ Tested ─(SYS duyệt)→ Active ─→ Retired</code>
/// Sửa công thức đưa về Draft (phải chạy thử lại). Phiên bản Active bất biến; đổi chính sách = phiên bản mới cùng mã, hiệu lực sau – không hồi tố.
/// </summary>
public sealed partial class SalaryPolicy
{
    public static SalaryPolicy Create(Guid companyId, string code, int versionNumber, DateOnly effectiveFrom, PayrollFormula formula) =>
        new()
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            Code = Guard.Required(code, "code", 30),
            VersionNumber = versionNumber,
            EffectiveFrom = effectiveFrom,
            FormulaDefinition = formula.ToJson(),
            Status = SalaryPolicyStatus.Draft,
        };

    public PayrollFormula Formula => PayrollFormula.Parse(FormulaDefinition).Value;

    public bool AppliesOn(DateOnly date) => EffectiveFrom <= date && (EffectiveTo is null || date < EffectiveTo);

    public void Update(DateOnly effectiveFrom, PayrollFormula formula)
    {
        Guard.Against(Status is not (SalaryPolicyStatus.Draft or SalaryPolicyStatus.Tested), PayrollErrors.PolicyNotEditable);
        EffectiveFrom = effectiveFrom;
        FormulaDefinition = formula.ToJson();
        Status = SalaryPolicyStatus.Draft;
    }

    /// <summary>FR-PAY-002: chạy thử trên dữ liệu kiểm thử không lỗi.</summary>
    public void MarkTested()
    {
        Guard.Against(Status is not (SalaryPolicyStatus.Draft or SalaryPolicyStatus.Tested), PayrollErrors.PolicyNotEditable);
        Status = SalaryPolicyStatus.Tested;
    }

    public void Activate()
    {
        Guard.Against(Status != SalaryPolicyStatus.Tested, PayrollErrors.PolicyNotTested);
        Status = SalaryPolicyStatus.Active;
    }

    /// <summary>Phiên bản mới có hiệu lực: phiên bản trước kết thúc tại ngày bắt đầu của phiên bản mới.</summary>
    public void EndOn(DateOnly date)
    {
        if (EffectiveTo is null || EffectiveTo > date) EffectiveTo = date;
    }
}

/// <summary>
/// Kỳ lương (CL03 <c>Payroll_Period_Lock()</c>, FR-PAY-003, 004, 007). Giữ phiên bản công (Attendance_Period_ID) và công thức (Salary_Policy_ID).
/// <code>Draft ─(SYS duyệt)→ Approved ─lập lô→ Payment_Requested ─→ Partially_Paid ─→ Paid ─Close→ Closed ; Draft ─hủy→ Cancelled</code>
/// Từ Approved bảng lương bất biến (BR-PAY-01); sai sót xử lý bằng Payroll_Adjustment. Kết quả chi chỉ ghi khi kỳ đã duyệt / đang chi (rà soát A4).
/// </summary>
public sealed partial class PayrollPeriod
{
    private static readonly StateMachine<PayrollPeriodStatus> Transitions = new StateMachine<PayrollPeriodStatus>("PAY_PERIOD")
        .Allow(PayrollPeriodStatus.Draft, PayrollPeriodStatus.Approved, PayrollPeriodStatus.Cancelled)
        .Allow(PayrollPeriodStatus.Approved, PayrollPeriodStatus.Payment_Requested, PayrollPeriodStatus.Partially_Paid, PayrollPeriodStatus.Paid)
        .Allow(PayrollPeriodStatus.Payment_Requested, PayrollPeriodStatus.Partially_Paid, PayrollPeriodStatus.Paid)
        .Allow(PayrollPeriodStatus.Partially_Paid, PayrollPeriodStatus.Paid)
        .Allow(PayrollPeriodStatus.Paid, PayrollPeriodStatus.Closed);

    public static PayrollPeriod Create(Guid companyId, string code, Guid attendancePeriodId, Guid salaryPolicyId) =>
        new()
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            Code = Guard.Required(code, "code", 30),
            AttendancePeriodId = Guard.Required(attendancePeriodId, "attendancePeriodId"),
            SalaryPolicyId = Guard.Required(salaryPolicyId, "salaryPolicyId"),
            VersionNumber = 1,
            Status = PayrollPeriodStatus.Draft,
        };

    public bool IsDraft => Status == PayrollPeriodStatus.Draft;

    /// <summary>Đã duyệt trở đi (phiếu lương xem được, điều chỉnh được lập). Kỳ đã hủy (chỉ hủy được từ nháp) không tính.</summary>
    public bool IsApproved => Status is not (PayrollPeriodStatus.Draft or PayrollPeriodStatus.Cancelled);

    /// <summary>Kỳ còn hiệu lực (chưa hủy) – rà soát A3: một kỳ công đã khóa chỉ gắn một kỳ lương còn hiệu lực.</summary>
    public bool IsCancelled => Status == PayrollPeriodStatus.Cancelled;

    public void EnsureDraft() => Guard.Against(!IsDraft, PayrollErrors.PeriodNotDraft);

    /// <summary>Hủy kỳ nháp (rà soát A3): kỳ công được tạo kỳ lương mới. Kỳ đã duyệt không hủy – sai sót xử lý bằng điều chỉnh (BR-PAY-01).</summary>
    public void Cancel()
    {
        EnsureDraft();
        Status = Transitions.Move(Status, PayrollPeriodStatus.Cancelled);
    }

    /// <summary>Kỳ nháp: đổi phiên bản chính sách hoặc phiên bản kỳ công đã khóa mới nhất (sau khi TIME mở khóa và khóa lại).</summary>
    public void UseInputs(Guid attendancePeriodId, Guid salaryPolicyId)
    {
        EnsureDraft();
        AttendancePeriodId = Guard.Required(attendancePeriodId, "attendancePeriodId");
        SalaryPolicyId = Guard.Required(salaryPolicyId, "salaryPolicyId");
    }

    public void Approve()
    {
        EnsureDraft();
        Status = Transitions.Move(Status, PayrollPeriodStatus.Approved);
    }

    public void PaymentRequested()
    {
        Guard.Against(Status is not (PayrollPeriodStatus.Approved or PayrollPeriodStatus.Partially_Paid or PayrollPeriodStatus.Payment_Requested),
            PayrollErrors.PeriodNotApproved);
        if (Status == PayrollPeriodStatus.Approved) Status = Transitions.Move(Status, PayrollPeriodStatus.Payment_Requested);
    }

    /// <summary>
    /// Ghi kết quả chi (rà soát A4): chỉ khi kỳ đã duyệt / đang chi (Approved, Payment_Requested, Partially_Paid). Kỳ nháp, chờ duyệt, đã chi đủ,
    /// đã khóa hoặc đã hủy → chặn. <paramref name="fullyPaid"/> = mọi dòng thực lĩnh dương của kỳ đã chi đủ.
    /// </summary>
    public void PaymentResult(bool fullyPaid)
    {
        Guard.Against(Status is not (PayrollPeriodStatus.Approved or PayrollPeriodStatus.Payment_Requested or PayrollPeriodStatus.Partially_Paid),
            PayrollErrors.PeriodNotPaying);
        var target = fullyPaid ? PayrollPeriodStatus.Paid : PayrollPeriodStatus.Partially_Paid;
        if (target != Status) Status = Transitions.Move(Status, target);
    }

    public void Close()
    {
        Guard.Against(Status != PayrollPeriodStatus.Paid, PayrollErrors.PeriodNotPaid);
        Status = Transitions.Move(Status, PayrollPeriodStatus.Closed);
    }
}

/// <summary>Đầu vào và kết quả từng người (Payroll_Line_Input_Snapshot) – đủ để tái hiện (FR-PAY-003).</summary>
public sealed record LineSnapshot
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.Create(System.Text.Unicode.UnicodeRanges.All),
    };

    public Guid? AttendancePeriodId { get; init; }
    public string? AttendancePeriodCode { get; init; }
    public int? AttendanceVersion { get; init; }
    public Guid? SalaryPolicyId { get; init; }
    public string? SalaryPolicyCode { get; init; }
    public int? SalaryPolicyVersion { get; init; }
    public string? FormulaHash { get; init; }
    public string? PositionCode { get; init; }
    public decimal BaseSalary { get; init; }
    public decimal PaidDays { get; init; }
    public int OvertimeMinutes { get; init; }
    public List<AttendanceDay> Days { get; init; } = [];
    public List<PayrollItem> Items { get; init; } = [];
    public List<CarriedAdjustment> Adjustments { get; init; } = [];
    public List<PayComponent> Components { get; init; } = [];
    public List<string> Errors { get; init; } = [];

    /// <summary>Có kết quả tính hợp lệ (đã tính, không lỗi).</summary>
    [JsonIgnore]
    public bool IsCalculated => FormulaHash is not null && Errors.Count == 0;

    public string ToJson() => JsonSerializer.Serialize(this, Json);

    public static LineSnapshot FromJson(string json) => JsonSerializer.Deserialize<LineSnapshot>(json, Json) ?? new LineSnapshot();
}

/// <summary>Kết quả lương một nhân viên trong kỳ. Chỉ thay đổi khi kỳ còn nháp.</summary>
public sealed partial class PayrollLine
{
    public static PayrollLine Create(Guid companyId, Guid periodId, Guid employeeId) =>
        new()
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            PayrollPeriodId = Guard.Required(periodId, "periodId"),
            EmployeeId = Guard.Required(employeeId, "employeeId"),
            InputSnapshot = new LineSnapshot().ToJson(),
        };

    public LineSnapshot Snapshot => LineSnapshot.FromJson(InputSnapshot);

    /// <summary>Thay khoản phát sinh của kỳ – kết quả cũ không còn giá trị cho tới khi tính lại.</summary>
    public void SetItems(IReadOnlyList<PayrollItem> items) =>
        InputSnapshot = (Snapshot with { Items = [.. items], FormulaHash = null, Components = [] }).ToJson();

    public void ApplyResult(LineSnapshot inputs, PayResult result)
    {
        InputSnapshot = (inputs with
        {
            PositionCode = result.PositionCode, BaseSalary = result.BaseSalary, PaidDays = result.PaidDays, OvertimeMinutes = result.OvertimeMinutes,
            Components = [.. result.Components], Errors = [.. result.Errors],
        }).ToJson();
        GrossAmount = result.Gross;
        DeductionAmount = result.Deductions;
        NetAmount = result.Net;
    }
}

/// <summary>
/// Điều chỉnh truy lĩnh/khấu trừ bổ sung (FR-PAY-005, BR-PAY-01): gắn dòng của kỳ gốc đã duyệt (bảng gốc giữ nguyên); duyệt qua SYS;
/// được tính vào kỳ lương kế tiếp của nhân viên (kỳ hạch toán – ghi trong đầu vào dòng lương) và chuyển Applied khi kỳ đó được duyệt.
/// </summary>
public sealed partial class PayrollAdjustment
{
    public static PayrollAdjustment Create(Guid companyId, Guid lineId, decimal amount, string reason)
    {
        Guard.Against(amount == 0, PayrollErrors.AdjustmentAmountInvalid);
        return new PayrollAdjustment
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            PayrollLineId = Guard.Required(lineId, "lineId"),
            Amount = amount,
            Reason = Guard.Required(reason, "reason", 1000),
            Status = PayrollAdjustmentStatus.Draft,
        };
    }

    /// <summary>
    /// Chốt C7 (chủ nghiệp vụ 2026-12-12): thực lĩnh âm của kỳ vừa duyệt không chi, chuyển thành khoản trừ ở kỳ lương kế tiếp của nhân viên. Ghi ngay
    /// ở trạng thái Approved (số tiền là kết quả của bảng lương vừa được duyệt) và đi theo đường điều chỉnh có sẵn: tính vào kỳ sau, Applied khi kỳ đó
    /// được duyệt. Lý do lưu dạng đa ngôn ngữ (ADR-0013).
    /// </summary>
    public static PayrollAdjustment CarryNegativeNet(Guid companyId, Guid lineId, decimal netAmount, string periodCode)
    {
        Guard.Against(netAmount >= 0, PayrollErrors.AdjustmentAmountInvalid);
        var adjustment = Create(companyId, lineId, netAmount,
            Ems.SharedKernel.Localization.LocalizedText.Encode("Thực lĩnh âm của kỳ {0} chuyển thành khoản trừ kỳ sau (C7).", periodCode));
        adjustment.Status = PayrollAdjustmentStatus.Approved;
        return adjustment;
    }

    public bool IsDraft => Status == PayrollAdjustmentStatus.Draft;

    public void Approve() => Move(PayrollAdjustmentStatus.Draft, PayrollAdjustmentStatus.Approved);

    public void Reject() => Move(PayrollAdjustmentStatus.Draft, PayrollAdjustmentStatus.Rejected);

    public void MarkApplied() => Move(PayrollAdjustmentStatus.Approved, PayrollAdjustmentStatus.Applied);

    private void Move(PayrollAdjustmentStatus from, PayrollAdjustmentStatus to)
    {
        Guard.Against(Status != from, PayrollErrors.AdjustmentNotDraft);
        Status = to;
    }
}

/// <summary>Lô đề nghị chi (FR-PAY-007): Requested → Paid | Partially_Paid (người chưa nhận ghi Audit_Log) | Cancelled.</summary>
public sealed partial class PaymentBatch
{
    public static PaymentBatch Create(Guid companyId, Guid periodId, string number) =>
        new()
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            PayrollPeriodId = Guard.Required(periodId, "periodId"),
            Number = Guard.Required(number, "number", 50),
            Status = PaymentBatchStatus.Requested,
        };

    public bool IsOpen => Status == PaymentBatchStatus.Requested;

    /// <summary>
    /// Chốt C5 (2026-12-12): lô chi lương đã lập (kỳ lương đã duyệt – SQ03 "Lập đề nghị chi trả") → Worker tạo đề nghị chi nháp bên FIN, ngoài
    /// transaction PAY (quy tắc 8). Gọi sau khi Add (EF đã sinh khóa).
    /// </summary>
    public void RequestFinance() => Raise(new PaymentBatchRequested(Id));

    public void Reconcile(bool fullyPaid, DateTimeOffset at)
    {
        Guard.Against(!IsOpen, PayrollErrors.BatchNotRequested);
        Status = fullyPaid ? PaymentBatchStatus.Paid : PaymentBatchStatus.Partially_Paid;
        ReconciledAt = at;
    }

    /// <summary>Hủy lô còn mở; đề nghị chi nháp bên FIN (C5) được hủy theo qua Outbox.</summary>
    public void Cancel()
    {
        Guard.Against(!IsOpen, PayrollErrors.BatchNotRequested);
        Status = PaymentBatchStatus.Cancelled;
        Raise(new PaymentBatchCancelled(Id));
    }
}

/// <summary>Sự kiện Outbox (C5): lô chi lương đã lập – FIN lập đề nghị chi nháp liên kết lô (idempotent theo mã lô).</summary>
public sealed record PaymentBatchRequested(Guid BatchId) : DomainEvent
{
    public override string? DeduplicationKey => $"PaymentBatchRequested:{BatchId:N}";
}

/// <summary>Sự kiện Outbox (C5): lô chi lương bị hủy – FIN hủy đề nghị chi nháp lập từ lô (nếu còn hủy được).</summary>
public sealed record PaymentBatchCancelled(Guid BatchId) : DomainEvent
{
    public override string? DeduplicationKey => $"PaymentBatchCancelled:{BatchId:N}";
}

/// <summary>
/// Một dòng chi của lô (rà soát A1, chủ nghiệp vụ duyệt 2026-12-12): số tiền = thực lĩnh trừ phần đã chi ở các lô trước; tổng các lô của một dòng lương
/// không vượt thực lĩnh. <code>Pending ─đối soát→ Paid | Unpaid ; Pending ─hủy lô→ Cancelled</code>
/// Dòng Unpaid/Cancelled không tính là đã chi – phần còn thiếu vào lô bổ sung.
/// </summary>
public sealed partial class PaymentBatchLine
{
    private static readonly StateMachine<PaymentBatchLineStatus> Transitions = new StateMachine<PaymentBatchLineStatus>("PAY_BATCH_LINE")
        .Allow(PaymentBatchLineStatus.Pending, PaymentBatchLineStatus.Paid, PaymentBatchLineStatus.Unpaid, PaymentBatchLineStatus.Cancelled);

    /// <param name="alreadyPaid">Tổng đã chi (dòng Paid) của dòng lương này ở các lô trước.</param>
    public static PaymentBatchLine Create(Guid companyId, Guid batchId, PayrollLine line, decimal amount, decimal alreadyPaid)
    {
        Guard.Against(amount <= 0 || alreadyPaid < 0 || alreadyPaid + amount > line.NetAmount, PayrollErrors.BatchExceedsNet);
        return new PaymentBatchLine
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            PaymentBatchId = Guard.Required(batchId, "batchId"),
            PayrollLineId = line.Id,
            EmployeeId = line.EmployeeId,
            Amount = amount,
            Status = PaymentBatchLineStatus.Pending,
        };
    }

    public bool IsPending => Status == PaymentBatchLineStatus.Pending;

    public void MarkPaid() => Status = Transitions.Move(Status, PaymentBatchLineStatus.Paid);

    public void MarkUnpaid() => Status = Transitions.Move(Status, PaymentBatchLineStatus.Unpaid);

    public void Cancel() => Status = Transitions.Move(Status, PaymentBatchLineStatus.Cancelled);
}
