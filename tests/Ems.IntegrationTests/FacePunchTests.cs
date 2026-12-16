using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Ems.BuildingBlocks.Infrastructure.Persistence;
using Ems.BuildingBlocks.Infrastructure.Settings;
using Ems.Modules.HumanResource.Domain;
using Ems.Modules.HumanResource.Infrastructure.Persistence;
using Ems.Modules.Platform.Domain;
using Ems.Modules.Platform.Infrastructure.Persistence;
using Ems.Modules.TimeAttendance.Domain;
using Ems.Modules.TimeAttendance.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Ems.IntegrationTests;

/// <summary>
/// Chấm công kèm kiểm tra khuôn mặt (kế hoạch bước 5 – chủ dự án chốt 2026-12-06), các ca F1–F13 trên API thật + SQL Server thật; ảnh là ảnh giả
/// (FakeFaceAnalyzer). Không khớp/chưa đăng ký/không qua thử thách → chờ duyệt, không chặn; chỉ lưu ảnh lượt chờ duyệt; xem ảnh có quyền riêng + nhật ký.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class FacePunchTests(EmsApiFixture api)
{
    private const decimal Lat = 16.467512m, Lon = 107.590646m; // tâm vùng chấm công thử
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private sealed record Status(bool Enabled, bool Consented, string ConsentTextVersion, string? ProfileStatus, bool HasActiveProfile);
    private sealed record Challenge(string Nonce, string Direction);
    private sealed record Profile(Guid Id, Guid EmployeeId, string Status, string RowVersion);
    private sealed record Punch(Guid Id, string Status, string? ReviewReason);
    private sealed record FaceInfo(string Result, decimal? Score, bool HasSelfie);
    private sealed record PunchView(Punch Punch, FaceInfo? Face);

    [IntegrationFact]
    public async Task Face_punch_end_to_end()
    {
        var admin = await api.ClientAsAsync("admin");
        var companyId = (await admin.GetFromJsonAsync<JsonElement>("/api/v1/Me")).GetProperty("companyId").GetGuid();
        var run = DateTime.UtcNow.Ticks.ToString(CultureInfo.InvariantCulture)[^8..];
        var staff = await EmployeeClientAsync(admin, companyId, $"face{run}", ["TIME.MobilePunch.Use"]);
        var reviewer = await EmployeeClientAsync(admin, companyId, $"rev{run}",
            ["TIME.MobilePunch.Use", "TIME.MobilePunch.Review", "TIME.Face.Manage", "TIME.Face.ViewSelfie"]);
        var outsider = await EmployeeClientAsync(admin, companyId, $"oth{run}", ["TIME.MobilePunch.Use", "TIME.MobilePunch.Review"]);
        await EnsureZoneAsync(companyId);
        await SetAsync(companyId, "Attendance:FacePunch:Enabled", "false");
        try
        {
            // F1: tắt → chấm như cũ, không cần ảnh.
            var off = await PunchJsonAsync(staff);
            Assert.Equal("Accepted", off.Punch.Status);
            Assert.Null(off.Face);

            await SetAsync(companyId, "Attendance:FacePunch:Enabled", "true");
            // F6: bật mà không gửi ảnh → 400.
            var noFace = await staff.PostAsJsonAsync("/api/v1/Mobile_Punch", new { clientEventId = Guid.NewGuid().ToString(), latitude = Lat, longitude = Lon, isMocked = false });
            Assert.Equal(HttpStatusCode.BadRequest, noFace.StatusCode);

            // F5: chưa đăng ký → chờ duyệt "chưa đăng ký mặt", lưu ảnh.
            var notEnrolled = await PunchFaceAsync(staff, person: 1);
            Assert.Equal("Pending_Review", notEnrolled.Punch.Status);
            Assert.Equal("Face_Not_Enrolled", notEnrolled.Punch.ReviewReason);
            Assert.True(notEnrolled.Face!.HasSelfie);

            // F7: đăng ký khi chưa đồng ý → 400.
            Assert.Equal(HttpStatusCode.BadRequest, (await EnrollAsync(staff, 1, 1)).StatusCode);
            var consent = await staff.PostAsJsonAsync("/api/v1/Face_Profile/Consent",
                new { textVersion = (await staff.GetFromJsonAsync<Status>("/api/v1/Face_Profile/Mine", Json))!.ConsentTextVersion, deviceInfo = "test" });
            Assert.True((await consent.Content.ReadFromJsonAsync<Status>(Json))!.Consented);

            // F8: ảnh 1 và 3 khác người, hoặc không thấy mặt → 400, không lưu mẫu.
            Assert.Equal(HttpStatusCode.BadRequest, (await EnrollAsync(staff, 1, 2)).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest, (await EnrollAsync(staff, 1, 1, noFaceTurn: true)).StatusCode);
            var enrolled = await EnrollAsync(staff, 1, 1);
            Assert.Equal(HttpStatusCode.OK, enrolled.StatusCode);
            Assert.Equal("Pending", (await enrolled.Content.ReadFromJsonAsync<Status>(Json))!.ProfileStatus);

            // Mẫu chờ duyệt chưa dùng để chấm (F5).
            Assert.Equal("Face_Not_Enrolled", (await PunchFaceAsync(staff, 1)).Punch.ReviewReason);

            // F9: không có quyền quản lý mẫu → 403; người có quyền duyệt → Active.
            var staffEmployee = await EmployeeIdAsync(staff);
            var profile = (await reviewer.GetFromJsonAsync<List<Profile>>("/api/v1/Face_Profile?Status=Pending", Json))!
                .Single(p => p.Status == "Pending" && p.EmployeeId == staffEmployee);
            Assert.Equal(HttpStatusCode.Forbidden, (await DecideAsync(outsider, profile, "Approve")).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await DecideAsync(reviewer, profile, "Approve")).StatusCode);
            Assert.True((await staff.GetFromJsonAsync<Status>("/api/v1/Face_Profile/Mine", Json))!.HasActiveProfile);

            // F2: khớp + qua thử thách → nhận ngay, chỉ lưu điểm.
            var matched = await PunchFaceAsync(staff, 1);
            Assert.Equal("Accepted", matched.Punch.Status);
            Assert.Equal("Matched", matched.Face!.Result);
            Assert.False(matched.Face.HasSelfie);
            Assert.True(matched.Face.Score >= 0.99m);

            // F3: người khác → chờ duyệt "không khớp", có ảnh.
            var mismatch = await PunchFaceAsync(staff, 7);
            Assert.Equal("Pending_Review", mismatch.Punch.Status);
            Assert.Equal("Face_Mismatch", mismatch.Punch.ReviewReason);
            Assert.True(mismatch.Face!.HasSelfie);

            // F4: quay sai hướng, hoặc dùng lại mã thử thách → không qua thử thách.
            Assert.Equal("Liveness_Failed", (await PunchFaceAsync(staff, 1, wrongTurn: true)).Face!.Result);
            var used = await ChallengeAsync(staff, "Punch");
            await PunchFaceAsync(staff, 1, challenge: used);
            Assert.Equal("Liveness_Failed", (await PunchFaceAsync(staff, 1, challenge: used)).Face!.Result);

            // F13: ngoài vùng + không khớp → giữ cả hai lý do (khi cho phép chấm ngoài vùng; mặc định từ 2026-12-11 là chặn).
            await SetAsync(companyId, "Attendance:MobilePunch:AllowOutsideZone", "true");
            var both = await PunchFaceAsync(staff, 7, latitude: Lat + 0.05m);
            Assert.Equal("Outside_Zone,Face_Mismatch", both.Punch.ReviewReason);
            await SetAsync(companyId, "Attendance:MobilePunch:AllowOutsideZone", "false");

            // F10: xem ảnh lượt chờ duyệt cần quyền riêng; có quyền → 200 và có nhật ký xem.
            Assert.Equal(HttpStatusCode.Forbidden, (await outsider.GetAsync($"/api/v1/Mobile_Punch/{mismatch.Punch.Id}/Selfie")).StatusCode);
            var selfie = await reviewer.GetAsync($"/api/v1/Mobile_Punch/{mismatch.Punch.Id}/Selfie");
            Assert.Equal(HttpStatusCode.OK, selfie.StatusCode);
            Assert.Equal(FakeFaceAnalyzer.Image(7), await selfie.Content.ReadAsByteArrayAsync());
            Assert.Equal(HttpStatusCode.NotFound, (await reviewer.GetAsync($"/api/v1/Mobile_Punch/{matched.Punch.Id}/Selfie")).StatusCode); // lượt khớp không lưu ảnh
            using (var scope = api.Services.CreateScope())
            {
                var shared = scope.ServiceProvider.GetRequiredService<SharedDbContext>();
                Assert.True(await shared.AuditLogs.IgnoreQueryFilters().AnyAsync(a => a.ResourceId == mismatch.Punch.Id && a.Action == "View_Face_Selfie"));
            }

            // Không tự duyệt mẫu của chính mình.
            Assert.Equal(HttpStatusCode.OK, (await EnrollAsync(reviewer, 3, 3, consentFirst: true)).StatusCode);
            var reviewerEmployee = await EmployeeIdAsync(reviewer);
            var own = (await reviewer.GetFromJsonAsync<List<Profile>>("/api/v1/Face_Profile?Status=Pending", Json))!
                .Single(p => p.EmployeeId == reviewerEmployee);
            Assert.Equal(HttpStatusCode.Forbidden, (await DecideAsync(reviewer, own, "Approve")).StatusCode);

            // F11: rút đồng ý → mẫu bị thu hồi, lần chấm sau là "chưa đăng ký mặt".
            var withdrawn = await (await staff.PostAsJsonAsync("/api/v1/Face_Profile/Consent/Withdraw", new { deviceInfo = "test" })).Content.ReadFromJsonAsync<Status>(Json);
            Assert.False(withdrawn!.Consented);
            Assert.False(withdrawn.HasActiveProfile);
            Assert.Equal("Revoked", withdrawn.ProfileStatus);
            Assert.Equal("Face_Not_Enrolled", (await PunchFaceAsync(staff, 1)).Punch.ReviewReason);
        }
        finally
        {
            await SetAsync(companyId, "Attendance:FacePunch:Enabled", "false");
            await SetAsync(companyId, "Attendance:MobilePunch:AllowOutsideZone", "false");
        }
    }

    // ---------- trợ giúp ----------

    private async Task<HttpClient> EmployeeClientAsync(HttpClient admin, Guid companyId, string login, string[] codes)
    {
        Guid employeeId;
        using (var scope = api.Services.CreateScope())
        {
            var hr = scope.ServiceProvider.GetRequiredService<HumanResourceDbContext>();
            var employee = Employee.CreateMigrated(companyId, login.ToUpperInvariant(), $"Nhân viên {login}", null, null, null, null, null);
            hr.Employees.Add(employee);
            await hr.SaveChangesAsync();
            employeeId = employee.Id;
        }
        var permissions = await admin.GetFromJsonAsync<JsonElement>("/api/v1/Permission");
        var role = await (await admin.PostAsJsonAsync("/api/v1/Role", new { code = login.ToUpperInvariant(), name = $"Chấm công mặt {login}" })).Content.ReadFromJsonAsync<JsonElement>();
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
        var created = await admin.PostAsJsonAsync("/api/v1/User", new { loginName = login, type = "Employee", employeeId });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var user = await created.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(HttpStatusCode.Created,
            (await admin.PostAsJsonAsync($"/api/v1/User/{user.GetProperty("id").GetGuid()}/Roles", new { roleId, scopeType = "Company" })).StatusCode);
        return await api.ClientAsAsync(login);
    }

    private static async Task<Guid> EmployeeIdAsync(HttpClient client) =>
        (await client.GetFromJsonAsync<JsonElement>("/api/v1/Me")).GetProperty("employeeId").GetGuid();

    private async Task EnsureZoneAsync(Guid companyId)
    {
        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<TimeDbContext>();
        if (await db.AttendanceGeofences.IgnoreQueryFilters().AnyAsync(z => z.CompanyId == companyId && z.Code == "FACE-IT")) return;
        db.AttendanceGeofences.Add(AttendanceGeofence.Create(companyId, "FACE-IT", "Vùng thử chấm công mặt", Lat, Lon, 200, null));
        await db.SaveChangesAsync();
    }

    /// <summary>Bật/tắt bằng dòng cấu hình trên CSDL rồi nạp lại ngay (như lưu trên màn Cấu hình hệ thống).</summary>
    private async Task SetAsync(Guid companyId, string key, string value)
    {
        using (var scope = api.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<PlatformDbContext>();
            var row = await db.SystemSettings.IgnoreQueryFilters().FirstOrDefaultAsync(s => s.CompanyId == companyId && s.Key == key);
            if (row is null) db.SystemSettings.Add(row = SystemSetting.Create(companyId, key));
            row.Set(value, false);
            db.Entry(row).Property(x => x.UpdatedAt).CurrentValue = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync();
        }
        DatabaseSettingsProvider.ReloadNow();
    }

    private static async Task<PunchView> PunchJsonAsync(HttpClient client)
    {
        var response = await client.PostAsJsonAsync("/api/v1/Mobile_Punch",
            new { clientEventId = Guid.NewGuid().ToString(), latitude = Lat, longitude = Lon, accuracyMeters = 10, isMocked = false });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<PunchView>(Json))!;
    }

    private static async Task<Challenge> ChallengeAsync(HttpClient client, string purpose)
    {
        var response = await client.PostAsJsonAsync("/api/v1/Face_Profile/Challenge", new { purpose });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<Challenge>(Json))!;
    }

    /// <summary>Góc quay đúng hướng thử thách: Left → +0,4, Right → −0,4 (quy ước của FaceRules); <paramref name="wrongTurn"/> đảo dấu.</summary>
    private static double Yaw(string direction, bool wrong = false) => (direction == "Left" ? 0.4 : -0.4) * (wrong ? -1 : 1);

    private static async Task<PunchView> PunchFaceAsync(HttpClient client, int person, bool wrongTurn = false, Challenge? challenge = null, decimal latitude = Lat)
    {
        challenge ??= await ChallengeAsync(client, "Punch");
        using var form = new MultipartFormDataContent
        {
            { new StringContent(Guid.NewGuid().ToString()), "clientEventId" },
            { new StringContent(latitude.ToString(CultureInfo.InvariantCulture)), "latitude" },
            { new StringContent(Lon.ToString(CultureInfo.InvariantCulture)), "longitude" },
            { new StringContent("10"), "accuracyMeters" },
            { new StringContent("false"), "isMocked" },
            { new StringContent(challenge.Nonce), "nonce" },
        };
        form.Add(File(FakeFaceAnalyzer.Image(person)), "front", "front.jpg");
        form.Add(File(FakeFaceAnalyzer.Image(person, Yaw(challenge.Direction, wrongTurn))), "turn", "turn.jpg");
        var response = await client.PostAsync("/api/v1/Mobile_Punch/With_Face", form);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<PunchView>(Json))!;
    }

    private static async Task<HttpResponseMessage> EnrollAsync(HttpClient client, int person1, int person3, bool noFaceTurn = false, bool consentFirst = false)
    {
        if (consentFirst)
            await client.PostAsJsonAsync("/api/v1/Face_Profile/Consent",
                new { textVersion = (await client.GetFromJsonAsync<Status>("/api/v1/Face_Profile/Mine", Json))!.ConsentTextVersion });
        var challenge = await ChallengeAsync(client, "Enroll");
        using var form = new MultipartFormDataContent { { new StringContent(challenge.Nonce), "nonce" } };
        form.Add(File(FakeFaceAnalyzer.Image(person1)), "front", "1.jpg");
        form.Add(File(noFaceTurn ? FakeFaceAnalyzer.NoFace : FakeFaceAnalyzer.Image(person1, Yaw(challenge.Direction))), "turn", "2.jpg");
        form.Add(File(FakeFaceAnalyzer.Image(person3)), "front2", "3.jpg");
        return await client.PostAsync("/api/v1/Face_Profile/Enroll", form);
    }

    private static ByteArrayContent File(byte[] bytes)
    {
        var content = new ByteArrayContent(bytes);
        content.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");
        return content;
    }

    private static async Task<HttpResponseMessage> DecideAsync(HttpClient client, Profile profile, string action)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/Face_Profile/{profile.Id}/{action}") { Content = JsonContent.Create(new { note = "ok" }) };
        request.Headers.IfMatch.Add(new EntityTagHeaderValue($"\"{profile.RowVersion}\""));
        return await client.SendAsync(request);
    }
}
