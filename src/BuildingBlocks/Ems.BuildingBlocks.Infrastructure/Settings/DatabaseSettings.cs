using System.Security.Cryptography;
using System.Text;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;

namespace Ems.BuildingBlocks.Infrastructure.Settings;

// Module cấu hình (quyết định chủ dự án 2026-11-23): tham số tích hợp sửa trên màn hình, lưu bảng [Platform].[System_Setting], áp dụng ngay (không khởi
// động lại), ưu tiên hơn biến môi trường/appsettings; khóa bí mật mã hóa bằng MỘT khóa chủ (Settings:MasterKey – biến môi trường, không lưu CSDL).

/// <summary>Mã hóa / giải mã giá trị bí mật của cấu hình: AES-256-GCM, khóa dẫn xuất HKDF từ Settings:MasterKey (base64, ≥ 32 byte).</summary>
public sealed class SettingsCipher
{
    private const string Prefix = "s1:";
    private static readonly byte[] Info = Encoding.UTF8.GetBytes("EMS.SystemSetting.v1");
    private readonly byte[]? _key;

    public SettingsCipher(string? masterKey)
    {
        if (string.IsNullOrWhiteSpace(masterKey)) return;
        byte[] raw;
        try
        {
            raw = Convert.FromBase64String(masterKey.Trim());
        }
        catch (FormatException)
        {
            raw = Encoding.UTF8.GetBytes(masterKey.Trim());
        }
        if (raw.Length >= 32) _key = HKDF.DeriveKey(HashAlgorithmName.SHA256, raw, 32, info: Info);
    }

    public bool Available => _key is not null;

    public string Protect(string value)
    {
        if (_key is null) throw new InvalidOperationException("Chưa đặt khóa chủ Settings:MasterKey.");
        var plain = Encoding.UTF8.GetBytes(value);
        var nonce = RandomNumberGenerator.GetBytes(12);
        var tag = new byte[16];
        var cipher = new byte[plain.Length];
        using (var aes = new AesGcm(_key, 16)) aes.Encrypt(nonce, plain, cipher, tag);
        return Prefix + Convert.ToBase64String([.. nonce, .. tag, .. cipher]);
    }

    public string? Unprotect(string? stored)
    {
        if (_key is null || stored is null || !stored.StartsWith(Prefix, StringComparison.Ordinal)) return null;
        try
        {
            var data = Convert.FromBase64String(stored[Prefix.Length..]);
            if (data.Length < 28) return null;
            var plain = new byte[data.Length - 28];
            using var aes = new AesGcm(_key, 16);
            aes.Decrypt(data.AsSpan(0, 12), data.AsSpan(28), data.AsSpan(12, 16), plain);
            return Encoding.UTF8.GetString(plain);
        }
        catch (Exception ex) when (ex is FormatException or CryptographicException)
        {
            return null;
        }
    }
}

/// <summary>
/// Nguồn cấu hình từ CSDL, thêm SAU biến môi trường nên giá trị trên màn hình thắng. Đọc lúc khởi động, rồi kiểm tra thay đổi mỗi
/// <see cref="PollInterval"/> (Worker và các bản API khác) hoặc nạp ngay khi chính tiến trình này lưu (<see cref="ReloadNow"/>). Bảng chưa có (chưa migrate)
/// hoặc CSDL không kết nối được → bỏ qua, giữ giá trị cũ.
/// </summary>
public sealed class DatabaseSettingsProvider : ConfigurationProvider, IDisposable
{
    public static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(30);
    private static readonly List<DatabaseSettingsProvider> Instances = [];
    private readonly string? _connectionString;
    private readonly SettingsCipher _cipher;
    private readonly Timer? _timer;
    private string _fingerprint = "";

    public DatabaseSettingsProvider(string? connectionString, SettingsCipher cipher, bool poll)
    {
        _connectionString = connectionString;
        _cipher = cipher;
        if (poll && !string.IsNullOrWhiteSpace(connectionString)) _timer = new Timer(_ => ReloadIfChanged(), null, PollInterval, PollInterval);
        lock (Instances) Instances.Add(this);
    }

    /// <summary>Các khóa đang lấy từ CSDL (màn hình Cấu hình hiện nguồn giá trị).</summary>
    public IReadOnlyCollection<string> StoredKeys => Data.Keys.ToList();

