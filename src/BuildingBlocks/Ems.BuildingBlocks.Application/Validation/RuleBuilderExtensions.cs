using FluentValidation;

namespace Ems.BuildingBlocks.Application.Validation;

/// <summary>Quy tắc kiểm tra dùng lại theo độ dài cột trong sổ dữ liệu 06.</summary>
public static class RuleBuilderExtensions
{
    public static IRuleBuilderOptions<T, string> RequiredText<T>(this IRuleBuilder<T, string> rule, int maxLength) =>
        rule.Must(v => !string.IsNullOrWhiteSpace(v)).WithMessage(_ => Texts.T("Trường {PropertyName} là bắt buộc."))
            .MaximumLength(maxLength).WithMessage(_ => Texts.T("Trường {PropertyName} tối đa {MaxLength} ký tự."));

    public static IRuleBuilderOptions<T, string?> OptionalText<T>(this IRuleBuilder<T, string?> rule, int maxLength) =>
        rule.MaximumLength(maxLength).WithMessage(_ => Texts.T("Trường {PropertyName} tối đa {MaxLength} ký tự."));

    public static IRuleBuilderOptions<T, Guid> RequiredId<T>(this IRuleBuilder<T, Guid> rule) =>
        rule.NotEqual(Guid.Empty).WithMessage(_ => Texts.T("Trường {PropertyName} là bắt buộc."));

    public static IRuleBuilderOptions<T, Guid?> OptionalId<T>(this IRuleBuilder<T, Guid?> rule) =>
        rule.Must(v => v is null || v != Guid.Empty).WithMessage(_ => Texts.T("Trường {PropertyName} không hợp lệ."));

    public static IRuleBuilderOptions<T, string> Reason<T>(this IRuleBuilder<T, string> rule, int maxLength = 500) =>
        rule.RequiredText(maxLength);

    /// <summary>
    /// Chốt bảo mật 2026-12-06: danh sách gửi lên giới hạn số phần tử – một lệnh không được kéo dài transaction / bộ nhớ vô hạn (DoS bởi người có quyền).
    /// </summary>
    public static IRuleBuilderOptions<T, TCollection> MaxItems<T, TCollection>(this IRuleBuilder<T, TCollection> rule, int max)
        where TCollection : System.Collections.IEnumerable? =>
        rule.Must(c => c is null || c.Cast<object?>().Take(max + 1).Count() <= max)
            .WithMessage(_ => Texts.F("Trường {0} tối đa {1} mục mỗi lần.", "{PropertyName}", max.ToString("N0", System.Globalization.CultureInfo.GetCultureInfo("vi-VN"))));
}
