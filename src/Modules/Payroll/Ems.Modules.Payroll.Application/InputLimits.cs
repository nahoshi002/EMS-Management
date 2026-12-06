using Ems.BuildingBlocks.Application.Validation;
using FluentValidation;
using Ems.Modules.Payroll.Application.Periods;
using Ems.Modules.Payroll.Application.Policies;

namespace Ems.Modules.Payroll.Application;

// Chốt bảo mật 2026-12-06 (rà soát kiểm tra đầu vào): giới hạn kích thước dữ liệu gửi lên – một lệnh không được giữ transaction / bộ nhớ vô hạn.
// Mức giới hạn đặt rộng hơn nhu cầu nghiệp vụ thực tế của bệnh viện; vượt thì báo lỗi theo trường (400), không ghi gì.

internal sealed class ReconcilePaymentBatchLimitsValidator : AbstractValidator<ReconcilePaymentBatchCommand>
{
    public ReconcilePaymentBatchLimitsValidator()
    {
        RuleFor(x => x.UnpaidEmployeeIds).MaxItems(5_000);
        RuleFor(x => x.Note).OptionalText(1_000);
    }
}

internal sealed class SetPayrollItemsLimitsValidator : AbstractValidator<SetPayrollItemsCommand>
{
    public SetPayrollItemsLimitsValidator()
    {
        RuleFor(x => x.Items).MaxItems(50_000);
    }
}

internal sealed class TestSalaryPolicyLimitsValidator : AbstractValidator<TestSalaryPolicyCommand>
{
    public TestSalaryPolicyLimitsValidator()
    {
        RuleFor(x => x.Cases).MaxItems(200);
    }
}
