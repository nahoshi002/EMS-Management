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
/// <code>Draft ─(SYS duyệt)→ Approved ─lập lô→ Payment_Requested ─→ Partially_Paid ─→ Paid ─Close→ Closed</code>
/// Từ Approved bảng lương bất biến (BR-PAY-01); sai sót xử lý bằng Payroll_Adjustment.
/// </summary>
public sealed partial class PayrollPeriod
{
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

    /// <summary>Đã duyệt trở đi (phiếu lương xem được, điều chỉnh được lập).</summary>
    public bool IsApproved => Status is not PayrollPeriodStatus.Draft;

    public void EnsureDraft() => Guard.Against(!IsDraft, PayrollErrors.PeriodNotDraft);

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
        Status = PayrollPeriodStatus.Approved;
    }

    public void PaymentRequested()
    {
        Guard.Against(Status is not (PayrollPeriodStatus.Approved or PayrollPeriodStatus.Partially_Paid or PayrollPeriodStatus.Payment_Requested),
            PayrollErrors.PeriodNotApproved);
        if (Status == PayrollPeriodStatus.Approved) Status = PayrollPeriodStatus.Payment_Requested;
    }

    public void PaymentResult(bool fullyPaid) => Status = fullyPaid ? PayrollPeriodStatus.Paid : PayrollPeriodStatus.Partially_Paid;

    public void Close()
    {
        Guard.Against(Status != PayrollPeriodStatus.Paid, PayrollErrors.PeriodNotPaid);
        Status = PayrollPeriodStatus.Closed;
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

    public void Reconcile(bool fullyPaid, DateTimeOffset at)
    {
        Guard.Against(!IsOpen, PayrollErrors.BatchNotRequested);
        Status = fullyPaid ? PaymentBatchStatus.Paid : PaymentBatchStatus.Partially_Paid;
        ReconciledAt = at;
    }

    public void Cancel()
    {
        Guard.Against(!IsOpen, PayrollErrors.BatchNotRequested);
        Status = PaymentBatchStatus.Cancelled;
    }
}
