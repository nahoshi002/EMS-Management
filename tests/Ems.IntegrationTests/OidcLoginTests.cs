using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Ems.Modules.Security.Application.Credentials;
using Ems.Modules.Security.Domain;
using Ems.Modules.Security.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Ems.IntegrationTests;

/// <summary>
/// KT-01 (chốt 2026-11-22): đăng nhập thật qua máy chủ OIDC trong API – mã ủy quyền + PKCE, buộc đổi mật khẩu lần đầu, refresh token,
/// khóa tài khoản chặn ngay token cũ và refresh token (FR-IAM-007), khóa tăng dần khi sai, redirect lạ bị từ chối.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed partial class OidcLoginTests(EmsApiFixture api)
{
    private const string ClientId = "ems-web";
    private const string RedirectUri = "http://localhost:5173/auth/callback";
    private const string TempPassword = "Tam-Thoi#2026";
    private const string NewPassword = "Moi-Hon#2026";

    [GeneratedRegex("name=\"__af\" value=\"([^\"]+)\"")]
    private static partial Regex AntiforgeryField();

    /// <summary>Tài khoản mới có mật khẩu tạm (bước 3 sẽ có API "Cấp mật khẩu tạm"; ở đây ghi thẳng qua DbContext).</summary>
    private async Task<Guid> UserWithTemporaryPasswordAsync(string login)
    {
        var admin = await api.ClientAsAsync("admin");
        var created = await admin.PostAsJsonAsync("/api/v1/User", new { loginName = login, type = "Service" });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var user = await created.Content.ReadFromJsonAsync<JsonElement>();
        var userId = user.GetProperty("id").GetGuid();

        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<SecurityDbContext>();
        var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher>();
        var companyId = await db.Users.IgnoreQueryFilters().Where(u => u.Id == userId).Select(u => u.CompanyId).SingleAsync();
        db.UserCredentials.Add(UserCredential.Issue(companyId, userId, hasher.Hash(TempPassword), DateTimeOffset.UtcNow));
        await db.SaveChangesAsync();
        return userId;
    }

    private static (string Verifier, string Challenge) Pkce()
    {
        var verifier = Base64Url(RandomNumberGenerator.GetBytes(32));
        return (verifier, Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes(verifier))));
    }

    private static string Base64Url(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static string AuthorizeUrl(string challenge, string redirectUri = RedirectUri) =>
        $"/connect/authorize?client_id={ClientId}&redirect_uri={Uri.EscapeDataString(redirectUri)}&response_type=code" +
        $"&scope={Uri.EscapeDataString("openid offline_access")}&state=st-1&code_challenge={challenge}&code_challenge_method=S256";

    private static string Location(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        return response.Headers.Location!.ToString();
    }

    private static async Task<HttpResponseMessage> PostFormAsync(HttpClient browser, string pageUrl, string action, Dictionary<string, string> fields)
    {
        var page = await (await browser.GetAsync(pageUrl)).Content.ReadAsStringAsync();
        fields["__af"] = WebUtility.HtmlDecode(AntiforgeryField().Match(page).Groups[1].Value);
        return await browser.PostAsync(action, new FormUrlEncodedContent(fields));
    }

    private static Task<HttpResponseMessage> LoginAsync(HttpClient browser, string loginPage, string login, string password)
    {
        var returnUrl = Uri.UnescapeDataString(loginPage[(loginPage.IndexOf("returnUrl=", StringComparison.Ordinal) + 10)..]);
        return PostFormAsync(browser, loginPage, "/account/login",
            new() { ["companyCode"] = "NAH", ["loginName"] = login, ["password"] = password, ["returnUrl"] = returnUrl });
    }

    private static async Task<JsonElement> TokenAsync(HttpClient client, Dictionary<string, string> form)
    {
        var response = await client.PostAsync("/connect/token", new FormUrlEncodedContent(form));
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(response.IsSuccessStatusCode, body.ToString());
        return body;
    }

    private HttpClient Bearer(string accessToken)
    {
        var client = api.CreateBrowser();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        return client;
    }

    [IntegrationFact]
    public async Task Code_flow_with_pkce_forces_first_password_change_then_issues_tokens_that_refresh_and_die_when_the_account_is_locked()
    {
        var userId = await UserWithTemporaryPasswordAsync("oidc_flow");
        var browser = api.CreateBrowser();
        var (verifier, challenge) = Pkce();

        // 1. Chưa đăng nhập → trang đăng nhập.
        var loginPage = Location(await browser.GetAsync(AuthorizeUrl(challenge)));
        Assert.StartsWith("/account/login?returnUrl=", loginPage);
        Assert.Contains("Đăng nhập EMS", await browser.GetStringAsync(loginPage));

        // 2. Mật khẩu tạm đúng → buộc đổi mật khẩu trước khi cấp mã.
        var changePage = Location(await LoginAsync(browser, loginPage, "oidc_flow", TempPassword));
        Assert.StartsWith("/account/change-password?returnUrl=", changePage);
        Assert.StartsWith("/account/change-password", Location(await browser.GetAsync(AuthorizeUrl(challenge)))); // authorize vẫn chặn
        var returnUrl = Uri.UnescapeDataString(changePage[(changePage.IndexOf("returnUrl=", StringComparison.Ordinal) + 10)..]);

        var weak = await PostFormAsync(browser, changePage, "/account/change-password", new()
            { ["currentPassword"] = TempPassword, ["newPassword"] = "khongcohoa1!", ["confirmPassword"] = "khongcohoa1!", ["returnUrl"] = returnUrl });
        Assert.Contains("chữ in hoa", await weak.Content.ReadAsStringAsync());

        var changed = await PostFormAsync(browser, changePage, "/account/change-password", new()
            { ["currentPassword"] = TempPassword, ["newPassword"] = NewPassword, ["confirmPassword"] = NewPassword, ["returnUrl"] = returnUrl });
        var callback = Location(await browser.GetAsync(Location(changed)));
        Assert.StartsWith(RedirectUri + "?", callback);
        var query = System.Web.HttpUtility.ParseQueryString(new Uri(callback).Query);
        Assert.Equal("st-1", query["state"]);

        // 3. Đổi mã lấy token (PKCE), gọi API.
        var tokens = await TokenAsync(browser, new()
        {
            ["grant_type"] = "authorization_code", ["code"] = query["code"]!, ["redirect_uri"] = RedirectUri,
            ["client_id"] = ClientId, ["code_verifier"] = verifier,
        });
        var me = await Bearer(tokens.GetProperty("access_token").GetString()!).GetFromJsonAsync<JsonElement>("/api/v1/Me");
        Assert.Equal(userId, me.GetProperty("userId").GetGuid());

        // 4. Refresh token xoay vòng cấp access token mới dùng được.
        var refreshed = await TokenAsync(browser, new()
            { ["grant_type"] = "refresh_token", ["refresh_token"] = tokens.GetProperty("refresh_token").GetString()!, ["client_id"] = ClientId });
        var refreshedClient = Bearer(refreshed.GetProperty("access_token").GetString()!);
        Assert.Equal(HttpStatusCode.OK, (await refreshedClient.GetAsync("/api/v1/Me")).StatusCode);

        // 5. Quản trị khóa tài khoản → token đang dùng 401 ngay, refresh token bị từ chối.
        var admin = await api.ClientAsAsync("admin");
        var current = await admin.GetAsync($"/api/v1/User/{userId}");
        var lockRequest = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/User/{userId}/Lock") { Content = JsonContent.Create(new { reason = "Kiểm thử KT-01" }) };
        lockRequest.Headers.IfMatch.Add(current.Headers.ETag!);
        Assert.Equal(HttpStatusCode.OK, (await admin.SendAsync(lockRequest)).StatusCode);

        Assert.Equal(HttpStatusCode.Unauthorized, (await refreshedClient.GetAsync("/api/v1/Me")).StatusCode);
        var denied = await browser.PostAsync("/connect/token", new FormUrlEncodedContent(new Dictionary<string, string>
            { ["grant_type"] = "refresh_token", ["refresh_token"] = refreshed.GetProperty("refresh_token").GetString()!, ["client_id"] = ClientId }));
        Assert.Equal(HttpStatusCode.BadRequest, denied.StatusCode);
        Assert.Equal("invalid_grant", (await denied.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("error").GetString());
    }

    [IntegrationFact]
    public async Task Five_wrong_passwords_lock_for_5_minutes_and_the_audit_log_never_holds_the_password_hash()
    {
        var userId = await UserWithTemporaryPasswordAsync("oidc_lock");
        var browser = api.CreateBrowser();
        var loginPage = Location(await browser.GetAsync(AuthorizeUrl(Pkce().Challenge)));

        for (var remaining = 4; remaining >= 1; remaining--)
        {
            var wrong = await (await LoginAsync(browser, loginPage, "oidc_lock", "Sai-Mat#Khau")).Content.ReadAsStringAsync();
            Assert.Contains($"Còn {remaining} lần thử", wrong);
        }
        Assert.Contains("Tài khoản tạm khóa", await (await LoginAsync(browser, loginPage, "oidc_lock", "Sai-Mat#Khau")).Content.ReadAsStringAsync());
        // Đang khóa: mật khẩu đúng cũng không vào được.
        Assert.Contains("Tài khoản tạm khóa", await (await LoginAsync(browser, loginPage, "oidc_lock", TempPassword)).Content.ReadAsStringAsync());

        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<SecurityDbContext>();
        var credential = await db.UserCredentials.IgnoreQueryFilters().AsNoTracking().SingleAsync(c => c.UserId == userId);
        Assert.Equal(1, credential.LockLevel);
        Assert.True(credential.LockedUntil > DateTimeOffset.UtcNow.AddMinutes(4));

        var audits = await db.AuditLogs.IgnoreQueryFilters().AsNoTracking().Where(a => a.ResourceId == userId || a.ResourceId == credential.Id)
            .ToListAsync();
        Assert.Equal(5, audits.Count(a => a.Action == "Login_Failed"));
        Assert.Contains(audits, a => a.Action == "Login_Rejected_Locked");
        var created = Assert.Single(audits, a => a.ResourceType == "User_Credential" && a.Action == "Create");
        Assert.Contains("\"PasswordHash\":\"***\"", created.BeforeAfter);
        Assert.DoesNotContain(audits, a => a.BeforeAfter?.Contains(credential.PasswordHash, StringComparison.Ordinal) == true);
    }

    [IntegrationFact]
    public async Task Unknown_user_and_unregistered_redirect_uri_are_rejected()
    {
        var browser = api.CreateBrowser();
        var (_, challenge) = Pkce();
        var loginPage = Location(await browser.GetAsync(AuthorizeUrl(challenge)));
        var page = await (await LoginAsync(browser, loginPage, "khong_ton_tai", "Bat-Ky#123")).Content.ReadAsStringAsync();
        Assert.Contains("không đúng", page);
        Assert.DoesNotContain("lần thử", page); // không lộ tài khoản có tồn tại hay không

        var evil = await browser.GetAsync(AuthorizeUrl(challenge, "https://attacker.example/cb"));
        Assert.Equal(HttpStatusCode.BadRequest, evil.StatusCode);

        // returnUrl tuyệt đối bị đổi về "/" (chặn open redirect).
        var open = await PostFormAsync(browser, "/account/login", "/account/login",
            new() { ["companyCode"] = "NAH", ["loginName"] = "khong_ton_tai", ["password"] = "x", ["returnUrl"] = "https://attacker.example" });
        Assert.Contains("name=\"returnUrl\" value=\"/\"", await open.Content.ReadAsStringAsync());
    }
}
