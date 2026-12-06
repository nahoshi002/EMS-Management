using Ems.SharedKernel.Domain;
using Ems.SharedKernel.Results;

namespace Ems.Modules.Security.Domain;

/// <summary>
/// [Security].[User_Preference] – tùy chọn cá nhân của tài khoản (2026-11-29): ngôn ngữ giao diện. Web/app lấy ngôn ngữ này khi đăng nhập trên máy mới;
/// Worker tạo thông báo/push/email hệ thống theo ngôn ngữ người nhận. Không có dòng = tiếng Việt.
/// </summary>
public sealed partial class UserPreference
{
    public static readonly Error LanguageNotSupported =
        Error.Validation("language", "Ngôn ngữ không hỗ trợ (vi hoặc en).");

    public static UserPreference Create(Guid companyId, Guid userId, string language)
    {
        var preference = new UserPreference
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            UserId = Guard.Required(userId, "userId"),
        };
        preference.SetLanguage(language);
        return preference;
    }

    public void SetLanguage(string language)
    {
        var code = Languages.Match(language);
        Guard.Against(code is null, LanguageNotSupported);
        Language = code!;
    }

    /// <summary>Chế độ giao diện (2026-12-06, chủ dự án: thêm nền tối): sáng, tối hoặc theo cài đặt của máy.</summary>
    public static readonly IReadOnlyList<string> ThemeModes = ["light", "dark", "system"];

    public static readonly Error ThemeNotSupported =
        Error.Validation("theme", "Chế độ giao diện không hỗ trợ (light, dark hoặc system).");

    public const string DefaultTheme = "system";

    /// <summary>Mã chế độ hợp lệ (không phân biệt hoa thường) hoặc null.</summary>
    public static string? MatchTheme(string? theme) =>
        ThemeModes.FirstOrDefault(m => string.Equals(m, theme?.Trim(), StringComparison.OrdinalIgnoreCase));

    public void SetTheme(string theme)
    {
        var code = MatchTheme(theme);
        Guard.Against(code is null, ThemeNotSupported);
        Theme = code;
    }
}
