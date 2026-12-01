using System.Security.Claims;
using Ems.BuildingBlocks.Web.Security;
using Ems.Modules.Security.Application.Credentials;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Ems.Modules.Security.Infrastructure.Auth;

/// <summary>
/// Trang đăng nhập và đổi mật khẩu do API hiển thị (KT-01). Form đọc thủ công (không [FromForm]) và tự kiểm antiforgery, để không
/// bật middleware antiforgery cho toàn API (API dùng Bearer token).
/// </summary>
public static class AccountEndpoints
{
    public const string LoginPath = "/account/login";
    public const string ChangePasswordPath = "/account/change-password";
    public const string ExpiringPath = "/account/password-expiring";
    public const string CssPath = "/account/site.css";

    private static readonly TimeZoneInfo VietnamTime = TimeZoneInfo.FindSystemTimeZoneById("Asia/Ho_Chi_Minh");

    public static IEndpointRouteBuilder MapAccountEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/account").AllowAnonymous().ExcludeFromDescription();
        // Đa ngôn ngữ (ADR-0013): trang chạy trong ngôn ngữ chọn theo ?lang → ui_locales của yêu cầu đăng nhập → cookie → Accept-Language.
        group.AddEndpointFilter(async (context, next) =>
        {
            var http = context.HttpContext;
            var language = PageLanguage(http);
            if (HttpMethods.IsGet(http.Request.Method)) // POST form không có returnUrl trên URL → nhớ ngôn ngữ trang GET
                http.Response.Cookies.Append(Ems.BuildingBlocks.Web.Http.RequestLanguageMiddleware.CookieName, language,
                    new CookieOptions { HttpOnly = true, SameSite = SameSiteMode.Lax, Secure = http.Request.IsHttps, MaxAge = TimeSpan.FromDays(365) });
            using (LanguageContext.Use(language)) return await next(context);
        });

        group.MapGet("/site.css", () => Results.Text(AccountPages.Css, "text/css; charset=utf-8"));

        group.MapGet("/login", (HttpContext http, IAntiforgery antiforgery, IConfiguration configuration, string? returnUrl) =>
            Html(http, AccountPages.Login(Token(http, antiforgery), SafeReturnUrl(returnUrl),
                configuration["Auth:Oidc:DefaultCompanyCode"], null, null, null)));

        group.MapPost("/login", LoginAsync);

        group.MapGet("/change-password", async (HttpContext http, IAntiforgery antiforgery, string? returnUrl) =>
        {
            var principal = await AuthenticateAsync(http);
            if (principal is null) return LoginRedirect(http);
            return Html(http, AccountPages.ChangePassword(Token(http, antiforgery), SafeReturnUrl(returnUrl), Login(principal),
                MustChange(principal) ? Texts.T("Bạn cần đổi mật khẩu trước khi tiếp tục (lần đăng nhập đầu, mật khẩu tạm hoặc mật khẩu đã quá 6 tháng).") : null,
                null));
        });

        group.MapPost("/change-password", ChangePasswordAsync);

        group.MapGet("/password-expiring", (HttpContext http, int days, string? returnUrl) =>
        {
            var target = SafeReturnUrl(returnUrl);
            return Html(http, AccountPages.Expiring(days, $"{ChangePasswordPath}?returnUrl={Uri.EscapeDataString(target)}", target));
        });

