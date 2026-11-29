using System.Globalization;

namespace Ems.SharedKernel.Localization;

/// <summary>
/// Ngôn ngữ giao diện hỗ trợ (2026-11-29: thêm tiếng Anh; mặc định tiếng Việt). Khách (web/app) gửi <c>Accept-Language: vi|en</c>.
/// </summary>
public static class Languages
{
    public const string Vietnamese = "vi";
    public const string English = "en";
    public const string Default = Vietnamese;

    public static readonly IReadOnlyList<string> Supported = [Vietnamese, English];

    public static bool IsSupported(string? code) => code is not null && Supported.Contains(code, StringComparer.OrdinalIgnoreCase);

    /// <summary>"en-US" → "en"; mã không hỗ trợ / trống → null.</summary>
    public static string? Match(string? code)
    {
        if (string.IsNullOrWhiteSpace(code)) return null;
        var primary = code.Trim().Split('-', '_')[0].ToLowerInvariant();
        return IsSupported(primary) ? primary : null;
    }

    /// <summary>Ngôn ngữ hỗ trợ đầu tiên theo thứ tự ưu tiên (q) của header Accept-Language; không có → null.</summary>
    public static string? FromAcceptLanguage(string? header)
    {
        if (string.IsNullOrWhiteSpace(header)) return null;
        return header.Split(',')
            .Select((part, index) =>
            {
                var pieces = part.Split(';');
                var q = 1.0;
                foreach (var p in pieces.Skip(1))
                {
                    var kv = p.Trim();
                    if (kv.StartsWith("q=", StringComparison.OrdinalIgnoreCase)
                        && double.TryParse(kv[2..], NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed)) q = parsed;
                }
                return (Code: Match(pieces[0]), Q: q, Index: index);
            })
            .Where(x => x.Code is not null && x.Q > 0)
            .OrderByDescending(x => x.Q).ThenBy(x => x.Index)
            .Select(x => x.Code)
            .FirstOrDefault();
    }
}

/// <summary>
/// Ngôn ngữ đang dùng cho luồng xử lý hiện tại: request (middleware đọc Accept-Language) hoặc người nhận (Worker tạo thông báo/push/email).
/// Không đặt → tiếng Việt.
/// </summary>
public static class LanguageContext
{
    private static readonly AsyncLocal<string?> Value = new();

    public static string Current => Value.Value ?? Languages.Default;

    /// <summary>Đặt ngôn ngữ cho phạm vi <c>using</c>; mã không hỗ trợ → tiếng Việt.</summary>
    public static IDisposable Use(string? language)
    {
        var previous = Value.Value;
        Value.Value = Languages.Match(language) ?? Languages.Default;
        return new Restore(previous);
    }

    private sealed class Restore(string? previous) : IDisposable
    {
        private bool _done;
        public void Dispose()
        {
            if (_done) return;
            _done = true;
            Value.Value = previous;
        }
    }
}

/// <summary>Nguồn bản dịch: bản gốc đi kèm mã (en.json nhúng) + bản sửa trên CSDL (thư viện ngôn ngữ). Trả null khi không có.</summary>
public interface ITextProvider
{
    string? Find(string language, string source);
}

/// <summary>
/// Dịch chữ máy chủ theo mô hình "msgid = câu tiếng Việt gốc" (ADR-0013, 2026-11-29): mã nguồn vẫn viết câu tiếng Việt; bản ngôn ngữ khác tra theo
/// chính câu đó. Câu có tham số dùng <see cref="F"/> với chỗ trống {0}, {1}… (dịch mẫu trước rồi điền tham số). Không có bản dịch → giữ câu gốc.
/// </summary>
public static class Texts
{
    private static ITextProvider? _provider;

    /// <summary>Gắn nguồn bản dịch (hạ tầng gọi lúc khởi động).</summary>
    public static void UseProvider(ITextProvider provider) => _provider = provider;

    /// <summary>Câu trong ngôn ngữ hiện hành (<see cref="LanguageContext.Current"/>).</summary>
    public static string T(string source) => In(LanguageContext.Current, source);

    /// <summary>Câu có tham số trong ngôn ngữ hiện hành: dịch mẫu rồi điền {0}, {1}…</summary>
    public static string F(string sourceTemplate, params object?[] args) => string.Format(CultureInfo.CurrentCulture, T(sourceTemplate), args);

    /// <summary>Câu trong một ngôn ngữ cụ thể (bản sửa trên CSDL áp cho cả tiếng Việt).</summary>
    public static string In(string language, string source)
    {
        if (string.IsNullOrEmpty(source)) return source;
        return _provider?.Find(language, source) ?? source;
    }
}
