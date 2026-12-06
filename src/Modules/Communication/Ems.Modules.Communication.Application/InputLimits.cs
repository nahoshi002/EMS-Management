using Ems.BuildingBlocks.Application.Validation;
using FluentValidation;
using Ems.Modules.Communication.Application.Campaigns;
using Ems.Modules.Communication.Application.Templates;

namespace Ems.Modules.Communication.Application;

// Chốt bảo mật 2026-12-06 (rà soát kiểm tra đầu vào): giới hạn kích thước dữ liệu gửi lên – một lệnh không được giữ transaction / bộ nhớ vô hạn.
// Mức giới hạn đặt rộng hơn nhu cầu nghiệp vụ thực tế của bệnh viện; vượt thì báo lỗi theo trường (400), không ghi gì.

internal sealed class AddEmailRecipientsLimitsValidator : AbstractValidator<AddEmailRecipientsCommand>
{
    public AddEmailRecipientsLimitsValidator()
    {
        RuleFor(x => x.EmployeeIds).MaxItems(500);
        RuleFor(x => x.Addresses).MaxItems(1_000);
        RuleFor(x => x.ContactIds).MaxItems(500);
        RuleFor(x => x.CustomerIds).MaxItems(500);
        RuleFor(x => x.Values).MaxItems(100);
    }
}

internal sealed class CreateEmailCampaignLimitsValidator : AbstractValidator<CreateEmailCampaignCommand>
{
    public CreateEmailCampaignLimitsValidator()
    {
        RuleFor(x => x.Body).OptionalText(MaxBody.Value);
    }
}

internal sealed class UpdateEmailCampaignLimitsValidator : AbstractValidator<UpdateEmailCampaignCommand>
{
    public UpdateEmailCampaignLimitsValidator()
    {
        RuleFor(x => x.Body).MaximumLength(MaxBody.Value).WithMessage(_ => Texts.T("Nội dung email tối đa 200.000 ký tự."));
    }
}

internal sealed class CreateEmailTemplateVersionLimitsValidator : AbstractValidator<CreateEmailTemplateVersionCommand>
{
    public CreateEmailTemplateVersionLimitsValidator()
    {
        RuleFor(x => x.Body).MaximumLength(MaxBody.Value).WithMessage(_ => Texts.T("Nội dung email tối đa 200.000 ký tự."));
        RuleFor(x => x.AllowedVariables).MaxItems(50);
    }
}

internal sealed class UpdateEmailTemplateVersionLimitsValidator : AbstractValidator<UpdateEmailTemplateVersionCommand>
{
    public UpdateEmailTemplateVersionLimitsValidator()
    {
        RuleFor(x => x.Body).MaximumLength(MaxBody.Value).WithMessage(_ => Texts.T("Nội dung email tối đa 200.000 ký tự."));
        RuleFor(x => x.AllowedVariables).MaxItems(50);
    }
}

/// <summary>Nội dung email tối đa 200.000 ký tự (thư HTML dài nhất thực tế vài chục nghìn ký tự; nội dung được nhân theo số người nhận khi gửi).</summary>
internal static class MaxBody
{
    public const int Value = 200_000;
}
