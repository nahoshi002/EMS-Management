using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Ems.BuildingBlocks.Infrastructure.Settings;
using Ems.Modules.HumanResource.Domain;
using Ems.Modules.HumanResource.Infrastructure.Persistence;
using Ems.Modules.Platform.Domain;
using Ems.Modules.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Ems.IntegrationTests;

/// <summary>
/// Tài khoản nhận lương + mẫu tệp chi lương (kế hoạch bước 7 – chủ dự án chốt 2026-12-06) trên API thật + SQL Server thật: khai tài khoản qua HTTP (B2), tra tên
/// qua bộ kết nối giả lập thật (G9), che số tài khoản theo quyền (B8), Row_Version thật của mẫu tệp (B10).
/// Luồng lệnh chi chi tiết kiểm ở Ems.UnitTests (BankPaymentTests, BankGatewayTests).
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class BankPaymentApiTests(EmsApiFixture api)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private sealed record Account(Guid Id, Guid ChangeRequestId, Guid EmployeeId, string BankCode, string Number, bool Masked, string NameCheck, string Status);
    private sealed record Bank(string Code, string ShortName, string Bin, string ConnectionMode, bool CanSubmit, string? Problem);
    private sealed record Template(Guid Id, string BankCode, int? MaxRows, string RowVersion);

    [IntegrationFact]
    public async Task Bank_account_and_templates_over_http()
    {
        var admin = await api.ClientAsAsync("admin");
        var companyId = (await admin.GetFromJsonAsync<JsonElement>("/api/v1/Me")).GetProperty("companyId").GetGuid();
        var run = DateTime.UtcNow.Ticks.ToString(CultureInfo.InvariantCulture)[^8..];
        var staff = await EmployeeClientAsync(admin, companyId, $"bk{run}", []);
        var hr = await EmployeeClientAsync(admin, companyId, $"hb{run}", ["HR.Employee.Read"]);
        var hrFull = await EmployeeClientAsync(admin, companyId, $"hf{run}", ["HR.Employee.Read", "HR.Employee.BankAccount"]);
        var pay = await EmployeeClientAsync(admin, companyId, $"pb{run}", ["PAY.BankFile.Manage"]);
        await SetAsync(companyId, "Banking:VCB:Mode", "Simulator", secret: false);
        try
        {
            // Danh mục ngân hàng + tình trạng kết nối (DTO không có trường khóa).
            var banksResponse = await staff.GetAsync("/api/v1/Bank");
            var banksText = await banksResponse.Content.ReadAsStringAsync();
            var banks = JsonSerializer.Deserialize<List<Bank>>(banksText, Json)!;
            Assert.Equal(("Simulator", true), (banks.Single(b => b.Code == "VCB").ConnectionMode, banks.Single(b => b.Code == "VCB").CanSubmit));
            Assert.False(banks.Single(b => b.Code == "BIDV").CanSubmit);

            // B2: số tài khoản sai → 400; đúng → 201, tra tên qua bộ giả lập (tài khoản có, không trả tên).
            Assert.Equal(HttpStatusCode.BadRequest, (await staff.PostAsJsonAsync("/api/v1/Employee_Change_Request/Bank_Account",
                new { bankCode = "VCB", accountNumber = "12AB", holderName = "A" })).StatusCode);
            var created = await staff.PostAsJsonAsync("/api/v1/Employee_Change_Request/Bank_Account",
                new { bankCode = "VCB", accountNumber = "0123456789", holderName = $"Nhan vien bk{run}" });
            Assert.True(created.StatusCode == HttpStatusCode.Created, await created.Content.ReadAsStringAsync());
            var account = (await created.Content.ReadFromJsonAsync<Account>(Json))!;
            Assert.Equal(("0123456789", false, "Not_Checked", "Pending"), (account.Number, account.Masked, account.NameCheck, account.Status));

            // B8: Nhân sự không có quyền số TK → che; có quyền → đủ số.
            var masked = (await hr.GetFromJsonAsync<Account>($"/api/v1/Employee_Change_Request/{account.ChangeRequestId}/Bank_Account", Json))!;
            Assert.Equal(("••••6789", true), (masked.Number, masked.Masked));
            var full = (await hrFull.GetFromJsonAsync<List<Account>>($"/api/v1/Employee/{account.EmployeeId}/Bank_Account", Json))!;
            Assert.Equal("0123456789", Assert.Single(full).Number);
            using (var scope = api.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<HumanResourceDbContext>();
                Assert.Equal(EmployeeBankAccountStatus.Pending, (await db.EmployeeBankAccounts.IgnoreQueryFilters().SingleAsync(a => a.Id == account.Id)).Status);
            }

            // B10: mẫu khởi tạo; sửa với Row_Version cũ → 412 (Row_Version thật của SQL Server).
            var defaults = (await (await pay.PostAsync("/api/v1/Bank_File_Template/Defaults", null)).Content.ReadFromJsonAsync<List<Template>>(Json))!;
            var vcb = defaults.Count > 0 ? defaults.Single(t => t.BankCode == "VCB")
                : (await pay.GetFromJsonAsync<List<Template>>("/api/v1/Bank_File_Template", Json))!.First(t => t.BankCode == "VCB");
            var body = new
            {
                bankCode = "VCB", name = "Mẫu VCB", format = "Csv", contentTemplate = "Luong T{MM}/{yyyy}", maxRows = 300, isActive = true, note = (string?)null,
                columns = new[] { new { header = "So TK", field = "AccountNumber" }, new { header = "So tien", field = "Amount" } },
            };
            var first = new HttpRequestMessage(HttpMethod.Put, $"/api/v1/Bank_File_Template/{vcb.Id}") { Content = JsonContent.Create(body) };
            first.Headers.TryAddWithoutValidation("If-Match", $"\"{vcb.RowVersion}\"");
            var updated = await pay.SendAsync(first);
            Assert.True(updated.StatusCode == HttpStatusCode.OK, await updated.Content.ReadAsStringAsync());
            var stale = new HttpRequestMessage(HttpMethod.Put, $"/api/v1/Bank_File_Template/{vcb.Id}") { Content = JsonContent.Create(body) };
            stale.Headers.TryAddWithoutValidation("If-Match", $"\"{vcb.RowVersion}\"");
            Assert.Equal(HttpStatusCode.PreconditionFailed, (await pay.SendAsync(stale)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await hr.PostAsync("/api/v1/Bank_File_Template/Defaults", null)).StatusCode);
        }
        finally
        {
            await SetAsync(companyId, "Banking:VCB:Mode", "Off", secret: false);
        }
    }

    private async Task SetAsync(Guid companyId, string key, string value, bool secret)
    {
        using (var scope = api.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<PlatformDbContext>();
            var row = await db.SystemSettings.IgnoreQueryFilters().FirstOrDefaultAsync(s => s.CompanyId == companyId && s.Key == key);
            if (row is null) db.SystemSettings.Add(row = SystemSetting.Create(companyId, key));
            var stored = value;
            row.Set(stored, secret);
            db.Entry(row).Property(x => x.UpdatedAt).CurrentValue = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync();
        }
        DatabaseSettingsProvider.ReloadNow();
    }

    private async Task<HttpClient> EmployeeClientAsync(HttpClient admin, Guid companyId, string login, string[] codes)
    {
        Guid employeeId;
        using (var scope = api.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<HumanResourceDbContext>();
            var employee = Employee.CreateMigrated(companyId, login.ToUpperInvariant(), $"Nhân viên {login}", null, null, null, null, null);
            db.Employees.Add(employee);
            await db.SaveChangesAsync();
            employeeId = employee.Id;
        }
        var roleId = Guid.Empty;
        if (codes.Length > 0)
        {
            var permissions = await admin.GetFromJsonAsync<JsonElement>("/api/v1/Permission");
            var role = await (await admin.PostAsJsonAsync("/api/v1/Role", new { code = login.ToUpperInvariant(), name = $"Ngân hàng {login}" })).Content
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
