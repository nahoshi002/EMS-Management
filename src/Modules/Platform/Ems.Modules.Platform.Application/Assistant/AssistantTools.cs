using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Unicode;
using Ems.BuildingBlocks.Application.Dashboard;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.Modules.Platform.Application.Tasks;
using Ems.Modules.Platform.Domain;
using Ems.SharedKernel.Results;
using Microsoft.Extensions.Logging;

namespace Ems.Modules.Platform.Application.Assistant;

// Công cụ CHỈ ĐỌC của trợ lý AI (chốt 2026-12-10). Mỗi công cụ dùng lại đúng đường dữ liệu mà màn hình dùng (truy vấn qua ISender hoặc ô trang tổng quan),
// nên chỉ thấy dữ liệu trong quyền và phạm vi của người hỏi. Không có công cụ ghi; không trả lương, CCCD, tài khoản ngân hàng, dữ liệu sinh trắc.

internal static class AssistantJson
{
    /// <summary>Giữ nguyên chữ tiếng Việt (không \uXXXX) – kết quả đưa cho mô hình, không nhúng vào HTML; ít token hơn.</summary>
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web) { WriteIndented = false, Encoder = JavaScriptEncoder.Create(UnicodeRanges.All) };

    public static string Serialize(object value) => JsonSerializer.Serialize(value, Options);

    public static string? OptionalString(IReadOnlyDictionary<string, JsonElement> input, string name, int maxLength)
    {
        if (!input.TryGetValue(name, out var value) || value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined) return null;
        if (value.ValueKind != JsonValueKind.String) throw new AssistantToolException($"Tham số '{name}' phải là chuỗi.");
        var text = value.GetString()?.Trim();
        if (string.IsNullOrEmpty(text)) return null;
        return text.Length > maxLength ? text[..maxLength] : text;
    }
}

/// <summary>Một đoạn của tài liệu hướng dẫn sử dụng (docs/guides): chương, tiêu đề mục, nội dung.</summary>
public sealed record GuideSection(string Chapter, string Heading, string Text);

/// <summary>Tìm trong tài liệu hướng dẫn sử dụng (cài ở Infrastructure – đọc các tệp .md đi kèm bản build).</summary>
public interface IUserGuideIndex
{
    IReadOnlyList<GuideSection> Search(string query, int take);
}

/// <summary>Tra hướng dẫn sử dụng EMS – trả lời "làm thế nào" dựa trên tài liệu, kèm tên chương để người dùng tự đọc thêm.</summary>
internal sealed class SearchUserGuideTool(IUserGuideIndex guides) : IAssistantTool
{
    public string Name => "search_user_guide";

    public string Description =>
        "Search the EMS user guide (Vietnamese, chapters 00–22: organization, accounts & permissions, HR, attendance, payroll, finance, equipment, inventory, " +
        "purchasing, documents, certificates, training, projects, risks, customers, complaints, email, workflows, mobile app, operations). " +
        "Use it for every 'how do I…', 'where is…', 'what does … mean' question before answering. Query with a few Vietnamese keywords " +
        "(e.g. 'đơn nghỉ phép', 'tạo tài khoản', 'chấm công khuôn mặt'). Returns the best matching sections with their chapter file and heading.";

    public string InputSchemaJson => """
        {"type":"object","properties":{"query":{"type":"string","description":"Vietnamese keywords to search for, 2–8 words."}},"required":["query"],"additionalProperties":false}
        """;

    public Task<string> RunAsync(IReadOnlyDictionary<string, JsonElement> input, CancellationToken cancellationToken)
    {
        var query = AssistantJson.OptionalString(input, "query", 200) ?? throw new AssistantToolException("Thiếu tham số 'query'.");
        var hits = guides.Search(query, 4);
        return Task.FromResult(hits.Count == 0
            ? AssistantJson.Serialize(new { found = 0, note = "No matching section. Try other Vietnamese keywords." })
            : AssistantJson.Serialize(new { found = hits.Count, sections = hits }));
    }
}

/// <summary>
/// Tổng quan của tôi = các ô trang chủ mà người hỏi được xem (mỗi phân hệ tự lọc theo quyền và phạm vi – như trang chủ). Bỏ hẳn ô của phân hệ lương (PAY.*):
/// trợ lý không trả số liệu lương (chốt 2026-12-10).
/// </summary>
internal sealed class MyOverviewTool(IEnumerable<IDashboardContributor> contributors, ILogger<MyOverviewTool> logger) : IAssistantTool
{
    public string Name => "get_my_overview";

    public string Description =>
        "Get the asking user's EMS home-page figures, already filtered by their permissions: things waiting for them (approvals, documents to read, " +
        "expiring certificates, leave, attendance issues, tasks…) and, for managers, their unit's figures. Each item has a key (MODULE.Name), a group, " +
        "a value, a severity (Ok/Info/Warning/Danger) and a web link that opens the matching filtered list. Salary figures are never included.";

    public string InputSchemaJson => """{"type":"object","properties":{},"additionalProperties":false}""";

    public async Task<string> RunAsync(IReadOnlyDictionary<string, JsonElement> input, CancellationToken cancellationToken)
    {
        var items = new List<object>();
        // Tuần tự: các phân hệ dùng DbContext trong cùng scope.
        foreach (var contributor in contributors.Where(c => c.Module != "PAY").OrderBy(c => c.Module, StringComparer.Ordinal))
        {
            try
            {
                foreach (var w in await contributor.GetWidgetsAsync(cancellationToken))
                {
                    if (w.Key.StartsWith("PAY.", StringComparison.Ordinal)) continue;
                    items.Add(new { key = w.Key, group = w.Group, value = w.Value, total = w.Total, unit = w.Unit, severity = w.Severity, link = w.Link });
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "Trợ lý AI: phân hệ {Module} lỗi khi tính tổng quan.", contributor.Module);
            }
        }
        return AssistantJson.Serialize(new { count = items.Count, items });
    }
}

/// <summary>Việc chờ tôi duyệt (kể cả được ủy quyền) – gửi lại truy vấn hàng đợi duyệt của chính người hỏi (cần quyền SYS.WorkflowTask.Decide).</summary>
internal sealed class MyPendingApprovalsTool(ISender sender) : IAssistantTool
{
    public string Name => "list_my_pending_approvals";

    public string Description =>
        "List the approval steps currently waiting for the asking user's decision (assigned to them or delegated to them). Returns the record type, " +
        "the workflow step, when it arrived and whether it came through a delegation. The user decides them in the web page /approvals " +
        "or in the mobile app – you cannot approve anything.";

    public string InputSchemaJson => """{"type":"object","properties":{},"additionalProperties":false}""";

    public async Task<string> RunAsync(IReadOnlyDictionary<string, JsonElement> input, CancellationToken cancellationToken)
    {
        var result = await sender.Send(new ListMyWorkflowTasksQuery(WorkflowTaskStatus.Pending), cancellationToken);
        if (result.IsFailure)
            return AssistantJson.Serialize(new
            {
                allowed = false,
                note = result.Error.Type == ErrorType.Forbidden ? "The user has no approval permission." : result.Error.Message,
            });
        var tasks = result.Value;
        return AssistantJson.Serialize(new
        {
            allowed = true,
            count = tasks.Count,
            link = "/approvals",
            items = tasks.OrderBy(t => t.Task.CreatedAt).Take(30).Select(t => new
            {
                recordType = t.ResourceType,
                step = t.Task.StepCode,
                arrivedAt = t.Task.CreatedAt,
                viaDelegation = t.ViaDelegationId is not null,
            }),
        });
    }
}
