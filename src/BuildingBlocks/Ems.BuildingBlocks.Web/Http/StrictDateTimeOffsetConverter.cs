using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Ems.BuildingBlocks.Web.Http;

/// <summary>
/// NFR-TIME-001: thời điểm gửi lên API phải ghi rõ múi giờ (<c>Z</c> hoặc <c>±hh:mm</c>). Không có múi giờ thì System.Text.Json mặc định theo múi giờ
/// máy chủ – lượt chấm công, đơn nghỉ… lệch giờ khi máy chủ chạy UTC. Thiếu múi giờ → 400. Ghi ra giữ định dạng ISO 8601 có múi giờ.
/// </summary>
public sealed partial class StrictDateTimeOffsetConverter : JsonConverter<DateTimeOffset>
{
    [GeneratedRegex(@"(Z|[+-]\d{2}:?\d{2})$", RegexOptions.IgnoreCase)]
    private static partial Regex OffsetSuffix();

    public override DateTimeOffset Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        var text = reader.GetString();
        if (string.IsNullOrWhiteSpace(text) || text.Trim().Length <= 10 || !OffsetSuffix().IsMatch(text.Trim())
            || !DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out var value))
            throw new JsonException($"Thời điểm '{text}' phải theo ISO 8601 và ghi rõ múi giờ (vd 2026-11-10T07:58:00+07:00 hoặc …Z).");
        return value;
    }

    public override void Write(Utf8JsonWriter writer, DateTimeOffset value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value.ToString("O", CultureInfo.InvariantCulture));
}
