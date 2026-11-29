using System.Security.Cryptography;
using Ems.BuildingBlocks.Infrastructure.Settings;
using Ems.Modules.Platform.Domain;
using Ems.Modules.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Ems.IntegrationTests;

/// <summary>
/// Module cấu hình (quyết định 2026-11-23): giá trị lưu ở [Platform].[System_Setting] (bảng thật trên SQL Server) được nguồn cấu hình đọc, ưu tiên hơn
/// biến môi trường; giá trị bí mật giải mã bằng khóa chủ; NULL = không ghi đè; sửa sau lúc khởi động → nạp lại ngay (ReloadNow) và báo thay đổi.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class SystemSettingsTests(EmsApiFixture api)
{
    [IntegrationFact]
    public async Task Database_settings_override_environment_decrypt_secrets_and_reload_without_restart()
    {
        var masterKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        var cipher = new SettingsCipher(masterKey);
        var company = Guid.NewGuid();
        using (var scope = api.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<PlatformDbContext>();
            var host = SystemSetting.Create(company, "Email:Smtp:Host");
            host.Set("smtp.benhvien.test", false);
            var secret = SystemSetting.Create(company, "Email:Smtp:Password");
            secret.Set(cipher.Protect("mat-khau-bi-mat"), true);
            var cleared = SystemSetting.Create(company, "Email:Smtp:FromName");
            cleared.Set(null, false); // NULL = dùng lại biến môi trường
            db.SystemSettings.AddRange(host, secret, cleared);
            await db.SaveChangesAsync();
        }

        var configuration = new ConfigurationManager();
        configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Ems"] = SqlServer.For(api.Database),
            ["Settings:MasterKey"] = masterKey,
            ["Email:Smtp:Host"] = "smtp.env.test",
            ["Email:Smtp:FromName"] = "Từ biến môi trường",
        });
        configuration.AddEmsDatabaseSettings(poll: false);

        Assert.Equal("smtp.benhvien.test", configuration["Email:Smtp:Host"]);       // màn hình thắng biến môi trường
        Assert.Equal("mat-khau-bi-mat", configuration["Email:Smtp:Password"]);       // bí mật giải mã
        Assert.Equal("Từ biến môi trường", configuration["Email:Smtp:FromName"]);    // NULL không ghi đè

        var changed = false;
        Microsoft.Extensions.Primitives.ChangeToken.OnChange(((IConfiguration)configuration).GetReloadToken, () => changed = true);
        using (var scope = api.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<PlatformDbContext>();
            var row = await db.SystemSettings.IgnoreQueryFilters().SingleAsync(s => s.CompanyId == company && s.Key == "Email:Smtp:Host");
            row.Set("smtp2.benhvien.test", false);
            db.Entry(row).Property(x => x.UpdatedAt).CurrentValue = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync();
        }
        DatabaseSettingsProvider.ReloadNow();
        Assert.Equal("smtp2.benhvien.test", configuration["Email:Smtp:Host"]);
        Assert.True(changed);

        // Khóa chủ khác → không giải mã được → bỏ qua (không đưa bản mã vào cấu hình).
        var wrong = new ConfigurationManager();
        wrong.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Ems"] = SqlServer.For(api.Database),
            ["Settings:MasterKey"] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)),
        });
        wrong.AddEmsDatabaseSettings(poll: false);
        Assert.Null(wrong["Email:Smtp:Password"]);
    }
}
