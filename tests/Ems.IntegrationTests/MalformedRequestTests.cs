using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

namespace Ems.IntegrationTests;

/// <summary>
/// Đầu vào thiếu/sai không được làm API trả 5xx (tài liệu 03: lỗi dữ liệu → ProblemDetails 4xx). Quét mọi thao tác trong OpenAPI
/// với body rỗng/null bằng một tài khoản có toàn bộ quyền – để đi qua kiểm tra quyền tới validator và handler.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class MalformedRequestTests(EmsApiFixture api)
{
    private const string RandomId = "3fa85f64-5717-4562-b3fc-2c963f66afa6";
    private static readonly string?[] Bodies = ["{}", """{"lines":null,"items":null,"cases":null,"permissions":null,"values":null}""", "null"];

    private async Task<HttpClient> AllPermissionsClientAsync()
    {
        var admin = await api.ClientAsAsync("admin");
        var permissions = await admin.GetFromJsonAsync<JsonElement>("/api/v1/Permission");
        var role = await (await admin.PostAsJsonAsync("/api/v1/Role", new { code = "ALL_IT", name = "Toàn quyền (kiểm thử)" }))
            .Content.ReadFromJsonAsync<JsonElement>();
        var roleId = role.GetProperty("id").GetGuid();
        var get = await admin.GetAsync($"/api/v1/Role/{roleId}");
        var put = new HttpRequestMessage(HttpMethod.Put, $"/api/v1/Role/{roleId}/Permissions")
        {
            Content = JsonContent.Create(new
            {
                permissions = permissions.EnumerateArray().Select(p => new { permissionId = p.GetProperty("id").GetGuid(), scopePolicy = "Company" }).ToList(),
            }),
        };
        put.Headers.IfMatch.Add(get.Headers.ETag!);
        Assert.Equal(HttpStatusCode.OK, (await admin.SendAsync(put)).StatusCode);
        var user = await (await admin.PostAsJsonAsync("/api/v1/User", new { loginName = "all_it", type = "Service" })).Content.ReadFromJsonAsync<JsonElement>();
        var assigned = await admin.PostAsJsonAsync($"/api/v1/User/{user.GetProperty("id").GetGuid()}/Roles", new { roleId, scopeType = "Company" });
        Assert.Equal(HttpStatusCode.Created, assigned.StatusCode);
        return await api.ClientAsAsync("all_it");
    }

    private static string Url(string path, JsonElement operation)
    {
        var url = path.Replace("{", "\u0001").Split('\u0001')
            .Select((part, i) => i == 0 ? part : RandomId + part[(part.IndexOf('}') + 1)..]).Aggregate(string.Concat);
        var query = new List<string>();
        if (operation.TryGetProperty("parameters", out var parameters))
            foreach (var p in parameters.EnumerateArray().Where(p => p.GetProperty("in").GetString() == "query" && p.TryGetProperty("required", out var r) && r.GetBoolean()))
            {
                var schema = p.GetProperty("schema");
                var format = schema.TryGetProperty("format", out var f) ? f.GetString() : null;
                var value = format switch { "uuid" => RandomId, "date" => "2026-01-01", "date-time" => "2026-01-01T00:00:00Z", _ => "1" };
                query.Add($"{p.GetProperty("name").GetString()}={value}");
            }
        return query.Count > 0 ? $"{url}?{string.Join('&', query)}" : url;
    }

    [IntegrationFact]
    public async Task Every_operation_answers_missing_or_null_input_with_4xx_never_5xx()
    {
        var client = await AllPermissionsClientAsync();
        var spec = await api.Client.GetFromJsonAsync<JsonElement>("/openapi/v1.json");
        var failures = new List<string>();
        foreach (var path in spec.GetProperty("paths").EnumerateObject())
            foreach (var operation in path.Value.EnumerateObject())
            {
                var method = new HttpMethod(operation.Name.ToUpperInvariant());
                var multipart = operation.Value.TryGetProperty("requestBody", out var body) && body.GetProperty("content").TryGetProperty("multipart/form-data", out _);
                var bodies = method == HttpMethod.Get || multipart ? new string?[] { null } : Bodies;
                foreach (var content in bodies)
                {
                    using var request = new HttpRequestMessage(method, Url(path.Name, operation.Value));
                    if (content is not null) request.Content = new StringContent(content, Encoding.UTF8, "application/json");
                    request.Headers.TryAddWithoutValidation("If-Match", "\"AAAAAAAAB/8=\"");
                    var response = await client.SendAsync(request);
                    if ((int)response.StatusCode >= 500)
                    {
                        failures.Add($"{(int)response.StatusCode} {method} {path.Name} body={content}");
                        break;
                    }
                }
            }
        Assert.True(failures.Count == 0, "Thao tác trả 5xx với đầu vào thiếu:\n" + string.Join('\n', failures));
    }
}
