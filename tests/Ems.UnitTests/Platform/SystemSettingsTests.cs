using Ems.BuildingBlocks.Application.Settings;
using Ems.BuildingBlocks.Infrastructure.Settings;
using Ems.Modules.Platform.Application;
using Ems.Modules.Platform.Application.Settings;
using Ems.UnitTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Ems.UnitTests.Platform;

/// <summary>
/// Module cấu hình (quyết định chủ dự án 2026-11-23): sửa tham số tích hợp trên màn hình, kiểm hợp lệ trước khi áp dụng, bí mật mã hóa bằng khóa chủ và
/// không bao giờ trả lại, nhật ký sửa không chứa giá trị bí mật, quyền nhạy cảm.
/// </summary>
public sealed class SystemSettingsTests : IDisposable
{
    private readonly FakeSettings _settings = new();
    private readonly TestApp _app;

    public SystemSettingsTests() => _app = new TestApp(configure: s =>
    {
        s.AddSingleton<ISettingsSecrets>(_settings);
        s.AddSingleton<ISettingsReloader>(_settings);
    });

    [Fact]
    public async Task Saving_validates_types_encrypts_secrets_reloads_and_audits_without_secret_values()
    {
        var saved = await _app.Send(new SaveSystemSettingsCommand(
        [
            new("Email:Smtp:Host", "smtp.benhvien.vn"),
            new("Email:Smtp:Port", "465"),
            new("Email:Smtp:EnableSsl", "TRUE"),
            new("Email:Smtp:Password", "mat-khau"),
            new("Channels:Zalo:Mode", "http"),
        ]));
        Assert.True(saved.IsSuccess, saved.IsFailure ? saved.Error.Message : null);
        Assert.Equal(1, _settings.Reloads);

        var rows = await _app.Sys(db => db.SystemSettings.ToDictionaryAsync(s => s.Key));
        Assert.Equal("true", rows["Email:Smtp:EnableSsl"].Value);      // chuẩn hóa
        Assert.Equal("Http", rows["Channels:Zalo:Mode"].Value);        // đúng giá trị trong danh sách
        Assert.True(rows["Email:Smtp:Password"].IsSecret);
        Assert.StartsWith("s1:", rows["Email:Smtp:Password"].Value);   // bản mã, không phải "mat-khau"
        Assert.Equal("mat-khau", _settings.Cipher.Unprotect(rows["Email:Smtp:Password"].Value));

        var password = saved.Value.Groups.SelectMany(g => g.Items).Single(i => i.Key == "Email:Smtp:Password");
        Assert.Null(password.Value);                                      // bí mật không bao giờ trả về
        Assert.Equal("Email__Smtp__Password", password.EnvironmentName);

        // Mọi dòng nhật ký (thay đổi bản ghi + sửa cấu hình) không chứa mật khẩu gốc.
        var audits = await _app.Sys(db => db.AuditLogs.Where(a => a.ResourceType == "System_Setting").ToListAsync());
        Assert.All(audits, a => Assert.DoesNotContain("mat-khau", a.BeforeAfter ?? ""));
        var update = Assert.Single(audits, a => a.Action == "Update" && a.ResourceId == null);
        Assert.Contains("(đã đổi)", update.BeforeAfter);
        Assert.Contains("smtp.benhvien.vn", update.BeforeAfter);

        // Bí mật để trống = giữ nguyên; Reset = bỏ giá trị trên màn hình.
        await _app.Send(new SaveSystemSettingsCommand([new("Email:Smtp:Password", ""), new("Email:Smtp:Host", null, Reset: true)]));
        rows = await _app.Sys(db => db.SystemSettings.ToDictionaryAsync(s => s.Key));
        Assert.Equal("mat-khau", _settings.Cipher.Unprotect(rows["Email:Smtp:Password"].Value));
        Assert.Null(rows["Email:Smtp:Host"].Value);
    }

    [Fact]
    public async Task Invalid_values_unknown_keys_and_secrets_without_master_key_are_rejected_and_nothing_is_saved()
    {
        var invalid = await _app.Send(new SaveSystemSettingsCommand(
        [
            new("Email:Smtp:Port", "99999"),
            new("Channels:Sms:Url", "ftp://x"),
            new("Email:Smtp:FromAddress", "khong-phai-email"),
            new("Push:Mode", "Bat"),
            new("ConnectionStrings:Ems", "Server=hack"),   // ngoài danh mục: chuỗi kết nối chỉ đặt ở biến môi trường
            new("Email:Smtp:Host", "ok.vn"),
        ]));
        Assert.Equal("SETTINGS_INVALID", invalid.Error.Code);
        Assert.Equal(5, invalid.Error.FieldErrors!.Count);
        Assert.Equal(0, await _app.Sys(db => db.SystemSettings.CountAsync()));

        _settings.Available = false;
        var secret = await _app.Send(new SaveSystemSettingsCommand([new("Channels:Zalo:SecretKey", "abc")]));
        Assert.Contains("Settings__MasterKey", secret.Error.FieldErrors!["Channels:Zalo:SecretKey"][0]);
        Assert.False((await _app.Send(new GetSystemSettingsQuery())).Value.MasterKeyConfigured);
    }

    [Fact]
    public async Task Settings_need_their_own_sensitive_permission()
    {
        _app.Permissions.Denied.Add(PlatformPermissions.Setting.Manage);
        Assert.True((await _app.Send(new SaveSystemSettingsCommand([new("Email:Smtp:Host", "x.vn")]))).IsFailure);
        Assert.True((await _app.Send(new GetSystemSettingsQuery())).IsSuccess); // xem vẫn được (quyền Read riêng)
        _app.Permissions.Denied.Add(PlatformPermissions.Setting.Read);
        Assert.True((await _app.Send(new GetSystemSettingsQuery())).IsFailure);
    }

    public void Dispose() => _app.Dispose();

    private sealed class FakeSettings : ISettingsSecrets, ISettingsReloader
    {
        public SettingsCipher Cipher { get; } = new(Convert.ToBase64String(new byte[32].Select((_, i) => (byte)i).ToArray()));

        public bool Available { get; set; } = true;

        public int Reloads { get; private set; }

        public string Protect(string value) => Cipher.Protect(value);

        public string? Unprotect(string protectedValue) => Cipher.Unprotect(protectedValue);

        public void Reload() => Reloads++;

        public IReadOnlyCollection<string> StoredKeys() => [];

        public string? Current(string key) => null;
    }
}
