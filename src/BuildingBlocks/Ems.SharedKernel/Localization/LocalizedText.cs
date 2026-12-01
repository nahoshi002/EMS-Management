using System.Text.Json;

namespace Ems.SharedKernel.Localization;

/// <summary>
/// Câu hệ thống LƯU vào CSDL nhưng hiển thị theo ngôn ngữ người xem (ADR-0013) – vd nhật ký xử lý khiếu nại: lưu mẫu tiếng Việt + tham số (đã định dạng
/// thành chữ) kèm dấu nhận biết; đọc ra thì dựng lại bằng <see cref="Texts.F"/>. Bản ghi cũ (chữ thường) giữ nguyên. Tệp xuất/báo cáo gọi
/// <see cref="Render(string?, string)"/> với tiếng Việt.
/// </summary>
public static class LocalizedText
{
    private const string Marker = "⁣i18n:";

    private sealed record Payload(string T, string[] A);

    /// <summary>Mẫu tiếng Việt có {0}, {1}… và tham số (đổi sang chữ lúc ghi).</summary>
    public static string Encode(string sourceTemplate, params object?[] args) =>
        Marker + JsonSerializer.Serialize(new Payload(sourceTemplate, args.Select(a => a?.ToString() ?? "").ToArray()));

    /// <summary>Chữ hiển thị trong ngôn ngữ hiện hành.</summary>
    public static string? Render(string? stored) => Render(stored, LanguageContext.Current);

    public static string? Render(string? stored, string language)
    {
        if (stored is null || !stored.StartsWith(Marker, StringComparison.Ordinal)) return stored;
        try
        {
            var payload = JsonSerializer.Deserialize<Payload>(stored[Marker.Length..]);
            if (payload is null) return stored;
            return string.Format(System.Globalization.CultureInfo.CurrentCulture, Texts.In(language, payload.T), payload.A.Cast<object?>().ToArray());
        }
        catch (Exception ex) when (ex is JsonException or FormatException)
        {
            return stored;
        }
    }
}
