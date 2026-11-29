using System.Text.Json;
using Ems.SharedKernel.Domain;

namespace Ems.Modules.Risks.Domain;

// Chốt 2026-11-12: sổ 06 chỉ có một trường văn bản cho mỗi nội dung; các phần FR yêu cầu lưu dạng JSON có cấu trúc trong trường nvarchar(max) sẵn có.
// Văn bản cũ không phải JSON được đọc như phần đầu tiên.

internal static class ContentJson
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);

    public static T? TryRead<T>(string? json) where T : class
    {
        if (string.IsNullOrWhiteSpace(json) || json.TrimStart()[0] != '{') return null;
        try
        {
            return JsonSerializer.Deserialize<T>(json, Options);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public static string Text(string? value) => value?.Trim() ?? string.Empty;
}

/// <summary>
/// Tìm trong cột nội dung lưu JSON (Risk_Context, Incident_Description): JSON mã hóa chữ có dấu thành chuỗi thoát Unicode (vd "ã" → "u00E3" có gạch chéo ngược), nên từ khóa phải mã hóa giống
/// hệt mới khớp được bằng LIKE (ô tìm kiếm danh sách – ui-gaps 2026-11-22).
/// </summary>
public static class ContentSearch
{
    public static string Fragment(string term) => JsonSerializer.Serialize(term.Trim(), ContentJson.Options)[1..^1];
}

/// <summary>Risk_Context (FR-RSK-001): bối cảnh, nguyên nhân, hậu quả – đều bắt buộc.</summary>
public sealed record RiskContent(string Context, string Cause, string Consequence)
{
    public static RiskContent Create(string? context, string? cause, string? consequence)
    {
        var content = new RiskContent(ContentJson.Text(context), ContentJson.Text(cause), ContentJson.Text(consequence));
        Guard.Against(content.Context.Length == 0 || content.Cause.Length == 0 || content.Consequence.Length == 0, RiskErrors.ContentRequired);
        return content;
    }

    public string ToJson() => JsonSerializer.Serialize(this, ContentJson.Options);

    public static RiskContent Parse(string? json) => ContentJson.TryRead<RiskContent>(json) ?? new RiskContent(json ?? string.Empty, string.Empty, string.Empty);
}

/// <summary>Incident_Description (FR-RSK-004): sự việc, ảnh hưởng, phản ứng ban đầu – đều bắt buộc.</summary>
public sealed record IncidentContent(string Description, string Impact, string InitialResponse)
{
    public static IncidentContent Create(string? description, string? impact, string? initialResponse)
    {
        var content = new IncidentContent(ContentJson.Text(description), ContentJson.Text(impact), ContentJson.Text(initialResponse));
        Guard.Against(content.Description.Length == 0 || content.Impact.Length == 0 || content.InitialResponse.Length == 0, RiskErrors.IncidentContentRequired);
        return content;
    }

    public string ToJson() => JsonSerializer.Serialize(this, ContentJson.Options);

    public static IncidentContent Parse(string? json) =>
        ContentJson.TryRead<IncidentContent>(json) ?? new IncidentContent(json ?? string.Empty, string.Empty, string.Empty);
}

/// <summary>Incident_Root_Cause (FR-RSK-005): nguyên nhân gốc, kết luận, người ghi phân tích (người xác nhận phải khác người này).</summary>
public sealed record IncidentAnalysis(string RootCause, string Conclusion, Guid AnalystUserId)
{
    public static IncidentAnalysis Create(string? rootCause, string? conclusion, Guid analystUserId)
    {
        var analysis = new IncidentAnalysis(ContentJson.Text(rootCause), ContentJson.Text(conclusion), analystUserId);
        Guard.Against(analysis.RootCause.Length == 0 || analysis.Conclusion.Length == 0, RiskErrors.AnalysisRequired);
        return analysis;
    }

    public string ToJson() => JsonSerializer.Serialize(this, ContentJson.Options);

    public static IncidentAnalysis Parse(string? json) =>
        ContentJson.TryRead<IncidentAnalysis>(json) ?? new IncidentAnalysis(json ?? string.Empty, string.Empty, Guid.Empty);
}
