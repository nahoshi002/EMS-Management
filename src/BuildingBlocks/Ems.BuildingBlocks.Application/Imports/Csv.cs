using System.Text;

namespace Ems.BuildingBlocks.Application.Imports;

/// <summary>
/// CSV theo RFC 4180 (dấu phẩy, nháy kép, xuống dòng trong ô có nháy), UTF-8 có hoặc không BOM. Không phụ thuộc thư viện ngoài.
/// </summary>
public static class Csv
{
    public sealed class CsvFormatException(string message) : Exception(message);

    /// <summary>Đọc toàn bộ bản ghi; mỗi bản ghi kèm số dòng bắt đầu trong tệp.</summary>
    public static IReadOnlyList<(int Line, string[] Fields)> Parse(string text)
    {
        if (text.Length > 0 && text[0] == '﻿') text = text[1..];
        var records = new List<(int, string[])>();
        var fields = new List<string>();
        var field = new StringBuilder();
        var line = 1;
        var recordLine = 1;
        var inQuotes = false;
        var fieldStarted = false;

        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (inQuotes)
            {
                if (c == '"')
                {
                    if (i + 1 < text.Length && text[i + 1] == '"') { field.Append('"'); i++; }
                    else inQuotes = false;
                }
                else
                {
                    if (c == '\n') line++;
                    field.Append(c);
                }
                continue;
            }

            switch (c)
            {
                case '"' when field.Length == 0 && !fieldStarted:
                    inQuotes = true;
                    fieldStarted = true;
                    break;
                case ',':
                    fields.Add(field.ToString());
                    field.Clear();
                    fieldStarted = false;
                    break;
                case '\r':
                    break;
                case '\n':
                    fields.Add(field.ToString());
                    field.Clear();
                    fieldStarted = false;
                    if (fields.Count > 1 || fields[0].Length > 0) records.Add((recordLine, fields.ToArray()));
                    fields.Clear();
                    line++;
                    recordLine = line;
                    break;
                default:
                    field.Append(c);
                    fieldStarted = true;
                    break;
            }
        }

        if (inQuotes) throw new CsvFormatException(Texts.F("Thiếu dấu nháy đóng ở bản ghi bắt đầu dòng {0}.", recordLine));
        fields.Add(field.ToString());
        if (fields.Count > 1 || fields[0].Length > 0) records.Add((recordLine, fields.ToArray()));
        return records;
    }

    public static string Escape(string? value)
    {
        value = NeutralizeFormula(value ?? string.Empty);
        return value.IndexOfAny([',', '"', '\n', '\r']) >= 0 ? $"\"{value.Replace("\"", "\"\"")}\"" : value;
    }

    /// <summary>
    /// Chốt bảo mật 2026-12-06 (chèn công thức CSV): ô bắt đầu bằng = + - @ tab hoặc xuống dòng bị Excel hiểu là công thức (vd =HYPERLINK(...) do người dùng
    /// nhập vào tên, nội dung khiếu nại) → thêm dấu ' phía trước để Excel hiện như chữ. Số thật (vd -5000, +84912345678) giữ nguyên.
    /// </summary>
    public static string NeutralizeFormula(string value)
    {
        if (value.Length == 0 || value[0] is not ('=' or '+' or '-' or '@' or '\t' or '\r')) return value;
        return decimal.TryParse(value, System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out _) ? value : "'" + value;
    }

    /// <summary>Ghi CSV UTF-8 có BOM để Excel mở đúng tiếng Việt.</summary>
    public static byte[] Write(IEnumerable<IEnumerable<string?>> rows)
    {
        var sb = new StringBuilder();
        foreach (var row in rows) sb.Append(string.Join(',', row.Select(Escape))).Append("\r\n");
        return [.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(sb.ToString())];
    }
}
