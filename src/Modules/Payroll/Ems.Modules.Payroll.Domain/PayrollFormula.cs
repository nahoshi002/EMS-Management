using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Ems.SharedKernel.Domain;
using Ems.SharedKernel.Results;

namespace Ems.Modules.Payroll.Domain;

/// <summary>
/// Công thức lương khai báo (Salary_Policy_Formula_Definition – chốt 2026-11-11, D10 chưa có quy chế chính thức). Không chạy mã tự do: chỉ các
/// thành phần cố định dưới đây, nên chạy thử và tái hiện được (FR-PAY-002, FR-PAY-003).
/// <list type="bullet">
/// <item><see cref="BaseSalaryByPosition"/>: lương cơ bản (bậc) theo mã vị trí – vị trí lấy từ phân công chính HR cuối kỳ.</item>
/// <item><see cref="StandardDays"/>, <see cref="StandardHoursPerDay"/>: quy đổi lương theo ngày công và đơn giá giờ làm thêm.</item>
/// <item><see cref="PaidLeaveTypes"/>: loại nghỉ vẫn hưởng lương (ngày Leave loại khác không tính công hưởng lương).</item>
/// <item><see cref="Allowances"/>: phụ cấp cố định, chung hoặc theo vị trí, có thể chia theo ngày công.</item>
/// <item><see cref="OvertimeMultiplier"/>: hệ số giờ làm thêm ĐÃ DUYỆT (BR-TIME-02).</item>
/// <item><see cref="Deductions"/>: khấu trừ theo tỷ lệ trên lương cơ bản hoặc tổng thu nhập (vd BHXH).</item>
/// <item><see cref="AnomalyChangeRatio"/>: ngưỡng chênh lệch thực lĩnh so với kỳ trước bị đánh dấu bất thường (FR-PAY-004).</item>
/// </list>
/// Thuế TNCN chưa tính (cần biểu thuế chính thức) – có thể nhập như khoản khấu trừ phát sinh của kỳ.
/// </summary>
public sealed record PayrollFormula
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.Create(System.Text.Unicode.UnicodeRanges.All),
    };

    public decimal StandardDays { get; init; } = 26;
    public decimal StandardHoursPerDay { get; init; } = 8;
    public Dictionary<string, decimal> BaseSalaryByPosition { get; init; } = [];
    public List<string> PaidLeaveTypes { get; init; } = ["Annual", "Sick"];
    public List<AllowanceRule> Allowances { get; init; } = [];
    public decimal OvertimeMultiplier { get; init; } = 1.5m;
    public List<DeductionRule> Deductions { get; init; } = [];
    public decimal AnomalyChangeRatio { get; init; } = 0.2m;

    public static Result<PayrollFormula> Parse(string json)
    {
        PayrollFormula? formula;
        try
        {
            formula = JsonSerializer.Deserialize<PayrollFormula>(json, Json);
        }
        catch (JsonException ex)
        {
            return PayrollErrors.FormulaInvalid(Texts.F("JSON không hợp lệ: {0}", ex.Message));
        }
        if (formula is null) return PayrollErrors.FormulaInvalid(Texts.T("Thiếu nội dung công thức."));

        var problems = new List<string>();
        if (formula.StandardDays <= 0) problems.Add(Texts.T("standardDays phải > 0."));
        if (formula.StandardHoursPerDay <= 0) problems.Add(Texts.T("standardHoursPerDay phải > 0."));
        if (formula.BaseSalaryByPosition.Count == 0) problems.Add(Texts.T("baseSalaryByPosition chưa có bậc lương nào."));
        if (formula.BaseSalaryByPosition.Any(b => b.Value < 0)) problems.Add(Texts.T("Lương cơ bản không được âm."));
        if (formula.OvertimeMultiplier < 1) problems.Add(Texts.T("overtimeMultiplier phải ≥ 1."));
        if (formula.Allowances.Any(a => string.IsNullOrWhiteSpace(a.Code) || a.Amount < 0)) problems.Add(Texts.T("Phụ cấp cần mã và số tiền ≥ 0."));
        if (formula.Deductions.Any(d => string.IsNullOrWhiteSpace(d.Code) || d.Rate is < 0 or > 1)) problems.Add(Texts.T("Khấu trừ cần mã và tỷ lệ trong [0, 1]."));
        var codes = formula.Allowances.Select(a => a.Code).Concat(formula.Deductions.Select(d => d.Code)).ToList();
        if (codes.Count != codes.Distinct(StringComparer.OrdinalIgnoreCase).Count()) problems.Add(Texts.T("Mã thành phần bị trùng."));
        return problems.Count > 0 ? PayrollErrors.FormulaInvalid(string.Join(" ", problems)) : formula;
    }

    public string ToJson() => JsonSerializer.Serialize(this, Json);

    /// <summary>Mã băm công thức chuẩn hóa – ghi vào đầu vào từng dòng lương để tái hiện (FR-PAY-003).</summary>
    public string Hash() => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(ToJson())));
}

