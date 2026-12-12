using System.Text.Json;
using Ems.SharedKernel.Contracts;

namespace Ems.Modules.Payroll.Contracts;

/// <summary>Bảng lương = các trường của PayrollPeriodDto + <see cref="PendingApproval"/> (đã trình, quy trình chưa kết thúc; trạng thái vẫn Nháp).</summary>
public sealed record PayrollPeriodViewDto(Guid Id, Guid AttendancePeriodId, Guid SalaryPolicyId, string Code, int VersionNumber, string Status,
    DateTimeOffset CreatedAt, DateTimeOffset? UpdatedAt, string RowVersion, bool PendingApproval) : Ems.SharedKernel.Contracts.IVersionedDto
{
    public static PayrollPeriodViewDto From(PayrollPeriodDto d, bool pendingApproval) =>
        new(d.Id, d.AttendancePeriodId, d.SalaryPolicyId, d.Code, d.VersionNumber, d.Status, d.CreatedAt, d.UpdatedAt, d.RowVersion, pendingApproval);
}

/// <summary>Điều chỉnh lương = các trường của PayrollAdjustmentDto + <see cref="PendingApproval"/>.</summary>
public sealed record PayrollAdjustmentViewDto(Guid Id, Guid PayrollLineId, decimal Amount, string Reason, string Status, DateTimeOffset CreatedAt,
    DateTimeOffset? UpdatedAt, string RowVersion, bool PendingApproval) : Ems.SharedKernel.Contracts.IVersionedDto
{
    public static PayrollAdjustmentViewDto From(PayrollAdjustmentDto d, bool pendingApproval) =>
        new(d.Id, d.PayrollLineId, d.Amount, d.Reason, d.Status, d.CreatedAt, d.UpdatedAt, d.RowVersion, pendingApproval);
}

/// <summary>Một thành phần lương (BASE, OVERTIME, phụ cấp, khấu trừ, khoản phát sinh, ADJ:… điều chỉnh).</summary>
public sealed record PayComponentDto(string Code, string Kind, decimal Amount);

/// <summary>Dòng lương kèm diễn giải đầu vào (phiên bản công, công thức, vị trí, ngày công) – FR-PAY-003.</summary>
public sealed record PayrollLineDetailDto(Guid Id, Guid PayrollPeriodId, Guid EmployeeId, string? EmployeeCode, string? EmployeeName,
    decimal GrossAmount, decimal DeductionAmount, decimal NetAmount, string? PositionCode, decimal BaseSalary, decimal PaidDays, int OvertimeMinutes,
    string? AttendancePeriodCode, int? AttendanceVersion, string? SalaryPolicyCode, int? SalaryPolicyVersion,
    IReadOnlyList<PayComponentDto> Components, IReadOnlyList<string> Errors);

/// <summary>Kết quả chạy thử một trường hợp kiểm thử (FR-PAY-002).</summary>
public sealed record PolicyTestResultDto(int Case, string? PositionCode, decimal Gross, decimal Deductions, decimal Net,
    IReadOnlyList<PayComponentDto> Components, IReadOnlyList<string> Errors);

public sealed record PolicyTestRunDto(SalaryPolicyDto Policy, bool Passed, IReadOnlyList<PolicyTestResultDto> Cases) : IVersionedDto
{
    public string RowVersion => Policy.RowVersion;
}

public sealed record PayrollCalculationDto(Guid PeriodId, int Lines, int WithErrors, decimal TotalGross, decimal TotalNet, int AttendanceVersion);

/// <summary>FR-PAY-004: chênh lệch so kỳ trước và bất thường của từng người.</summary>
public sealed record PayrollReviewRowDto(Guid EmployeeId, string? EmployeeCode, decimal Net, decimal? PreviousNet, decimal? Change,
    IReadOnlyList<string> Flags);

public sealed record PayrollReviewDto(Guid PeriodId, string? PreviousPeriodCode, IReadOnlyList<PayrollReviewRowDto> Rows);

/// <summary>FR-PAY-008: quỹ lương theo đơn vị (đơn vị công tác chính cuối kỳ); tổng = tổng các dòng, không đếm trùng.</summary>
public sealed record PayrollDepartmentRowDto(Guid? DepartmentId, string? DepartmentCode, string? DepartmentName, int Employees,
    decimal Gross, decimal Deductions, decimal Net);

public sealed record PayrollReportDto(Guid PeriodId, string Code, string Status, int Employees, decimal Gross, decimal Deductions, decimal Net,
    IReadOnlyList<PayrollDepartmentRowDto> Departments);

/// <summary>Phiếu lương của chính người đăng nhập (FR-PAY-006).</summary>
public sealed record PayslipDto(string PeriodCode, string PeriodStatus, PayrollLineDetailDto Line);

// ---- Thân yêu cầu HTTP ----

/// <summary><paramref name="FormulaDefinition"/> là đối tượng JSON theo PayrollFormula. Mã đã có → phiên bản mới.</summary>
public sealed record SaveSalaryPolicyRequest(string Code, DateOnly EffectiveFrom, JsonElement FormulaDefinition);

public sealed record PolicyTestCaseRequest(string PositionCode, int PresentDays, int PaidLeaveDays, int UnpaidLeaveDays, int ApprovedOvertimeMinutes,
    IReadOnlyDictionary<string, decimal>? Items);

public sealed record TestSalaryPolicyRequest(IReadOnlyList<PolicyTestCaseRequest> Cases);

/// <summary>Kỳ lương cho kỳ công đã khóa <paramref name="AttendancePeriodCode"/> theo chính sách <paramref name="SalaryPolicyCode"/>.</summary>
public sealed record CreatePayrollPeriodRequest(string Code, string AttendancePeriodCode, string SalaryPolicyCode);

public sealed record UpdatePayrollPeriodRequest(string SalaryPolicyCode);

public sealed record PayrollItemRequest(Guid EmployeeId, string Code, decimal Amount, string? Note);

public sealed record SetPayrollItemsRequest(IReadOnlyList<PayrollItemRequest> Items);

public sealed record CreatePayrollAdjustmentRequest(Guid PayrollLineId, decimal Amount, string Reason);

public sealed record CreatePaymentBatchRequest(string Number);

/// <summary>Rà soát A3: hủy bảng lương nháp kèm lý do.</summary>
public sealed record CancelPayrollPeriodRequest(string Reason);

/// <summary>Rà soát A1: dòng chi của lô (số tiền lô này, kết quả).</summary>
public sealed record PaymentBatchLineViewDto(Guid Id, Guid PaymentBatchId, Guid PayrollLineId, Guid EmployeeId, string? EmployeeCode, string? EmployeeName,
    decimal Amount, string Status);

/// <summary><paramref name="UnpaidEmployeeIds"/> rỗng = đã chi đủ; có phần tử = chi một phần (ghi Audit_Log).</summary>
public sealed record ReconcilePaymentBatchRequest(IReadOnlyList<Guid>? UnpaidEmployeeIds, string? Note);
