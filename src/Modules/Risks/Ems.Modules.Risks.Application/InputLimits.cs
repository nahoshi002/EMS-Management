using Ems.BuildingBlocks.Application.Validation;
using FluentValidation;
using Ems.Modules.Risks.Application.Incidents;

namespace Ems.Modules.Risks.Application;

// Chốt bảo mật 2026-12-06 (rà soát kiểm tra đầu vào): giới hạn kích thước dữ liệu gửi lên – một lệnh không được giữ transaction / bộ nhớ vô hạn.
// Mức giới hạn đặt rộng hơn nhu cầu nghiệp vụ thực tế của bệnh viện; vượt thì báo lỗi theo trường (400), không ghi gì.

internal sealed class SubmitIncidentAnalysisLimitsValidator : AbstractValidator<SubmitIncidentAnalysisCommand>
{
    public SubmitIncidentAnalysisLimitsValidator()
    {
        RuleFor(x => x.RootCause).MaximumLength(4_000).WithMessage(_ => Texts.T("Nguyên nhân gốc tối đa 4.000 ký tự."));
        RuleFor(x => x.Conclusion).MaximumLength(4_000).WithMessage(_ => Texts.T("Kết luận tối đa 4.000 ký tự."));
    }
}
