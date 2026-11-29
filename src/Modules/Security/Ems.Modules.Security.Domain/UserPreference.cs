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
}
