using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Ems.Modules.HumanResource.Domain;
using Ems.Modules.HumanResource.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Ems.IntegrationTests;

/// <summary>
/// Xác thực CCCD (kế hoạch bước 6 – chủ dự án chốt 2026-12-06) trên API thật + SQL Server thật + OpenCV thật: multipart, đọc QR từ ảnh (ảnh QR tổng hợp,
/// dữ liệu giả), che số CCCD và chặn ảnh theo quyền HR.Employee.Identity (C4, C6, C7). Luồng duyệt chi tiết kiểm ở Ems.UnitTests (IdentityCheckTests).
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class IdentityCheckApiTests(EmsApiFixture api)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static readonly byte[] Png = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "cccd-qr-test.png"));

    private sealed record Difference(string Field, string? ProfileValue, string? CardValue);
    private sealed record View(Guid Id, Guid ChangeRequestId, string Source, bool QrRead, string? Number, string? Name, string Status, bool CanViewImages,
        List<Difference> Differences);

    [IntegrationFact]
    public async Task Identity_check_over_http()
    {
        var admin = await api.ClientAsAsync("admin");
        var companyId = (await admin.GetFromJsonAsync<JsonElement>("/api/v1/Me")).GetProperty("companyId").GetGuid();
        var run = DateTime.UtcNow.Ticks.ToString(CultureInfo.InvariantCulture)[^8..];
        var staff = await EmployeeClientAsync(admin, companyId, $"id{run}", [], identityNumber: "001090000009");
        var hr = await EmployeeClientAsync(admin, companyId, $"hr{run}", ["HR.Employee.Read"]);
        var hrIdentity = await EmployeeClientAsync(admin, companyId, $"hri{run}", ["HR.Employee.Read", "HR.Employee.Identity"]);
        var other = await EmployeeClientAsync(admin, companyId, $"ot{run}", []);

        // C4: không phải multipart, thiếu mặt sau → 400; không tạo đề nghị.
        Assert.Equal(HttpStatusCode.BadRequest, (await staff.PostAsJsonAsync("/api/v1/Employee_Change_Request/Identity", new { qr = "x" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await SubmitAsync(staff, back: false)).StatusCode);

        // Máy chủ đọc QR từ ảnh (OpenCV) → số CCCD/họ tên/ngày sinh trên thẻ khác hồ sơ.
        var response = await SubmitAsync(staff);
        Assert.True(response.StatusCode == HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        var view = (await response.Content.ReadFromJsonAsync<View>(Json))!;
        Assert.Equal(("Image", true, "001090000001", "Nguyễn Văn Thử", "Pending", true),
            (view.Source, view.QrRead, view.Number, view.Name, view.Status, view.CanViewImages));
        Assert.Equal(["IdentityNumber", "Name", "BirthDate"], view.Differences.Select(d => d.Field));
        Assert.Equal(HttpStatusCode.OK, (await staff.GetAsync($"/api/v1/Employee_Change_Request/{view.ChangeRequestId}/Identity/Back")).StatusCode);

        // C6: Nhân sự không có HR.Employee.Identity → số che, ảnh 403; có quyền → thấy số, xem ảnh (ghi nhật ký, không lưu đệm).
        var masked = (await hr.GetFromJsonAsync<View>($"/api/v1/Employee_Change_Request/{view.ChangeRequestId}/Identity", Json))!;
        Assert.Equal(("••••••", false), (masked.Number, masked.CanViewImages));
        Assert.Equal("••••••", masked.Differences.Single(d => d.Field == "IdentityNumber").CardValue);
        Assert.Equal(HttpStatusCode.Forbidden, (await hr.GetAsync($"/api/v1/Employee_Change_Request/{view.ChangeRequestId}/Identity/Front")).StatusCode);
        var full = (await hrIdentity.GetFromJsonAsync<View>($"/api/v1/Employee_Change_Request/{view.ChangeRequestId}/Identity", Json))!;
        Assert.Equal("001090000001", full.Number);
        var image = await hrIdentity.GetAsync($"/api/v1/Employee_Change_Request/{view.ChangeRequestId}/Identity/Front");
        Assert.Equal(HttpStatusCode.OK, image.StatusCode);
        Assert.Equal("image/png", image.Content.Headers.ContentType!.MediaType);
        Assert.True(image.Headers.CacheControl!.NoStore);
        using (var scope = api.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<HumanResourceDbContext>();
            Assert.True(await db.AuditLogs.IgnoreQueryFilters().AnyAsync(l => l.ResourceId == view.Id && l.Action == "View_Identity_Front"));
            Assert.Equal(EmployeeIdentityCheckStatus.Pending,
                (await db.EmployeeIdentityChecks.IgnoreQueryFilters().SingleAsync(c => c.Id == view.Id)).Status);
        }

        // C7: nhân viên khác (không có quyền xem hồ sơ) không thấy lần xác thực của người khác.
        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync($"/api/v1/Employee_Change_Request/{view.ChangeRequestId}/Identity")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync($"/api/v1/Employee_Change_Request/{view.ChangeRequestId}/Identity/Back")).StatusCode);
    }

    private static async Task<HttpResponseMessage> SubmitAsync(HttpClient client, bool back = true)
    {
        using var form = new MultipartFormDataContent { { new StringContent("true"), "updateProfile" } };
        form.Add(Image(Png), "front", "front.png");
        if (back) form.Add(Image(Png), "back", "back.png");
        return await client.PostAsync("/api/v1/Employee_Change_Request/Identity", form);
    }

    private static ByteArrayContent Image(byte[] bytes)
    {
        var content = new ByteArrayContent(bytes);
        content.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        return content;
    }

    /// <summary>Nhân viên (hồ sơ chuyển đổi) + tài khoản + vai trò có đúng các quyền cho trước (phạm vi công ty).</summary>
    private async Task<HttpClient> EmployeeClientAsync(HttpClient admin, Guid companyId, string login, string[] codes, string? identityNumber = null)
    {
        Guid employeeId;
        using (var scope = api.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<HumanResourceDbContext>();
            var employee = Employee.CreateMigrated(companyId, login.ToUpperInvariant(), $"Nhân viên {login}", null, null, null, identityNumber, null);
            db.Employees.Add(employee);
            await db.SaveChangesAsync();
            employeeId = employee.Id;
        }
        var roleId = Guid.Empty;
        if (codes.Length > 0)
        {
            var permissions = await admin.GetFromJsonAsync<JsonElement>("/api/v1/Permission");
            var role = await (await admin.PostAsJsonAsync("/api/v1/Role", new { code = login.ToUpperInvariant(), name = $"CCCD {login}" })).Content
                .ReadFromJsonAsync<JsonElement>();
            roleId = role.GetProperty("id").GetGuid();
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
        }
        var created = await admin.PostAsJsonAsync("/api/v1/User", new { loginName = login, type = "Employee", employeeId });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var user = await created.Content.ReadFromJsonAsync<JsonElement>();
        if (codes.Length > 0)
            Assert.Equal(HttpStatusCode.Created,
                (await admin.PostAsJsonAsync($"/api/v1/User/{user.GetProperty("id").GetGuid()}/Roles", new { roleId, scopeType = "Company" })).StatusCode);
        return await api.ClientAsAsync(login);
    }
}
