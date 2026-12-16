using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

namespace Ems.IntegrationTests;

/// <summary>
/// TN-12 (chốt 2026-12-10) trên SQL Server thật: nhiều người cùng tải tệp đính kèm của loại đánh số tự động, không cần duyệt → mỗi văn bản được phát hành
/// ngay và nhận số liên tiếp trong sổ của đơn vị ban hành, không trùng, không lỗi (khóa cấp số sp_getapplock + chỉ mục số trong sổ). EF InMemory không kiểm được điều này.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class DocumentNumberingApiTests(EmsApiFixture api)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private async Task<HttpClient> ClerkAsync(string login)
    {
        var admin = await api.ClientAsAsync("admin");
        string[] codes = ["DOC.Document.Create", "DOC.Document.Read", "DOC.DocumentType.Manage", "SYS.WorkflowDefinition.Manage", "SYS.WorkflowDefinition.Read"];
        var permissions = await admin.GetFromJsonAsync<JsonElement>("/api/v1/Permission");
        var role = await (await admin.PostAsJsonAsync("/api/v1/Role", new { code = login.ToUpperInvariant(), name = $"Văn thư {login}" }))
            .Content.ReadFromJsonAsync<JsonElement>();
        var roleId = role.GetProperty("id").GetGuid();
        var get = await admin.GetAsync($"/api/v1/Role/{roleId}");
        var put = new HttpRequestMessage(HttpMethod.Put, $"/api/v1/Role/{roleId}/Permissions")
        {
            Content = JsonContent.Create(new
            {
                permissions = permissions.EnumerateArray().Where(p => codes.Contains(p.GetProperty("code").GetString()))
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

    [IntegrationFact]
    public async Task Parallel_attachment_uploads_without_approval_are_published_with_consecutive_numbers()
    {
        var run = Random.Shared.Next(100000).ToString("D5");
        var admin = await api.ClientAsAsync("admin");
        var clerk = await ClerkAsync($"vt_{run}");

        // Đơn vị đã duyệt (dữ liệu chuẩn bị – luồng duyệt đơn vị không thuộc phạm vi test này).
        var department = await (await admin.PostAsJsonAsync("/api/v1/Department", new { code = $"VT{run}", name = "Phòng Văn thư", effectiveFrom = "2020-01-01" }))
            .Content.ReadFromJsonAsync<JsonElement>(Json);
        var departmentId = department.GetProperty("id").GetGuid();
        await SqlServer.ExecuteAsync(api.Database, $"UPDATE [Organization].[Department] SET [Department_Status] = N'Active' WHERE [Department_ID] = '{departmentId}'");

        // Quy trình văn bản phải có phiên bản hiệu lực để trình (kể cả khi loại "không duyệt" → tự duyệt).
        var me = await clerk.GetFromJsonAsync<JsonElement>("/api/v1/Me");
        var definition = await (await clerk.PostAsJsonAsync("/api/v1/Workflow_Definition", new { code = $"QT-VB-{run}", name = "Duyệt văn bản", resourceType = "Document" }))
            .Content.ReadFromJsonAsync<JsonElement>(Json);
        var version = await (await clerk.PostAsJsonAsync($"/api/v1/Workflow_Definition/{definition.GetProperty("id").GetGuid()}/Versions", new
        {
            definition = new { steps = new[] { new { code = "CAP_1", name = "Cấp 1", order = 1, approver = new { type = "Users", userIds = new[] { me.GetProperty("userId").GetGuid() } } } } },
            effectiveFrom = DateTimeOffset.UtcNow.AddMinutes(-1),
        })).Content.ReadFromJsonAsync<JsonElement>(Json);
        var activate = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/Workflow_Version/{version.GetProperty("id").GetGuid()}/Activate");
        activate.Headers.TryAddWithoutValidation("If-Match", $"\"{version.GetProperty("rowVersion").GetString()}\"");
        Assert.True((await clerk.SendAsync(activate)).IsSuccessStatusCode);

        var type = await (await clerk.PostAsJsonAsync("/api/v1/Document_Type", new
        {
            code = $"CC{run}", name = "Chứng chỉ", symbol = "CC", numberMode = "Auto", numberPattern = "{so}/{ky_hieu}-{co_quan}", approvalMode = "Never",
            issuerMode = "Document", // sổ riêng của đơn vị văn thư → số bắt đầu từ 1, không lẫn với bài khác trên cùng CSDL
        })).Content.ReadFromJsonAsync<JsonElement>(Json);
        var context = "CER.Credential";
        var existing = await clerk.GetAsync($"/api/v1/Document_Attachment_Profile/By_Context/{context}");
        Assert.Equal(HttpStatusCode.NoContent, existing.StatusCode); // chưa cấu hình → web dùng hộp tạo văn bản đầy đủ
        Assert.Equal(HttpStatusCode.Created, (await clerk.PostAsJsonAsync("/api/v1/Document_Attachment_Profile", new
        {
            context, documentTypeId = type.GetProperty("id").GetGuid(), direction = "Internal", nameTemplate = "Chứng chỉ {ma_nv}",
        })).StatusCode);

        const int workers = 12;
        var results = await Task.WhenAll(Enumerable.Range(1, workers).Select(i => Task.Run(async () =>
        {
            using var form = new MultipartFormDataContent();
            form.Add(new StringContent(context), "context");
            form.Add(new StringContent($"Chứng chỉ {i}"), "name");
            form.Add(new StringContent(departmentId.ToString()), "departmentId");
            var file = new ByteArrayContent(Encoding.UTF8.GetBytes($"%PDF-1.7\n{run}-{i}"));
            file.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
            form.Add(file, "file", $"cc-{i}.pdf");
            var response = await clerk.PostAsync("/api/v1/Document_Registry/Attachment", form);
            var body = await response.Content.ReadAsStringAsync();
            Assert.True(response.StatusCode == HttpStatusCode.Created, body);
            return JsonSerializer.Deserialize<JsonElement>(body, Json);
        })));

        Assert.All(results, r => Assert.Equal("Published", r.GetProperty("outcome").GetString()));
        var numbers = results.Select(r => r.GetProperty("entry").GetProperty("detail").GetProperty("number").GetString()).ToList();
        Assert.Equal(Enumerable.Range(1, workers).Select(n => $"{n}/CC-VT{run}").Order(), numbers.Order());
    }
}
