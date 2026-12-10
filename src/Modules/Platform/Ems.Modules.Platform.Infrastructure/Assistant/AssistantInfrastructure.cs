using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Security;
using Ems.BuildingBlocks.Web.Http;
using Ems.BuildingBlocks.Web.Modules;
using Ems.Modules.Platform.Application.Assistant;
using Ems.Modules.Platform.Infrastructure.Persistence;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Ems.Modules.Platform.Infrastructure.Assistant;

public sealed record AskAssistantRequest(IReadOnlyList<AssistantMessageDto> Messages);

/// <summary>Trợ lý AI (2026-12-10): mọi tài khoản nhân viên; bật/tắt và hạn mức ở Cấu hình hệ thống → Trợ lý AI.</summary>
internal static class AssistantEndpoints
{
    public static void Map(IEndpointRouteBuilder api)
    {
        var g = api.MapResource("Assistant", "SYS");

        g.MapGet("/Status", async (ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new GetAssistantStatusQuery(), ct)).ToOk(http))

            .Produces<AssistantStatusDto>()
            .WithSummary("Trạng thái trợ lý AI của người gọi: bật hay tắt, số câu đã hỏi hôm nay / hạn mức");

        g.MapPost("/Chat", async (AskAssistantRequest body, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new AskAssistantCommand(body.Messages ?? []), ct)).ToOk(http))

            .Produces<AssistantAnswerDto>()
            .WithSummary("Hỏi trợ lý AI (chỉ đọc, chạy bằng quyền của người hỏi). Gửi cả cuộc trò chuyện; máy chủ không lưu nội dung");
    }
}

/// <summary>Đếm câu hỏi trong ngày từ Audit_Log (chỉ mục Company + Resource_Type + Resource_ID).</summary>
internal sealed class AuditAssistantUsageCounter(PlatformDbContext db, ICurrentUser currentUser) : IAssistantUsageCounter
{
    public Task<int> CountSinceAsync(Guid userId, DateTimeOffset sinceUtc, CancellationToken cancellationToken)
    {
        var company = currentUser.CompanyId;
        Guid? resource = userId;
        return db.AuditLogs.AsNoTracking().CountAsync(a => a.CompanyId == company && a.ResourceType == AssistantSettings.AuditResource
            && a.ResourceId == resource && a.Action == AssistantSettings.AuditAsk && a.OccurredAt >= sinceUtc, cancellationToken);
    }
}

/// <summary>
/// Chỉ mục tài liệu hướng dẫn (docs/guides/*.md – chép vào thư mục "guides" của bản build): tách theo tiêu đề ##/###, tìm theo từ khóa không dấu.
/// Không dùng dịch vụ tìm kiếm ngoài; tài liệu ~0,5 MB nạp một lần vào bộ nhớ.
/// </summary>
internal sealed partial class FileUserGuideIndex : IUserGuideIndex
{
    private const int MaxSectionChars = 2500;
    private readonly Lazy<IReadOnlyList<Entry>> _entries;

    public FileUserGuideIndex(ILogger<FileUserGuideIndex> logger) : this(Path.Combine(AppContext.BaseDirectory, "guides"), logger) { }

    internal FileUserGuideIndex(string directory, ILogger<FileUserGuideIndex>? logger = null) =>
        _entries = new Lazy<IReadOnlyList<Entry>>(() => Load(directory, logger));

    public IReadOnlyList<GuideSection> Search(string query, int take)
    {
        var terms = Tokens(query).Distinct().ToList();
        if (terms.Count == 0) return [];
        var phrase = Normalize(query).Trim();
        return _entries.Value
            .Select(e => (e, Score: Score(e, terms, phrase)))
            .Where(x => x.Score > 0)
            .OrderByDescending(x => x.Score)
            .Take(Math.Clamp(take, 1, 8))
            .Select(x => x.e.Section)
            .ToList();
    }

