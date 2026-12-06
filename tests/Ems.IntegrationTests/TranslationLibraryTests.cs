using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;

namespace Ems.IntegrationTests;

/// <summary>
/// Màn Thư viện ngôn ngữ (ADR-0013; 2026-11-29 "chỉ người có quyền mới dịch và cấu hình được"; làm 2026-12-06) – ca P1 của kế hoạch:
/// không có SYS.Language.Manage → 403; có quyền → đọc bản gốc máy chủ, lưu bản sửa (áp dụng ngay), sửa cần If-Match, bỏ bản sửa = trống (không xóa dòng).
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class TranslationLibraryTests(EmsApiFixture api)
{
    private sealed record ServerText(string Source, string Default);
    private sealed record Override(string Language, string Key, string? Value, string RowVersion);
    private sealed record Library(string Language, List<ServerText> Server, List<Override> Overrides);

    private const string Source = "Không tìm thấy";

    [IntegrationFact]
    public async Task User_without_permission_is_forbidden()
    {
        var admin = await api.ClientAsAsync("admin");
        var created = await admin.PostAsJsonAsync("/api/v1/User", new { loginName = "no_lang_it", type = "Service" });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var plain = await api.ClientAsAsync("no_lang_it");

        Assert.Equal(HttpStatusCode.Forbidden, (await plain.GetAsync("/api/v1/Translation?Language=en")).StatusCode);
        var save = await plain.PutAsJsonAsync("/api/v1/Translation", new { language = "en", key = "web:common.save", value = "Keep" });
        Assert.Equal(HttpStatusCode.Forbidden, save.StatusCode);
    }

    [IntegrationFact]
    public async Task Manager_reads_catalog_saves_override_that_applies_immediately_then_resets_it()
    {
        var admin = await ManagerClientAsync("lang_mgr_1");
        var library = await admin.GetFromJsonAsync<Library>("/api/v1/Translation?Language=en");
        Assert.Contains(library!.Server, s => s.Source == Source && s.Default == "Not found");

        // Sửa câu máy chủ → lỗi 404 tiếng Anh dùng bản sửa ngay (không chờ 30 giây).
        var saved = await admin.PutAsJsonAsync("/api/v1/Translation", new { language = "en", key = "server:" + Source, value = "Nothing here" });
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        var row = (await saved.Content.ReadFromJsonAsync<Override>())!;
        try
        {
            Assert.Equal("Nothing here", await EnglishNotFoundTitleAsync(admin));

            // Đã có dòng: thiếu If-Match → 428.
            var noVersion = await admin.PutAsJsonAsync("/api/v1/Translation", new { language = "en", key = "server:" + Source, value = "X" });
            Assert.Equal(HttpStatusCode.PreconditionRequired, noVersion.StatusCode);

            // Bỏ bản sửa (giá trị trống) → dùng lại bản gốc; dòng vẫn còn (không xóa cứng) với giá trị null.
            var reset = await SendAsync(admin, "server:" + Source, null, row.RowVersion);
            Assert.Equal(HttpStatusCode.OK, reset.StatusCode);
            Assert.Equal("Not found", await EnglishNotFoundTitleAsync(admin));
            var after = await admin.GetFromJsonAsync<Library>("/api/v1/Translation?Language=en");
            Assert.Contains(after!.Overrides, o => o.Key == "server:" + Source && o.Value == null);

            // If-Match cũ → 412.
            var stale = await SendAsync(admin, "server:" + Source, "Again", row.RowVersion);
            Assert.Equal(HttpStatusCode.PreconditionFailed, stale.StatusCode);
        }
        finally
        {
            // Không để bản sửa lọt sang test khác (LanguageTests kiểm "Not found").
            var current = (await admin.GetFromJsonAsync<Library>("/api/v1/Translation?Language=en"))!.Overrides.Single(o => o.Key == "server:" + Source);
            if (current.Value is not null) await SendAsync(admin, current.Key, null, current.RowVersion);
        }
    }

    [IntegrationFact]
    public async Task Invalid_keys_languages_and_unknown_server_sources_are_rejected()
    {
        var admin = await ManagerClientAsync("lang_mgr_2");
        foreach (var (language, key) in new[]
                 {
                     ("fr", "web:common.save"), ("en", "common.save"), ("en", "web:"), ("en", "web:common..save"), ("en", "app:a b"),
                     ("en", "server:Câu không có trong mã nguồn"),
                 })
        {
            var response = await admin.PutAsJsonAsync("/api/v1/Translation", new { language, key, value = "x" });
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        }
        // Khóa mới mà để trống → không tạo dòng rỗng.
        Assert.Equal(HttpStatusCode.BadRequest,
            (await admin.PutAsJsonAsync("/api/v1/Translation", new { language = "en", key = "web:common.cancel", value = "" })).StatusCode);

        // Bản sửa web/app được API công khai trả ra (khóa bỏ tiền tố).
        Assert.Equal(HttpStatusCode.OK,
            (await admin.PutAsJsonAsync("/api/v1/Translation", new { language = "en", key = "app:common.retry", value = "Try again" })).StatusCode);
        var published = await api.Client.GetFromJsonAsync<Dictionary<string, string>>("/api/v1/Public/Translation/app/en");
        Assert.Equal("Try again", published!["common.retry"]);
    }

    /// <summary>Quyền SYS.Language.Manage là quyền nhạy cảm – quản trị không mặc nhiên có (AC12) nên cấp qua vai trò riêng.</summary>
    private async Task<HttpClient> ManagerClientAsync(string login)
    {
        var admin = await api.ClientAsAsync("admin");
        var permissions = await admin.GetFromJsonAsync<JsonElement>("/api/v1/Permission");
        var role = await (await admin.PostAsJsonAsync("/api/v1/Role", new { code = login.ToUpperInvariant(), name = $"Thư viện ngôn ngữ {login}" }))
            .Content.ReadFromJsonAsync<JsonElement>();
        var roleId = role.GetProperty("id").GetGuid();
        var get = await admin.GetAsync($"/api/v1/Role/{roleId}");
        var put = new HttpRequestMessage(HttpMethod.Put, $"/api/v1/Role/{roleId}/Permissions")
        {
            Content = JsonContent.Create(new
            {
                permissions = permissions.EnumerateArray().Where(p => p.GetProperty("code").GetString() == "SYS.Language.Manage")
                    .Select(p => new { permissionId = p.GetProperty("id").GetGuid(), scopePolicy = "Company" }).ToList(),
            }),
        };
        put.Headers.IfMatch.Add(get.Headers.ETag!);
        Assert.Equal(HttpStatusCode.OK, (await admin.SendAsync(put)).StatusCode);
        var user = await (await admin.PostAsJsonAsync("/api/v1/User", new { loginName = login, type = "Service" })).Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(HttpStatusCode.Created,
            (await admin.PostAsJsonAsync($"/api/v1/User/{user.GetProperty("id").GetGuid()}/Roles", new { roleId, scopeType = "Company" })).StatusCode);
        return await api.ClientAsAsync(login);
    }

    private static async Task<HttpResponseMessage> SendAsync(HttpClient client, string key, string? value, string rowVersion)
    {
        using var request = new HttpRequestMessage(HttpMethod.Put, "/api/v1/Translation") { Content = JsonContent.Create(new { language = "en", key, value }) };
        request.Headers.IfMatch.Add(new EntityTagHeaderValue($"\"{rowVersion}\""));
        return await client.SendAsync(request);
    }

    private static async Task<string?> EnglishNotFoundTitleAsync(HttpClient client)
    {
        // Lỗi 404 mà người quản lý thư viện được phép gọi: ngôn ngữ không có.
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/Translation?Language=xx");
        request.Headers.AcceptLanguage.ParseAdd("en");
        var problem = await (await client.SendAsync(request)).Content.ReadFromJsonAsync<ProblemDetails>();
        return problem!.Title;
    }
}
