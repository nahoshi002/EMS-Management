using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Ems.IntegrationTests;

/// <summary>
/// Công cụ vượt quyền trên SQL Server thật (chốt 2026-11-28, ADR-0009): Row_Version do SQL Server sinh chặn bản cũ, nhật ký Admin_Override.*
/// nằm cùng transaction với thay đổi, metadata EF của mọi DbContext đọc được (không lỗi trên mô hình chạy thật).
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class AdminOverrideTests(EmsApiFixture api)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private async Task<HttpClient> OverrideClientAsync(string login, params string[] codes)
    {
        var admin = await api.ClientAsAsync("admin");
        var permissions = await admin.GetFromJsonAsync<JsonElement>("/api/v1/Permission");
        var role = await (await admin.PostAsJsonAsync("/api/v1/Role", new { code = login.ToUpperInvariant(), name = $"Vượt quyền {login}" }))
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

    private static HttpRequestMessage Patch(Guid id, string etag, object changes, string reason)
    {
        var request = new HttpRequestMessage(HttpMethod.Patch, $"/api/v1/Admin_Override/Records/{id}?Table=Organization.Department")
        {
            Content = JsonContent.Create(new { changes, reason }),
        };
        request.Headers.TryAddWithoutValidation("If-Match", etag);
        return request;
    }

    [IntegrationFact]
    public async Task Level_3_edit_on_sql_server_rejects_stale_version_and_logs_reason_in_the_same_transaction()
    {
        var admin = await api.ClientAsAsync("admin");
        var code = $"OV{Random.Shared.Next(100000):D5}";
        var department = await (await admin.PostAsJsonAsync("/api/v1/Department", new { code, name = "Khoa sai tên", effectiveFrom = "2020-01-01" }))
            .Content.ReadFromJsonAsync<JsonElement>(Json);
        var id = department.GetProperty("id").GetGuid();

        Assert.Equal(HttpStatusCode.Forbidden, (await admin.GetAsync("/api/v1/Admin_Override/Tables")).StatusCode); // ADMIN không mặc nhiên có

        // Chốt bảo mật 2026-12-06: ngoài quyền vượt quyền, bảng cần quyền đọc riêng (đơn vị → ORG.Department.Read).
        var tool = await OverrideClientAsync("ovr_it", "SYS.Override.Edit", "ORG.Department.Read");
        var tables = await tool.GetFromJsonAsync<JsonElement>("/api/v1/Admin_Override/Tables");
        var keys = tables.EnumerateArray().Select(t => t.GetProperty("key").GetString()).ToHashSet();
        Assert.Contains("Organization.Department", keys);
        Assert.Contains("Payroll.Payroll_Line", keys); // có trong danh sách nhưng không mở được nếu thiếu quyền PAY
        Assert.DoesNotContain("Platform.Audit_Log", keys);
        Assert.True(keys.Count > 100, $"Chỉ đọc được {keys.Count} bảng.");
        // Mọi schema nghiệp vụ đều có nguồn tra cứu (mỗi module đăng ký AddDataCorrection<TContext>).
        var schemas = keys.Select(k => k!.Split('.')[0]).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var schema in new[] { "Organization", "Security", "Human_Resource", "Document", "Platform", "Asset", "Communication", "Attendance",
                     "Payroll", "Purchase", "Finance", "Inventory", "Project", "Customer", "Service", "Risk", "Training" })
            Assert.Contains(schema, schemas);

        var found = await tool.GetFromJsonAsync<JsonElement>($"/api/v1/Admin_Override/Records?Table=Organization.Department&Search={code}");
        Assert.Equal(id, Assert.Single(found.EnumerateArray()).GetProperty("id").GetGuid());
        var opened = await tool.GetAsync($"/api/v1/Admin_Override/Records/{id}?Table=Organization.Department&Reason=Kiểm tra tên");
        Assert.Equal(HttpStatusCode.OK, opened.StatusCode);
        var etag = opened.Headers.ETag!.Tag;

        var first = await tool.SendAsync(Patch(id, etag, new Dictionary<string, string?> { ["Department_Name"] = "Khoa đúng tên" }, "Nhập sai tên"));
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.NotEqual(etag, first.Headers.ETag!.Tag);
        var stale = await tool.SendAsync(Patch(id, etag, new Dictionary<string, string?> { ["Department_Name"] = "Ghi đè" }, "Thử bản cũ"));
        Assert.Equal(HttpStatusCode.PreconditionFailed, stale.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await tool.GetAsync("/api/v1/Admin_Override/Records?Table=Payroll.Payroll_Line")).StatusCode);

        Assert.Equal("Khoa đúng tên", await SqlServer.ScalarAsync<string>(api.Database,
            $"SELECT Department_Name FROM Organization.Department WHERE Department_ID = '{id}'"));
        Assert.Equal(1, await SqlServer.ScalarAsync<int>(api.Database,
            $"SELECT COUNT(*) FROM Platform.Audit_Log WHERE Audit_Log_Resource_ID = '{id}' AND Audit_Log_Action = 'Admin_Override.Edit' AND Audit_Log_Before_After LIKE N'%Nhập sai tên%'"));
        Assert.Equal(1, await SqlServer.ScalarAsync<int>(api.Database,
            $"SELECT COUNT(*) FROM Platform.Audit_Log WHERE Audit_Log_Resource_ID = '{id}' AND Audit_Log_Action = 'Admin_Override.Read' AND Audit_Log_Before_After LIKE N'%Kiểm tra tên%'"));

        var log = await tool.GetFromJsonAsync<JsonElement>("/api/v1/Admin_Override/Log?Action=Admin_Override.Edit");
        Assert.Contains(log.GetProperty("items").EnumerateArray(), e => e.GetProperty("resourceId").GetGuid() == id);
    }
}