/// <param name="Positions">Mã vị trí áp dụng; trống = mọi vị trí.</param>
/// <param name="Prorated">Chia theo ngày công hưởng lương / ngày chuẩn.</param>
public sealed record AllowanceRule(string Code, decimal Amount, List<string>? Positions = null, bool Prorated = false);

public enum DeductionBase
{
    BaseSalary,
    Gross,
}

public sealed record DeductionRule(string Code, decimal Rate, DeductionBase Base = DeductionBase.BaseSalary);

public static class PayrollErrors
{
    public static Error FormulaInvalid(string detail) => Error.Validation("PAY_FORMULA_INVALID", Texts.F("Công thức lương không hợp lệ: {0}", detail),
        new Dictionary<string, string[]> { ["formulaDefinition"] = [detail] });

    public static readonly Error PolicyNotEditable = Error.Conflict("PAY_POLICY_NOT_EDITABLE",
        "Chính sách đã kích hoạt: không sửa – tạo phiên bản mới cho kỳ sau, số liệu đã duyệt không hồi tố (FR-PAY-001).");

    public static readonly Error PolicyNotTested = Error.BusinessRule("PAY_POLICY_NOT_TESTED",
        "Công thức chưa được chạy thử thành công trên dữ liệu kiểm thử (FR-PAY-002).");

    public static readonly Error PolicyVersionOrder = Error.Conflict("PAY_POLICY_VERSION_ORDER",
        "Phiên bản mới phải hiệu lực sau ngày bắt đầu của phiên bản đang dùng (không hồi tố – FR-PAY-001).");

    public static readonly Error PolicyNotApplicable = Error.BusinessRule("PAY_POLICY_NOT_APPLICABLE",
        "Không có phiên bản chính sách đang hiệu lực cho ngày bắt đầu kỳ công.");

    public static readonly Error AttendanceNotLocked = Error.BusinessRule("PAY_ATTENDANCE_NOT_LOCKED",
        "Kỳ công chưa khóa: tính lương chỉ dùng công đã chốt (FR-PAY-003, FR-TIME-008).");

    public static readonly Error PeriodNotDraft = Error.Conflict("PAY_PERIOD_NOT_DRAFT",
        "Bảng lương đã duyệt giữ nguyên: sai sót xử lý bằng điều chỉnh liên kết kỳ gốc (BR-PAY-01, FR-PAY-005).");

    public static readonly Error PeriodNotCalculated = Error.BusinessRule("PAY_PERIOD_NOT_CALCULATED",
        "Bảng lương chưa tính, có dòng lỗi hoặc đầu vào đã đổi sau lần tính: tính lại trước khi trình.");

    public static readonly Error PeriodNotApproved = Error.Conflict("PAY_PERIOD_NOT_APPROVED", "Bảng lương chưa được duyệt.");

