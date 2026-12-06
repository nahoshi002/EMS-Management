using System.Net;
using System.Net.Http.Json;
using Ems.BuildingBlocks.Infrastructure.Localization;
using Ems.Modules.Platform.Domain;
using Ems.Modules.Platform.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;

namespace Ems.IntegrationTests;

/// <summary>
/// Đa ngôn ngữ (ADR-0013, 2026-11-29) trên host API thật: Accept-Language chọn ngôn ngữ lỗi trả về; người dùng tự lưu ngôn ngữ vào tài khoản;
/// bản sửa trong thư viện ngôn ngữ ([Platform].[Translation]) thắng bản dịch gốc, có hiệu lực ngay sau khi nạp lại; API công khai trả bản sửa của web.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class LanguageTests(EmsApiFixture api)
{
    private sealed record Me(string LoginName, string Language, string Theme);

    [IntegrationFact]
    public async Task Errors_follow_accept_language_and_default_to_vietnamese()
    {
        var client = await api.ClientAsAsync("admin");
        var missing = $"/api/v1/Department/{Guid.NewGuid()}";

        var vi = await (await client.GetAsync(missing)).Content.ReadFromJsonAsync<ProblemDetails>();
        Assert.Equal("Không tìm thấy", vi!.Title);

        using var request = new HttpRequestMessage(HttpMethod.Get, missing);
        request.Headers.AcceptLanguage.ParseAdd("en-US,en;q=0.9");
        var response = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        var en = await response.Content.ReadFromJsonAsync<ProblemDetails>();
        Assert.Equal("Not found", en!.Title);
        Assert.EndsWith("was not found within your access scope.", en.Detail);
    }

    [IntegrationFact]
    public async Task Login_page_follows_ui_locales_then_remembers_the_choice()
    {
        var browser = api.CreateBrowser();
        var vietnamese = await browser.GetStringAsync("/account/login");
        Assert.Contains("<html lang=\"vi\">", vietnamese);
        Assert.Contains("Đăng nhập EMS", vietnamese);

        // Web/app gửi ui_locales trong yêu cầu /connect/authorize → trang đăng nhập (returnUrl) theo ngôn ngữ đó, kèm liên kết đổi ngôn ngữ.
        var authorize = Uri.EscapeDataString("/connect/authorize?client_id=ems-web&ui_locales=en");
        var english = await browser.GetStringAsync($"/account/login?returnUrl={authorize}");
        Assert.Contains("<html lang=\"en\">", english);
        Assert.DoesNotContain("Đăng nhập EMS", english);
        Assert.Contains("Tiếng Việt", english); // liên kết đổi ngôn ngữ

        // Trang GET đã nhớ ngôn ngữ vào cookie: lần sau (kể cả không có ui_locales) vẫn tiếng Anh; ?lang=vi đổi lại.
        Assert.Contains("<html lang=\"en\">", await browser.GetStringAsync("/account/login"));
        Assert.Contains("<html lang=\"vi\">", await browser.GetStringAsync("/account/login?lang=vi"));
    }

    [IntegrationFact]
    public async Task User_saves_language_on_the_account_and_library_overrides_win()
    {
        var client = await api.ClientAsAsync("admin");
        Assert.Equal(HttpStatusCode.OK, (await client.PutAsJsonAsync("/api/v1/Me/Language", new { language = "en" })).StatusCode);
        Assert.Equal("en", (await client.GetFromJsonAsync<Me>("/api/v1/Me"))!.Language);

        // Bản sửa của người có quyền (màn hình làm sau – ghi thẳng bảng): thắng bản dịch gốc, cả câu máy chủ lẫn chữ web.
        var companyId = Guid.NewGuid();
        using (var scope = api.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<PlatformDbContext>();
            db.Translations.AddRange(
                Translation.Create(companyId, "en", Translation.ServerPrefix + "Ngôn ngữ không hỗ trợ (vi hoặc en).", "Only Vietnamese and English are available."),
                Translation.Create(companyId, "en", Translation.WebPrefix + "common.save", "Store"));
            await db.SaveChangesAsync();
        }
        EmsTextProvider.ReloadNow();

        using var bad = new HttpRequestMessage(HttpMethod.Put, "/api/v1/Me/Language") { Content = JsonContent.Create(new { language = "fr" }) };
        bad.Headers.AcceptLanguage.ParseAdd("en");
        var rejected = await client.SendAsync(bad);
        Assert.Equal(HttpStatusCode.BadRequest, rejected.StatusCode);
        Assert.Equal("Only Vietnamese and English are available.", (await rejected.Content.ReadFromJsonAsync<ProblemDetails>())!.Detail);

        var anonymous = api.Client;
        var web = await anonymous.GetFromJsonAsync<Dictionary<string, string>>("/api/v1/Public/Translation/web/en");
        Assert.Equal("Store", web!["common.save"]);
        Assert.Equal(HttpStatusCode.NotFound, (await anonymous.GetAsync("/api/v1/Public/Translation/web/fr")).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await client.PutAsJsonAsync("/api/v1/Me/Language", new { language = "vi" })).StatusCode);
    }

    /// <summary>Nền tối (2026-12-06): người dùng tự lưu Sáng/Tối/Theo máy vào tài khoản; chưa chọn = system; giá trị lạ → 400; chỉ sửa của chính mình.</summary>
    [IntegrationFact]
    public async Task User_saves_theme_on_the_account()
    {
        var admin = await api.ClientAsAsync("admin");
        var created = await admin.PostAsJsonAsync("/api/v1/User", new { loginName = "theme_it", type = "Service" });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var client = await api.ClientAsAsync("theme_it");
        Assert.Equal("system", (await client.GetFromJsonAsync<Me>("/api/v1/Me"))!.Theme);

        Assert.Equal(HttpStatusCode.OK, (await client.PutAsJsonAsync("/api/v1/Me/Theme", new { theme = "Dark" })).StatusCode);
        var me = await client.GetFromJsonAsync<Me>("/api/v1/Me");
        Assert.Equal("dark", me!.Theme);
        Assert.Equal("vi", me.Language); // tạo dòng tùy chọn mới không đổi ngôn ngữ mặc định
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PutAsJsonAsync("/api/v1/Me/Theme", new { theme = "blue" })).StatusCode);
        Assert.Equal("dark", (await client.GetFromJsonAsync<Me>("/api/v1/Me"))!.Theme);
        Assert.Equal("system", (await admin.GetFromJsonAsync<Me>("/api/v1/Me"))!.Theme); // người khác không bị đổi
    }
}