        return app;
    }

    private static async Task<IResult> LoginAsync(HttpContext http, IAntiforgery antiforgery, PasswordSignInService signIn, CancellationToken ct)
    {
        var form = await http.Request.ReadFormAsync(ct);
        var returnUrl = SafeReturnUrl(form["returnUrl"]);
        string companyCode = form["companyCode"].ToString(), loginName = form["loginName"].ToString();

        IResult Page(string? error, string? warning = null) =>
            Html(http, AccountPages.Login(Token(http, antiforgery), returnUrl, companyCode, loginName, error, warning));

        if (!await antiforgery.IsRequestValidAsync(http)) return Page(Texts.T("Phiên của trang đã hết hạn. Vui lòng nhập lại."));

        var result = await signIn.SignInAsync(companyCode, loginName, form["password"], ct);
        switch (result.Status)
        {
            case SignInStatus.InvalidCredentials:
                return Page(Texts.T("Mã công ty, tên đăng nhập hoặc mật khẩu không đúng."));
            case SignInStatus.WrongPassword:
                return Page(Texts.F("Mã công ty, tên đăng nhập hoặc mật khẩu không đúng. Còn {0} lần thử trước khi tài khoản bị tạm khóa.", result.RemainingAttempts));
            case SignInStatus.TemporarilyLocked:
                var until = TimeZoneInfo.ConvertTime(result.LockedUntil!.Value, VietnamTime);
                return Page(Texts.F("Tài khoản tạm khóa do nhập sai mật khẩu nhiều lần. Thử lại sau {0:HH:mm} ngày {0:dd/MM/yyyy}.", until),
                    result.FinalWarning ? Texts.T("Cảnh báo: sau thời gian khóa này, nếu nhập sai thêm một lần tài khoản sẽ bị khóa vĩnh viễn (phải nhờ quản trị mở khóa).") : null);
            case SignInStatus.AccountLocked:
                return Page(Texts.T("Tài khoản đã bị khóa. Vui lòng liên hệ quản trị hệ thống để mở khóa."));
        }

        var identity = new ClaimsIdentity(
        [
            new Claim(EmsClaimTypes.Subject, result.UserId!.Value.ToString()),
            new Claim(EmsClaimTypes.CompanyId, result.CompanyId!.Value.ToString()),
            new Claim(EmsClaimTypes.LoginName, result.LoginName!),
        ], OidcServerSetup.LoginScheme, EmsClaimTypes.LoginName, null);
        if (result.MustChange) identity.AddClaim(new Claim(OidcServerSetup.MustChangeClaim, "true"));
        await http.SignInAsync(OidcServerSetup.LoginScheme, new ClaimsPrincipal(identity));

        if (result.MustChange) return Results.Redirect($"{ChangePasswordPath}?returnUrl={Uri.EscapeDataString(returnUrl)}");
        if (result.DaysUntilExpiry is { } days)
            return Results.Redirect($"{ExpiringPath}?days={days}&returnUrl={Uri.EscapeDataString(returnUrl)}");
        return Results.Redirect(returnUrl);
    }

    private static async Task<IResult> ChangePasswordAsync(HttpContext http, IAntiforgery antiforgery, PasswordSignInService signIn,
        CancellationToken ct)
    {
        var principal = await AuthenticateAsync(http);
        if (principal is null) return LoginRedirect(http);

        var form = await http.Request.ReadFormAsync(ct);
        var returnUrl = SafeReturnUrl(form["returnUrl"]);
        IResult Page(string error) => Html(http, AccountPages.ChangePassword(Token(http, antiforgery), returnUrl, Login(principal), null, error));

        if (!await antiforgery.IsRequestValidAsync(http)) return Page(Texts.T("Phiên của trang đã hết hạn. Vui lòng nhập lại."));
        if (form["newPassword"] != form["confirmPassword"]) return Page(Texts.T("Mật khẩu nhập lại không khớp."));

        var companyId = Guid.Parse(principal.FindFirstValue(EmsClaimTypes.CompanyId)!);
        var userId = Guid.Parse(principal.FindFirstValue(EmsClaimTypes.Subject)!);
        var changed = await signIn.ChangePasswordAsync(companyId, userId, form["currentPassword"], form["newPassword"], ct);
        if (changed.IsFailure) return Page(Texts.T(changed.Error.Message));

        // Phiên đăng nhập mới không còn cờ "phải đổi mật khẩu".
        var identity = new ClaimsIdentity(principal.Claims.Where(c => c.Type != OidcServerSetup.MustChangeClaim),
            OidcServerSetup.LoginScheme, EmsClaimTypes.LoginName, null);
        await http.SignInAsync(OidcServerSetup.LoginScheme, new ClaimsPrincipal(identity));

        return returnUrl == "/"
            ? Html(http, AccountPages.Message(Texts.T("Đã đổi mật khẩu"), Texts.T("Mật khẩu mới có hiệu lực từ lần đăng nhập kế tiếp."), "/", Texts.T("Về trang chủ")))
            : Results.Redirect(returnUrl);
    }

    internal static async Task<ClaimsPrincipal?> AuthenticateAsync(HttpContext http)
    {
        var result = await http.AuthenticateAsync(OidcServerSetup.LoginScheme);
        return result.Succeeded ? result.Principal : null;
    }

    internal static bool MustChange(ClaimsPrincipal principal) => principal.HasClaim(c => c.Type == OidcServerSetup.MustChangeClaim);

    private static string Login(ClaimsPrincipal principal) => principal.FindFirstValue(EmsClaimTypes.LoginName) ?? "";

    private static IResult LoginRedirect(HttpContext http) =>
        Results.Redirect($"{LoginPath}?returnUrl={Uri.EscapeDataString(http.Request.Path + http.Request.QueryString)}");

    private static string Token(HttpContext http, IAntiforgery antiforgery) => antiforgery.GetAndStoreTokens(http).RequestToken!;

    /// <summary>Chỉ cho quay về đường dẫn cùng nguồn (chặn open redirect qua returnUrl).</summary>
    internal static string SafeReturnUrl(string? returnUrl) =>
        !string.IsNullOrEmpty(returnUrl) && returnUrl[0] == '/' && (returnUrl.Length == 1 || (returnUrl[1] != '/' && returnUrl[1] != '\\'))
            ? returnUrl
            : "/";

    private static IResult Html(HttpContext http, string html)
    {
        http.Response.Headers.CacheControl = "no-store";
        http.Response.Headers["X-Frame-Options"] = "DENY";
        return Results.Content(html.Replace(AccountPages.LanguageSwitch, LanguageLinks(http)), "text/html; charset=utf-8");
    }

    /// <summary>Ngôn ngữ trang: ?lang → ui_locales trong returnUrl (yêu cầu /connect/authorize của web/app) → cookie → Accept-Language → tiếng Việt.</summary>
    internal static string PageLanguage(HttpContext http)
    {
        if (Languages.Match(http.Request.Query["lang"]) is { } chosen) return chosen;
        var returnUrl = http.Request.Query["returnUrl"].ToString();
        var q = returnUrl.IndexOf('?');
        if (q >= 0 && Microsoft.AspNetCore.WebUtilities.QueryHelpers.ParseQuery(returnUrl[q..]).TryGetValue("ui_locales", out var locales)
            && locales.ToString().Split(' ').Select(Languages.Match).FirstOrDefault(l => l is not null) is { } requested)
            return requested;
        return Languages.Match(http.Request.Cookies[Ems.BuildingBlocks.Web.Http.RequestLanguageMiddleware.CookieName])
            ?? Languages.FromAcceptLanguage(http.Request.Headers.AcceptLanguage.ToString())
            ?? Languages.Default;
    }

    /// <summary>"Tiếng Việt · English" – giữ nguyên tham số trang (returnUrl…), đổi lang. Trang POST quay về đúng đường dẫn GET.</summary>
    private static string LanguageLinks(HttpContext http)
    {
        var query = Microsoft.AspNetCore.WebUtilities.QueryHelpers.ParseQuery(http.Request.QueryString.Value)
            .Where(p => p.Key != "lang").ToDictionary(p => p.Key, p => p.Value);
        string Link(string code, string label)
        {
            if (code == LanguageContext.Current) return $"<b>{label}</b>";
            var url = Microsoft.AspNetCore.WebUtilities.QueryHelpers.AddQueryString(http.Request.Path,
                query.Append(new("lang", code)).Select(p => new KeyValuePair<string, string?>(p.Key, p.Value.ToString())));
            return $"<a href=\"{System.Net.WebUtility.HtmlEncode(url)}\" lang=\"{code}\">{label}</a>";
        }
        return $"<p class=\"lang\">{Link(Languages.Vietnamese, "Tiếng Việt")}·{Link(Languages.English, "English")}</p>";
    }
}
