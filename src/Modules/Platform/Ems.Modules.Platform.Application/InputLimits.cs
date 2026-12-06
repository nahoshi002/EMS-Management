using Ems.BuildingBlocks.Application.Validation;
using FluentValidation;
using Ems.Modules.Platform.Application.Definitions;
using Ems.Modules.Platform.Application.Settings;
using System.Text.Json;

namespace Ems.Modules.Platform.Application;

// Chốt bảo mật 2026-12-06 (rà soát kiểm tra đầu vào): giới hạn kích thước dữ liệu gửi lên – một lệnh không được giữ transaction / bộ nhớ vô hạn.
// Mức giới hạn đặt rộng hơn nhu cầu nghiệp vụ thực tế của bệnh viện; vượt thì báo lỗi theo trường (400), không ghi gì.

internal sealed class SaveSystemSettingsLimitsValidator : AbstractValidator<SaveSystemSettingsCommand>
{
    public SaveSystemSettingsLimitsValidator()
    {
        RuleFor(x => x.Changes).MaxItems(500);
    }
}

internal sealed class CreateWorkflowVersionLimitsValidator : AbstractValidator<CreateWorkflowVersionCommand>
{
    public CreateWorkflowVersionLimitsValidator()
    {
        RuleFor(x => x.Definition).WorkflowDefinition();
    }
}

internal sealed class UpdateWorkflowVersionLimitsValidator : AbstractValidator<UpdateWorkflowVersionCommand>
{
    public UpdateWorkflowVersionLimitsValidator()
    {
        RuleFor(x => x.Definition).WorkflowDefinition();
    }
}

internal static class WorkflowDefinitionRules
{
    public const int MaxLength = 64 * 1024;
    public const int MaxSteps = 50;

    /// <summary>Định nghĩa quy trình tối đa 64 KB và 50 bước (JSON sai cú pháp để phần đọc định nghĩa báo lỗi chi tiết như cũ).</summary>
    public static IRuleBuilderOptions<T, string> WorkflowDefinition<T>(this IRuleBuilder<T, string> rule) =>
        rule.Must(d => d is null || d.Length <= MaxLength).WithMessage(_ => Texts.T("Định nghĩa quy trình tối đa 64 KB."))
            .Must(d => StepCount(d) <= MaxSteps).WithMessage(_ => Texts.T("Quy trình tối đa 50 bước."));

    private static int StepCount(string? definition)
    {
        if (string.IsNullOrWhiteSpace(definition) || definition.Length > MaxLength) return 0;
        try
        {
            using var doc = JsonDocument.Parse(definition);
            return doc.RootElement.ValueKind == JsonValueKind.Object && doc.RootElement.TryGetProperty("steps", out var steps)
                && steps.ValueKind == JsonValueKind.Array ? steps.GetArrayLength() : 0;
        }
        catch (JsonException)
        {
            return 0;
        }
    }
}
