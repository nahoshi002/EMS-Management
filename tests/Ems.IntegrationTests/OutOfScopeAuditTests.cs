using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Ems.BuildingBlocks.Application.Security;
using Microsoft.Extensions.DependencyInjection;

namespace Ems.IntegrationTests;

/// <summary>
/// LN-C17 (chốt 2026-12-12, AC12) trên SQL Server thật: câu kiểm "hồ sơ có thật trong công ty, bỏ qua phạm vi" (SqlRecordExistence – tên bảng/cột từ danh mục sổ 06,
/// giá trị là tham số) và luồng API đầy đủ: người chỉ có phạm vi "Self" xem nhân viên khác → 404 + đúng một dòng Audit_Log "Access_Denied"; mã không tồn tại → 404, không ghi.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class OutOfScopeAuditTests(EmsApiFixture api)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private async Task<(Guid UserId, Guid CompanyId)> AdminAsync()
    {
        var userId = await SqlServer.ScalarAsync<string>(api.Database, "SELECT CONVERT(nvarchar(36), [User_ID]) FROM [Security].[User] WHERE [User_Login_Name] = N'admin'");
        var companyId = await SqlServer.ScalarAsync<string>(api.Database, "SELECT CONVERT(nvarchar(36), [Company_ID]) FROM [Security].[User] WHERE [User_Login_Name] = N'admin'");
        return (Guid.Parse(userId), Guid.Parse(companyId));
    }

    [IntegrationFact]
    public async Task LN_C17_sql_existence_check_is_company_scoped_and_parameterized()
    {
        var (adminId, companyId) = await AdminAsync();
        using var scope = api.Services.CreateScope();
        var existence = scope.ServiceProvider.GetRequiredService<IRecordExistence>();
        var user = RecordTables.Resolve("User")!;
        var period = RecordTables.Resolve("PayrollPeriod")!;
        var company = RecordTables.Resolve("Company")!;

        Assert.True(await existence.ExistsInCompanyAsync(user, adminId, companyId));
        Assert.False(await existence.ExistsInCompanyAsync(user, adminId, Guid.NewGuid())); // công ty khác → coi như không tồn tại
        Assert.False(await existence.ExistsInCompanyAsync(user, Guid.NewGuid(), companyId));
        Assert.False(await existence.ExistsInCompanyAsync(period, Guid.NewGuid(), companyId)); // bảng có tên hai phần, schema khác
        Assert.True(await existence.ExistsInCompanyAsync(company, companyId, companyId));
        // Mô tả bảng không có trong danh mục (không đi qua RecordTables) → từ chối, không chạy SQL.
        Assert.Null(await existence.ExistsInCompanyAsync(new RecordTable("Security", "User]; DROP TABLE [Security].[User];--", "User_ID"), adminId, companyId));
    }

    /// <summary>Tài khoản dịch vụ có vai trò gồm các quyền <paramref name="codes"/> với phạm vi <paramref name="scope"/> (Self/Company).</summary>
    private async Task<HttpClient> UserWithAsync(string login, string scope, params string[] codes)
    {
        var admin = await api.ClientAsAsync("admin");
        var permissions = await admin.GetFromJsonAsync<JsonElement>("/api/v1/Permission");
        var role = await (await admin.PostAsJsonAsync("/api/v1/Role", new { code = login.ToUpperInvariant(), name = $"LN-C17 {login}" }))
            .Content.ReadFromJsonAsync<JsonElement>();
        var roleId = role.GetProperty("id").GetGuid();
        var get = await admin.GetAsync($"/api/v1/Role/{roleId}");
        var put = new HttpRequestMessage(HttpMethod.Put, $"/api/v1/Role/{roleId}/Permissions")
        {
            Content = JsonContent.Create(new
            {
                permissions = permissions.EnumerateArray().Where(p => codes.Contains(p.GetProperty("code").GetString()))
                    .Select(p => new { permissionId = p.GetProperty("id").GetGuid(), scopePolicy = scope }).ToList(),
            }),
        };
        put.Headers.IfMatch.Add(get.Headers.ETag!);
        Assert.Equal(HttpStatusCode.OK, (await admin.SendAsync(put)).StatusCode);
        var user = await (await admin.PostAsJsonAsync("/api/v1/User", new { loginName = login, type = "Service" })).Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(HttpStatusCode.Created,
            (await admin.PostAsJsonAsync($"/api/v1/User/{user.GetProperty("id").GetGuid()}/Roles", new { roleId, scopeType = scope })).StatusCode);
        return await api.ClientAsAsync(login);
    }

    [IntegrationFact]
    public async Task LN_C17_AC12_employee_outside_self_scope_returns_404_and_writes_one_access_denied_audit()
    {
        var hr = await UserWithAsync("c17hr", "Company", "HR.Employee.Create", "HR.Employee.Read");
        var created = await hr.PostAsJsonAsync("/api/v1/Employee", new { code = "C17-NV", name = "Nhân viên ngoài phạm vi" });
        Assert.True(created.StatusCode == HttpStatusCode.Created, await created.Content.ReadAsStringAsync());
        var employeeId = (await created.Content.ReadFromJsonAsync<JsonElement>(Json)).GetProperty("id").GetGuid();
        var limited = await UserWithAsync("c17self", "Self", "HR.Employee.Read");

        var outside = await limited.GetAsync($"/api/v1/Employee/{employeeId}");
        var missingId = Guid.NewGuid();
        var missing = await limited.GetAsync($"/api/v1/Employee/{missingId}");

        Assert.Equal(HttpStatusCode.NotFound, outside.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        Assert.Equal(1, await SqlServer.ScalarAsync<int>(api.Database,
            $"SELECT COUNT(*) FROM [Platform].[Audit_Log] WHERE [Audit_Log_Action] = N'Access_Denied' AND [Audit_Log_Resource_Type] = N'Employee' " +
            $"AND [Audit_Log_Resource_ID] = '{employeeId}' AND [Audit_Log_Before_After] LIKE N'%Out_Of_Scope%'"));
        Assert.Equal(0, await SqlServer.ScalarAsync<int>(api.Database,
            $"SELECT COUNT(*) FROM [Platform].[Audit_Log] WHERE [Audit_Log_Resource_ID] = '{missingId}'"));
        // Phản hồi 404 giống hệt nhau (không lộ hồ sơ có thật).
        var outsideBody = await outside.Content.ReadFromJsonAsync<JsonElement>(Json);
        var missingBody = await missing.Content.ReadFromJsonAsync<JsonElement>(Json);
        Assert.Equal(missingBody.GetProperty("errorCode").GetString(), outsideBody.GetProperty("errorCode").GetString());
    }
}