    public static readonly Error PeriodNotPaid = Error.Conflict("PAY_PERIOD_NOT_PAID",
        "Chỉ khóa kỳ khi đã chi đủ và không còn điều chỉnh chờ duyệt (API-PAY-07).");

    public static readonly Error AdjustmentNotDraft = Error.Conflict("PAY_ADJUSTMENT_NOT_DRAFT", "Điều chỉnh đã được xử lý.");

    public static readonly Error AdjustmentAmountInvalid = Error.Validation("PAY_ADJUSTMENT_AMOUNT_INVALID",
        "Số tiền điều chỉnh khác 0 (dương = truy lĩnh, âm = khấu trừ bổ sung).", new Dictionary<string, string[]> { ["amount"] = ["Khác 0."] });

    public static readonly Error BatchNotRequested = Error.Conflict("PAY_BATCH_NOT_REQUESTED", "Lô chi đã có kết quả hoặc đã hủy.");

    public static readonly Error BatchOpen = Error.Conflict("PAY_BATCH_OPEN", "Còn lô chi chưa có kết quả: ghi kết quả trước khi lập lô mới.");

    /// <summary>Rà soát A4: kết quả chi chỉ ghi khi kỳ đã duyệt / đang chi.</summary>
    public static readonly Error PeriodNotPaying = Error.Conflict("PAY_PERIOD_NOT_PAYING",
        "Chỉ ghi kết quả chi khi bảng lương đã duyệt hoặc đang chi trả.");

    /// <summary>Rà soát A1: tổng các lô chi của một dòng lương không vượt thực lĩnh.</summary>
    public static readonly Error BatchExceedsNet = Error.Conflict("PAY_BATCH_EXCEEDS_NET",
        "Tổng số tiền các lô chi của một người không được vượt thực lĩnh của kỳ.");

    /// <summary>Rà soát A1: lô bổ sung chỉ lấy phần chưa chi – không còn gì để chi.</summary>
    public static readonly Error BatchNothingToPay = Error.Conflict("PAY_BATCH_NOTHING_TO_PAY",
        "Không còn khoản thực lĩnh nào chưa chi trong kỳ: không lập lô chi mới.");

    /// <summary>Rà soát A2: còn lệnh ngân hàng chờ duyệt / chưa rõ kết quả.</summary>
    public static readonly Error BatchBankOrdersOpen = Error.Conflict("PAY_BATCH_BANK_ORDERS_OPEN",
        "Lô còn lệnh chi đang chờ ngân hàng duyệt hoặc chưa rõ kết quả: đối soát với ngân hàng trước khi hủy hoặc ghi kết quả lô.");

    /// <summary>Rà soát A2: lô đã có khoản ngân hàng chi thành công thì không hủy (hủy sẽ làm người đã nhận tiền được chi lại ở lô sau).</summary>
    public static readonly Error BatchHasPaidLines = Error.Conflict("PAY_BATCH_HAS_PAID_LINES",
        "Lô đã có khoản được ngân hàng chi thành công: ghi kết quả lô thay vì hủy.");

    /// <summary>Rà soát A3: một kỳ công đã khóa chỉ gắn một bảng lương chưa hủy.</summary>
    public static Error AttendanceInUse(string payrollCode) => Error.Conflict("PAY_ATTENDANCE_PERIOD_IN_USE",
        Texts.F("Kỳ công đã gắn với bảng lương {0} chưa hủy: hủy bảng lương nháp đó trước khi tạo bảng lương mới cho kỳ công này.", payrollCode));

    /// <summary>Chốt C6: bảng lương đã duyệt → không mở khóa kỳ công.</summary>
    public static Error AttendanceUsedByApprovedPayroll(string payrollCode) => Error.Conflict("PAY_ATTENDANCE_PAYROLL_APPROVED",
        Texts.F("Bảng lương {0} dùng kỳ công này đã được duyệt: không mở khóa kỳ công – sai sót xử lý bằng điều chỉnh lương.", payrollCode));
}
