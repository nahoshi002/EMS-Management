using System.Globalization;
using Microsoft.AspNetCore.Http;

namespace Ems.BuildingBlocks.Web.Http;

/// <summary>
/// Ngôn ngữ của request (ADR-0013): web/app gửi <c>Accept-Language: vi|en</c> theo ngôn ngữ người dùng chọn (lưu theo tài khoản). Trang đăng nhập
/// của máy chủ còn đọc cookie <see cref="CookieName"/>. Không có / không hỗ trợ → tiếng Việt.
/// Chỉ đổi <c>CurrentUICulture</c> (FluentValidation dùng cho câu mặc định) – KHÔNG đổi <c>CurrentCulture</c> để định dạng số/ngày trong tệp xuất giữ nguyên.
/// </summary>
public sealed class RequestLanguageMiddleware(RequestDelegate next)
{
    public const string CookieName = "ems.lang";

    public async Task InvokeAsync(HttpContext context)
    {
        var language = Languages.FromAcceptLanguage(context.Request.Headers.AcceptLanguage.ToString())
            ?? Languages.Match(context.Request.Cookies[CookieName])
            ?? Languages.Default;
        var previousUi = CultureInfo.CurrentUICulture;
        using (LanguageContext.Use(language))
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(language == Languages.English ? "en" : "vi");
            try
            {
                await next(context);
            }
            finally
            {
                CultureInfo.CurrentUICulture = previousUi;
            }
        }
    }
}