    private static double Score(Entry entry, IReadOnlyList<string> terms, string phrase)
    {
        double score = 0;
        var matched = 0;
        foreach (var term in terms)
        {
            var inHeading = entry.HeadingTokens.Contains(term);
            entry.BodyCounts.TryGetValue(term, out var count);
            if (!inHeading && count == 0) continue;
            matched++;
            score += (inHeading ? 3 : 0) + Math.Min(count, 5) * 0.5;
        }
        if (matched == 0) return 0;
        // Ưu tiên mục chứa đủ các từ và chứa nguyên cụm tìm kiếm.
        score *= (double)matched / terms.Count;
        if (phrase.Length >= 6 && entry.NormalizedText.Contains(phrase, StringComparison.Ordinal)) score += 4;
        return score;
    }

    private static List<Entry> Load(string directory, ILogger? logger)
    {
        var entries = new List<Entry>();
        if (!Directory.Exists(directory))
        {
            logger?.LogWarning("Trợ lý AI: không thấy thư mục hướng dẫn {Directory}.", directory);
            return entries;
        }
        foreach (var file in Directory.GetFiles(directory, "*.md").Order(StringComparer.Ordinal))
        {
            var chapter = Path.GetFileNameWithoutExtension(file);
            var lines = File.ReadAllLines(file);
            var title = lines.FirstOrDefault(l => l.StartsWith("# ", StringComparison.Ordinal))?[2..].Trim() ?? chapter;
            string heading = title;
            var body = new StringBuilder();
            void Flush()
            {
                var text = Clean(body.ToString());
                if (text.Length >= 40)
                {
                    var display = text.Length > MaxSectionChars ? text[..MaxSectionChars] + " …" : text;
                    entries.Add(new Entry(new GuideSection($"{chapter} – {title}", heading, display), Tokens(heading).ToHashSet(),
                        Tokens(text).GroupBy(t => t).ToDictionary(g => g.Key, g => g.Count()), Normalize(heading + " " + text)));
                }
                body.Clear();
            }
            foreach (var line in lines)
            {
                if (line.StartsWith("## ", StringComparison.Ordinal) || line.StartsWith("### ", StringComparison.Ordinal))
                {
                    Flush();
                    heading = line.TrimStart('#').Trim();
                    continue;
                }
                if (line.StartsWith("# ", StringComparison.Ordinal)) continue;
                body.AppendLine(line);
            }
            Flush();
        }
        logger?.LogInformation("Trợ lý AI: nạp {Count} mục hướng dẫn.", entries.Count);
        return entries;
    }

    /// <summary>Bỏ ảnh, chú thích HTML, dòng trống thừa (ảnh không giúp mô hình trả lời).</summary>
    private static string Clean(string markdown)
    {
        var text = ImagePattern().Replace(markdown, "");
        text = CommentPattern().Replace(text, "");
        text = BlankLines().Replace(text, "\n\n");
        return text.Trim();
    }

    internal static IEnumerable<string> Tokens(string text) =>
        WordPattern().Matches(Normalize(text)).Select(m => m.Value).Where(t => t.Length >= 2 && !StopWords.Contains(t));

    /// <summary>Chữ thường, bỏ dấu tiếng Việt (đ → d) để "cham cong" khớp "chấm công".</summary>
    internal static string Normalize(string text)
    {
        var decomposed = text.ToLowerInvariant().Replace('đ', 'd').Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(decomposed.Length);
        foreach (var c in decomposed)
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) sb.Append(c);
        return sb.ToString().Normalize(NormalizationForm.FormC);
    }

    private static readonly HashSet<string> StopWords = new(StringComparer.Ordinal)
    {
        "va", "la", "cua", "cho", "cac", "nhung", "mot", "duoc", "khi", "thi", "de", "trong", "tren", "voi", "co", "khong", "nay", "do", "o", "tai",
        "the", "nao", "lam", "sao", "toi", "ban", "minh", "gi", "how", "do", "to", "the", "a", "an", "of", "in", "is", "what", "where",
    };

    [GeneratedRegex(@"!\[[^\]]*\]\([^)]*\)")]
    private static partial Regex ImagePattern();

    [GeneratedRegex(@"<!--.*?-->", RegexOptions.Singleline)]
    private static partial Regex CommentPattern();

    [GeneratedRegex(@"\n{3,}")]
    private static partial Regex BlankLines();

    [GeneratedRegex(@"[a-z0-9]+")]
    private static partial Regex WordPattern();

    private sealed record Entry(GuideSection Section, HashSet<string> HeadingTokens, Dictionary<string, int> BodyCounts, string NormalizedText);
}
