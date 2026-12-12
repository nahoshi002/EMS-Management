namespace Ems.Modules.Payroll.Domain;

/// <summary>Một ngày công đã khóa (từ TIME).</summary>
public sealed record AttendanceDay(DateOnly WorkDate, string Status, int ApprovedOvertimeMinutes, string? LeaveType);

/// <summary>Khoản phát sinh của kỳ (thưởng, khấu trừ khác) – nhập theo kỳ (FR-PAY-003). <paramref name="Amount"/> dương = thu nhập, âm = khấu trừ.</summary>
public sealed record PayrollItem(string Code, decimal Amount, string? Note = null);

/// <summary>Điều chỉnh đã duyệt của kỳ gốc được hạch toán vào kỳ này (FR-PAY-005).</summary>
public sealed record CarriedAdjustment(Guid AdjustmentId, Guid OriginalLineId, decimal Amount);

public enum ComponentKind
{
    Earning,
    Deduction,
}

public sealed record PayComponent(string Code, ComponentKind Kind, decimal Amount);

/// <summary>Kết quả tính một người; <see cref="Errors"/> khác rỗng thì không dùng được để trình duyệt.</summary>
public sealed record PayResult(string? PositionCode, decimal BaseSalary, decimal PaidDays, int OvertimeMinutes, IReadOnlyList<PayComponent> Components,
    decimal Gross, decimal Deductions, decimal Net, IReadOnlyList<string> Errors);

/// <summary>
/// Tính lương một người (FR-PAY-003). Hàm thuần, làm tròn đồng (MidpointRounding.AwayFromZero) ở từng thành phần:
/// <code>
/// ngày hưởng lương = ngày Present + Late_Or_Early + ngày Leave thuộc loại hưởng lương
/// lương ngày công   = lương cơ bản × ngày hưởng lương / ngày chuẩn
/// làm thêm          = lương cơ bản / ngày chuẩn / giờ chuẩn × giờ làm thêm đã duyệt × hệ số
/// tổng thu nhập     = lương ngày công + phụ cấp + làm thêm + khoản phát sinh dương + điều chỉnh dương
/// khấu trừ          = Σ tỷ lệ × (lương cơ bản | tổng thu nhập) + khoản phát sinh âm + điều chỉnh âm
/// thực lĩnh         = tổng thu nhập − khấu trừ
/// </code>
/// </summary>
public static class PayrollCalculator
{
    private static decimal R(decimal value) => Math.Round(value, 0, MidpointRounding.AwayFromZero);

    public static PayResult Calculate(PayrollFormula formula, string? positionCode, IReadOnlyCollection<AttendanceDay> days,
        IReadOnlyCollection<PayrollItem> items, IReadOnlyCollection<CarriedAdjustment> adjustments)
    {
        var errors = new List<string>();
        decimal baseSalary = 0;
        // Lỗi lưu trong đầu vào dòng lương (CSDL) và hiển thị theo ngôn ngữ người xem (B12, ADR-0013): LocalizedText.Render khi đọc.
        if (positionCode is null) errors.Add(LocalizedText.Encode("Không xác định được vị trí công tác chính cuối kỳ."));
        else if (!formula.BaseSalaryByPosition.TryGetValue(positionCode, out baseSalary))
            errors.Add(LocalizedText.Encode("Chưa có bậc lương cho vị trí '{0}'.", positionCode));

        var paidDays = days.Count(d => d.Status is "Present" or "Late_Or_Early"
                                       || (d.Status == "Leave" && d.LeaveType is not null
                                           && formula.PaidLeaveTypes.Contains(d.LeaveType, StringComparer.OrdinalIgnoreCase)));
        var overtime = days.Sum(d => d.ApprovedOvertimeMinutes);
        var components = new List<PayComponent> { new("BASE", ComponentKind.Earning, R(baseSalary * paidDays / formula.StandardDays)) };

        foreach (var allowance in formula.Allowances.Where(a => a.Positions is not { Count: > 0 }
                                                                || (positionCode is not null && a.Positions.Contains(positionCode, StringComparer.OrdinalIgnoreCase))))
            components.Add(new(allowance.Code, ComponentKind.Earning,
                R(allowance.Prorated ? allowance.Amount * paidDays / formula.StandardDays : allowance.Amount)));

        if (overtime > 0)
            components.Add(new("OVERTIME", ComponentKind.Earning,
                R(baseSalary / formula.StandardDays / formula.StandardHoursPerDay * overtime / 60m * formula.OvertimeMultiplier)));

        foreach (var item in items)
            components.Add(new(item.Code, item.Amount >= 0 ? ComponentKind.Earning : ComponentKind.Deduction, R(Math.Abs(item.Amount))));
        foreach (var adjustment in adjustments)
            components.Add(new($"ADJ:{adjustment.AdjustmentId:N}", adjustment.Amount >= 0 ? ComponentKind.Earning : ComponentKind.Deduction,
                R(Math.Abs(adjustment.Amount))));

        var gross = components.Where(c => c.Kind == ComponentKind.Earning).Sum(c => c.Amount);
        foreach (var deduction in formula.Deductions)
            components.Add(new(deduction.Code, ComponentKind.Deduction, R(deduction.Rate * (deduction.Base == DeductionBase.Gross ? gross : baseSalary))));
        var deductions = components.Where(c => c.Kind == ComponentKind.Deduction).Sum(c => c.Amount);

        return new PayResult(positionCode, baseSalary, paidDays, overtime, components, gross, deductions, gross - deductions, errors);
    }
}
