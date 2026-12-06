using System.Collections.Concurrent;
using System.Reflection;
using System.Text.Json;
using Microsoft.Data.SqlClient;

namespace Ems.BuildingBlocks.Infrastructure.Localization;

/// <summary>
/// Nguồn bản dịch máy chủ (ADR-0013): (1) bản sửa trên CSDL – bảng [Platform].[Translation], khóa "server:&lt;câu gốc&gt;", thắng mọi thứ;
/// (2) bản gốc đi kèm mã – tệp <c>Localization/&lt;lang&gt;.json</c> nhúng trong từng assembly Ems.* ({ "câu tiếng Việt": "bản dịch" }).
/// Bản sửa nạp lại mỗi 30 giây và ngay khi lưu (<see cref="ReloadNow"/>) – cùng cách với cấu hình trên màn hình.
/// </summary>
public sealed class EmsTextProvider : ITextProvider, Application.Localization.ITranslationCatalog, IDisposable
{
    public const string ServerKeyPrefix = "server:";
    public static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(30);
    private static readonly List<EmsTextProvider> Instances = [];

    private readonly ConcurrentDictionary<string, Dictionary<string, string>> _catalogs = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _scanned = [];
    private readonly string? _connectionString;
    private readonly Timer? _timer;
    private volatile Dictionary<(string Language, string Key), string> _overrides = [];

    private static readonly ConcurrentDictionary<string, EmsTextProvider> Shared = new();

    /// <summary>Nguồn dùng chung theo chuỗi kết nối (test dựng nhiều host trong một tiến trình).</summary>
    public static EmsTextProvider For(string? connectionString) =>
        Shared.GetOrAdd(connectionString ?? "", cs => new EmsTextProvider(cs.Length == 0 ? null : cs, poll: true));

    public EmsTextProvider(string? connectionString, bool poll)
    {
        _connectionString = connectionString;
        AppDomain.CurrentDomain.AssemblyLoad += (_, e) => Scan(e.LoadedAssembly);
        foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies()) Scan(assembly);
        ReloadOverrides();
        if (poll && !string.IsNullOrWhiteSpace(connectionString)) _timer = new Timer(_ => ReloadOverrides(), null, PollInterval, PollInterval);
        lock (Instances) Instances.Add(this);
    }

    /// <summary>Nạp lại bản sửa ngay trong tiến trình (màn hình thư viện ngôn ngữ gọi sau khi lưu).</summary>
    public static void ReloadNow()
    {
        List<EmsTextProvider> all;
        lock (Instances) all = [.. Instances];
        foreach (var provider in all) provider.ReloadOverrides();
    }

    public string? Find(string language, string source)
    {
        if (_overrides.TryGetValue((language, ServerKeyPrefix + source), out var edited)) return edited;
        return _catalogs.TryGetValue(language, out var catalog) && catalog.TryGetValue(source, out var text) ? text : null;
    }

    /// <summary>Bản sửa của một ngôn ngữ theo tiền tố khóa ("web:", "app:"), khóa trả về đã bỏ tiền tố.</summary>
    public IReadOnlyDictionary<string, string> Overrides(string language, string prefix) =>
        _overrides.Where(o => o.Key.Language == language && o.Key.Key.StartsWith(prefix, StringComparison.Ordinal))
            .ToDictionary(o => o.Key.Key[prefix.Length..], o => o.Value);

    /// <summary>Thư viện ngôn ngữ: mọi msgid của máy chủ → bản gốc (tiếng Việt = chính câu đó; danh sách msgid lấy từ bản tiếng Anh).</summary>
    public IReadOnlyDictionary<string, string> Server(string language)
    {
        var english = Catalog(Languages.English);
        if (language == Languages.English) return english;
        var own = Catalog(language);
        return english.Keys.ToDictionary(k => k, k => own.TryGetValue(k, out var text) ? text : k, StringComparer.Ordinal);
    }

    void Application.Localization.ITranslationCatalog.Reload() => ReloadNow();

    /// <summary>Bản gốc của một ngôn ngữ (test phủ bản dịch).</summary>
    public IReadOnlyDictionary<string, string> Catalog(string language) =>
        _catalogs.TryGetValue(language, out var catalog) ? catalog : new Dictionary<string, string>();

    private void Scan(Assembly assembly)
    {
        var name = assembly.GetName().Name;
        if (name is null || !name.StartsWith("Ems.", StringComparison.Ordinal) || assembly.IsDynamic) return;
        lock (_scanned)
        {
            if (!_scanned.Add(name)) return;
            foreach (var resource in assembly.GetManifestResourceNames())
            {
                // <RootNamespace>.Localization.<lang>.json hoặc <RootNamespace>.Localization.<lang>.<nhóm>.json (nhiều tệp một ngôn ngữ)
                var parts = resource.Split('.');
                var at = Array.LastIndexOf(parts, "Localization");
                if (parts[^1] != "json" || at < 0 || at + 2 >= parts.Length) continue;
                var language = parts[at + 1];
                using var stream = assembly.GetManifestResourceStream(resource);
                if (stream is null) continue;
                var entries = JsonSerializer.Deserialize<Dictionary<string, string>>(stream) ?? [];
                var catalog = _catalogs.GetOrAdd(language, _ => new Dictionary<string, string>(StringComparer.Ordinal));
                lock (catalog)
                    foreach (var (key, value) in entries) catalog[key] = value;
            }
        }
    }

    private void ReloadOverrides()
    {
        if (string.IsNullOrWhiteSpace(_connectionString)) return;
        try
        {
            using var connection = new SqlConnection(_connectionString);
            connection.Open();
            using var command = connection.CreateCommand();
            // Toàn hệ thống cài đặt: cùng khóa ở nhiều công ty → bản sửa sau cùng thắng (như System_Setting).
            command.CommandText = """
                IF OBJECT_ID(N'[Platform].[Translation]') IS NOT NULL
                SELECT Translation_Language, Translation_Key, Translation_Value FROM [Platform].[Translation] WHERE Translation_Value IS NOT NULL
                ORDER BY COALESCE(Translation_Updated_At, Translation_Created_At)
                """;
            using var reader = command.ExecuteReader();
            var values = new Dictionary<(string, string), string>();
            while (reader.Read()) values[(reader.GetString(0).ToLowerInvariant(), reader.GetString(1))] = reader.GetString(2);
            _overrides = values;
        }
        catch (Exception ex) when (ex is SqlException or InvalidOperationException)
        {
            // CSDL chưa sẵn sàng / chưa có bảng: giữ bản sửa đang có.
        }
    }

    public void Dispose()
    {
        _timer?.Dispose();
        lock (Instances) Instances.Remove(this);
    }
}
