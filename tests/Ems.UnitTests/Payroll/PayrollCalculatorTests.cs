using Ems.Modules.Payroll.Domain;

namespace Ems.UnitTests.Payroll;

/// <summary>Bộ tính lương thuần và công thức khai báo (FR-PAY-002, FR-PAY-003, BR-TIME-02).</summary>
public sealed class PayrollCalculatorTests
{
    private const string Json = """
        {
          "standardDays": 26, "standardHoursPerDay": 8,
          "baseSalaryByPosition": { "DD": 8000000, "BS": 15000000 },
          "paidLeaveTypes": ["Annual"],
          "allowances": [ { "code": "AN_TRUA", "amount": 730000, "prorated": true }, { "code": "PC_CHUC_VU", "amount": 1000000, "positions": ["BS"] } ],
          "overtimeMultiplier": 1.5,
          "deductions": [ { "code": "BHXH", "rate": 0.105, "base": "BaseSalary" } ]
        }
        """;

    private static PayrollFormula Formula => PayrollFormula.Parse(Json).Value;

    private static List<AttendanceDay> Days(int present, int annual, int unpaid, int absent, int overtimeMinutes) =>
        Enumerable.Range(0, present).Select(_ => new AttendanceDay(default, "Present", 0, null))
            .Concat(Enumerable.Range(0, annual).Select(_ => new AttendanceDay(default, "Leave", 0, "Annual")))
            .Concat(Enumerable.Range(0, unpaid).Select(_ => new AttendanceDay(default, "Leave", 0, "Unpaid")))
            .Concat(Enumerable.Range(0, absent).Select(_ => new AttendanceDay(default, "Absent", 0, null)))
            .Append(new AttendanceDay(default, "Late_Or_Early", overtimeMinutes, null)).ToList();

    [Fact]
    public void FR_PAY_003_components_follow_declared_formula()
    {
        var result = PayrollCalculator.Calculate(Formula, "DD", Days(21, 2, 1, 1, 120),
            [new PayrollItem("THUONG", 1_000_000), new PayrollItem("KT_KHAC", -200_000)], []);

        Assert.Empty(result.Errors);
        Assert.Equal(24, result.PaidDays); // 21 + 1 muộn/sớm + 2 phép năm; nghỉ không lương và vắng không tính
        decimal C(string code) => result.Components.Single(c => c.Code == code).Amount;
        Assert.Equal(7_384_615m, C("BASE"));          // 8.000.000 × 24 / 26
        Assert.Equal(673_846m, C("AN_TRUA"));          // phụ cấp chia theo ngày công
        Assert.Equal(115_385m, C("OVERTIME"));         // 8.000.000 / 26 / 8 × 2 giờ × 1,5 – chỉ giờ làm thêm ĐÃ DUYỆT
        Assert.Equal(840_000m, C("BHXH"));             // 10,5% lương cơ bản
        Assert.DoesNotContain(result.Components, c => c.Code == "PC_CHUC_VU"); // phụ cấp chỉ cho vị trí BS
        Assert.Equal(7_384_615m + 673_846m + 115_385m + 1_000_000m, result.Gross);
        Assert.Equal(840_000m + 200_000m, result.Deductions);
        Assert.Equal(result.Gross - result.Deductions, result.Net);
    }

    [Fact]
    public void Same_inputs_give_same_result_and_formula_hash()
    {
        var a = PayrollCalculator.Calculate(Formula, "BS", Days(26, 0, 0, 0, 0), [], []);
        var b = PayrollCalculator.Calculate(PayrollFormula.Parse(Json).Value, "BS", Days(26, 0, 0, 0, 0), [], []);
        Assert.Equal(a.Net, b.Net);
        Assert.Equal(Formula.Hash(), PayrollFormula.Parse(Formula.ToJson()).Value.Hash());
    }

    [Fact]
    public void FR_PAY_005_carried_adjustments_are_earning_or_deduction()
    {
        var id = Guid.NewGuid();
        var result = PayrollCalculator.Calculate(Formula, "DD", Days(0, 0, 0, 0, 0),
            [], [new CarriedAdjustment(id, Guid.NewGuid(), 500_000), new CarriedAdjustment(Guid.NewGuid(), Guid.NewGuid(), -100_000)]);
        Assert.Contains(result.Components, c => c.Code == $"ADJ:{id:N}" && c.Kind == ComponentKind.Earning && c.Amount == 500_000);
        Assert.Contains(result.Components, c => c.Kind == ComponentKind.Deduction && c.Amount == 100_000);
    }

    [Fact]
    public void Missing_position_or_salary_step_is_an_error_not_a_zero_salary()
    {
        Assert.NotEmpty(PayrollCalculator.Calculate(Formula, null, Days(26, 0, 0, 0, 0), [], []).Errors);
        Assert.Contains("KTV", PayrollCalculator.Calculate(Formula, "KTV", Days(26, 0, 0, 0, 0), [], []).Errors.Single());
    }

    [Theory]
    [InlineData("""{ "baseSalaryByPosition": {} }""")]
    [InlineData("""{ "baseSalaryByPosition": { "DD": 1 }, "standardDays": 0 }""")]
    [InlineData("""{ "baseSalaryByPosition": { "DD": 1 }, "deductions": [ { "code": "X", "rate": 1.5 } ] }""")]
    [InlineData("""{ "baseSalaryByPosition": { "DD": 1 }, "allowances": [ { "code": "X", "amount": 1 } ], "deductions": [ { "code": "x", "rate": 0.1 } ] }""")]
    [InlineData("không phải json")]
    public void FR_PAY_002_invalid_formula_is_rejected(string json) =>
        Assert.Equal("PAY_FORMULA_INVALID", PayrollFormula.Parse(json).Error.Code);
}