    /// <summary>Nạp lại ngay mọi nguồn CSDL của tiến trình (sau khi lưu trên màn hình).</summary>
    public static void ReloadNow()
    {
        List<DatabaseSettingsProvider> all;
        lock (Instances) all = [.. Instances];
        foreach (var provider in all) provider.ReloadIfChanged();
    }

    public static IReadOnlyCollection<string> CurrentStoredKeys()
    {
        lock (Instances) return Instances.SelectMany(i => i.StoredKeys).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    public override void Load()
    {
        if (Read() is { } values)
        {
            Data = values;
            _fingerprint = Fingerprint(values);
        }
    }

    private void ReloadIfChanged()
    {
        if (Read() is not { } values) return;
        var fingerprint = Fingerprint(values);
        if (fingerprint == _fingerprint) return;
        Data = values;
        _fingerprint = fingerprint;
        OnReload();
    }

    private Dictionary<string, string?>? Read()
    {
        if (string.IsNullOrWhiteSpace(_connectionString)) return null;
        try
        {
            using var connection = new SqlConnection(_connectionString);
            connection.Open();
            using var command = connection.CreateCommand();
            // Toàn hệ thống cài đặt: cùng khóa ở nhiều công ty → giá trị sửa sau cùng thắng. Giá trị NULL = dùng lại biến môi trường/mặc định.
            command.CommandText = """
                IF OBJECT_ID(N'[Platform].[System_Setting]') IS NOT NULL
                SELECT [System_Setting_Key], [System_Setting_Value], [System_Setting_Is_Secret]
                FROM [Platform].[System_Setting]
                WHERE [System_Setting_Value] IS NOT NULL
                ORDER BY COALESCE([System_Setting_Updated_At], [System_Setting_Created_At])
                """;
            command.CommandTimeout = 10;
            var values = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                var key = reader.GetString(0);
                var value = reader.IsDBNull(1) ? null : reader.GetString(1);
                var secret = reader.GetBoolean(2);
                var plain = secret ? _cipher.Unprotect(value) : value;
                if (plain is not null) values[key] = plain;
            }
            return values;
        }
        catch (Exception ex) when (ex is SqlException or InvalidOperationException)
        {
            return null;
        }
    }

    private static string Fingerprint(Dictionary<string, string?> values) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join("\n", values.OrderBy(v => v.Key, StringComparer.OrdinalIgnoreCase)
            .Select(v => $"{v.Key}={v.Value}")))));

    public void Dispose()
    {
        _timer?.Dispose();
        lock (Instances) Instances.Remove(this);
    }
}

internal sealed class DatabaseSettingsSource(IConfiguration bootstrap, bool poll) : IConfigurationSource
{
    public IConfigurationProvider Build(IConfigurationBuilder builder) =>
        new DatabaseSettingsProvider(bootstrap.GetConnectionString("Ems"), new SettingsCipher(bootstrap["Settings:MasterKey"]), poll);
}

public static class DatabaseSettingsExtensions
{
    /// <summary>Thêm cấu hình từ màn hình Cấu hình (gọi SAU khi đã có biến môi trường – Program.cs của Api và Worker).</summary>
    public static IConfigurationManager AddEmsDatabaseSettings(this IConfigurationManager configuration, bool poll = true)
    {
        ((IConfigurationBuilder)configuration).Add(new DatabaseSettingsSource(configuration, poll));
        return configuration;
    }
}

/// <summary>
/// IOptions&lt;T&gt; luôn trả giá trị hiện hành (qua IOptionsMonitor): cấu hình sửa trên màn hình áp dụng ngay cả với dịch vụ singleton đọc
/// <c>options.Value</c> mỗi lần dùng.
/// </summary>
internal sealed class LiveOptions<T>(IOptionsMonitor<T> monitor) : IOptions<T> where T : class
{
    public T Value => monitor.CurrentValue;
}

internal sealed class SettingsServices(IConfiguration configuration) : Application.Settings.ISettingsSecrets, Application.Settings.ISettingsReloader
{
    private readonly SettingsCipher _cipher = new(configuration["Settings:MasterKey"]);

    public bool Available => _cipher.Available;

    public string Protect(string value) => _cipher.Protect(value);

    public string? Unprotect(string protectedValue) => _cipher.Unprotect(protectedValue);

    public void Reload() => DatabaseSettingsProvider.ReloadNow();

    public IReadOnlyCollection<string> StoredKeys() => DatabaseSettingsProvider.CurrentStoredKeys();

    public string? Current(string key) => configuration[key];
}
