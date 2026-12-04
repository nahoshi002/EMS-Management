using System.Globalization;
using Ems.SharedKernel.Results;

namespace Ems.BuildingBlocks.Application.DataCorrection;

/// <summary>
/// Đổi giá trị của công cụ quản trị dữ liệu giữa kiểu CLR của cột và chuỗi bất biến văn hóa: ngày <c>yyyy-MM-dd</c>, thời điểm ISO 8601,
/// số dấu chấm, enum theo tên, true/false. Chuỗi rỗng = null.
/// </summary>
public static class CorrectionValues
{
    public static string KindOf(Type type)
    {
        var t = Nullable.GetUnderlyingType(type) ?? type;
        if (t.IsEnum) return CorrectionKinds.Enum;
        if (t == typeof(string)) return CorrectionKinds.Text;
        if (t == typeof(bool)) return CorrectionKinds.Bool;
        if (t == typeof(int) || t == typeof(long) || t == typeof(short) || t == typeof(byte)) return CorrectionKinds.Integer;
        if (t == typeof(decimal) || t == typeof(double) || t == typeof(float)) return CorrectionKinds.Decimal;
        if (t == typeof(DateOnly)) return CorrectionKinds.Date;
        if (t == typeof(DateTimeOffset) || t == typeof(DateTime)) return CorrectionKinds.DateTime;
        if (t == typeof(TimeOnly) || t == typeof(TimeSpan)) return CorrectionKinds.Time;
        if (t == typeof(Guid)) return CorrectionKinds.Guid;
        return "Unsupported";
    }

    public static string? Format(object? value) => value switch
    {
        null => null,
        string s => s,
        bool b => b ? "true" : "false",
        DateOnly d => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        DateTimeOffset o => o.ToString("O", CultureInfo.InvariantCulture),
        DateTime dt => dt.ToString("O", CultureInfo.InvariantCulture),
        TimeOnly t => t.ToString("HH:mm:ss", CultureInfo.InvariantCulture),
        TimeSpan ts => ts.ToString("c", CultureInfo.InvariantCulture),
        Guid g => g.ToString("D"),
        byte[] => null,
        IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
        _ => value.ToString(),
    };

    /// <summary>Đổi <paramref name="raw"/> sang kiểu <paramref name="type"/>; lỗi Validation có mã <c>OVERRIDE_VALUE_INVALID</c> theo cột.</summary>
    public static Result<object?> Parse(string column, Type type, string? raw, bool nullable, int? maxLength)
    {
        var t = Nullable.GetUnderlyingType(type) ?? type;
        if (string.IsNullOrEmpty(raw) && t != typeof(string) || raw is null)
            return nullable ? Result.Success<object?>(null) : Invalid(column, "Trường bắt buộc, không được để trống.");

        if (t == typeof(string))
        {
            if (raw.Length == 0 && !nullable) return Invalid(column, "Trường bắt buộc, không được để trống.");
            if (maxLength is { } max && raw.Length > max) return Invalid(column, Texts.F("Tối đa {0} ký tự.", max));
            return Result.Success<object?>(raw.Length == 0 && nullable ? null : raw);
        }

        var c = CultureInfo.InvariantCulture;
        object? value = null;
        var ok = true;
        if (t.IsEnum)
        {
            ok = Enum.TryParse(t, raw, ignoreCase: false, out value) && Enum.IsDefined(t, value!) && !int.TryParse(raw, out _);
            if (!ok) return Invalid(column, Texts.F("Giá trị phải là một trong: {0}.", string.Join(", ", Enum.GetNames(t))));
        }
        else if (t == typeof(bool)) { ok = bool.TryParse(raw, out var v); value = v; }
        else if (t == typeof(int)) { ok = int.TryParse(raw, NumberStyles.Integer, c, out var v); value = v; }
        else if (t == typeof(long)) { ok = long.TryParse(raw, NumberStyles.Integer, c, out var v); value = v; }
        else if (t == typeof(short)) { ok = short.TryParse(raw, NumberStyles.Integer, c, out var v); value = v; }
        else if (t == typeof(byte)) { ok = byte.TryParse(raw, NumberStyles.Integer, c, out var v); value = v; }
        else if (t == typeof(decimal)) { ok = decimal.TryParse(raw, NumberStyles.Number, c, out var v); value = v; }
        else if (t == typeof(double)) { ok = double.TryParse(raw, NumberStyles.Float, c, out var v); value = v; }
        else if (t == typeof(float)) { ok = float.TryParse(raw, NumberStyles.Float, c, out var v); value = v; }
        else if (t == typeof(DateOnly)) { ok = DateOnly.TryParseExact(raw, "yyyy-MM-dd", c, DateTimeStyles.None, out var v); value = v; }
        else if (t == typeof(DateTimeOffset)) { ok = DateTimeOffset.TryParse(raw, c, DateTimeStyles.RoundtripKind, out var v); value = v.ToUniversalTime(); }
        else if (t == typeof(DateTime)) { ok = DateTime.TryParse(raw, c, DateTimeStyles.RoundtripKind, out var v); value = v; }
        else if (t == typeof(TimeOnly)) { ok = TimeOnly.TryParse(raw, c, out var v); value = v; }
        else if (t == typeof(TimeSpan)) { ok = TimeSpan.TryParse(raw, c, out var v); value = v; }
        else if (t == typeof(Guid)) { ok = Guid.TryParse(raw, out var v) && v != Guid.Empty; value = v; }
        else return Invalid(column, "Kiểu dữ liệu này không sửa được bằng công cụ.");

        return ok ? Result.Success<object?>(value) : Invalid(column, Texts.F("Giá trị không đúng định dạng {0}.", KindOf(t)));
    }

    private static Error Invalid(string column, string message) =>
        Error.Validation("OVERRIDE_VALUE_INVALID", $"{column}: {message}", new Dictionary<string, string[]> { [column] = [message] });
}
