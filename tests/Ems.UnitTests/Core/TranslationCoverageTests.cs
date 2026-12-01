using System.Text.Json;
using System.Text;
using System.Text.RegularExpressions;
using Ems.UnitTests.ModelGen;

namespace Ems.UnitTests.Core;

/// <summary>
/// Đa ngôn ngữ (ADR-0013): mọi câu tiếng Việt của máy chủ cần hiển thị cho người dùng phải có bản tiếng Anh trong <c>Localization/en*.json</c> của
/// project. Quét mã nguồn theo cùng quy ước với công cụ trích: chuỗi trong lời gọi tạo lỗi, đối số đầu của Texts.T/F và LocalizedText.Encode,
/// [PermissionInfo], mọi chuỗi trong các tệp danh mục (cấu hình, loại xuất, mẫu vai trò, chính sách sửa dữ liệu, danh mục bảng/trường).
/// Sửa câu tiếng Việt mà quên bản dịch → test này đỏ.
/// </summary>
public sealed class TranslationCoverageTests
{
    private static readonly Regex Vietnamese = new("[À-ỹĐđ]", RegexOptions.Compiled);
    private static readonly Regex Calls = new(
        @"\b(Error\.(Validation|Conflict|BusinessRule|Forbidden|NotFound|Failure|Unauthorized|PreconditionFailed|PreconditionRequired)|new Error|Invalid|Field|PermissionInfo)\(",
        RegexOptions.Compiled);
    private static readonly Regex TextsCall = new(@"(Texts\.[TF]|LocalizedText\.Encode)\(\s*""((?:[^""\\]|\\.)*)""", RegexOptions.Compiled);
    private static readonly Regex WholeFile = new(@"(SettingCatalog|ExportTitles|RoleTemplateData|CorrectionPolicy|PortalNotifier|ModelCatalog\.g)\.cs$", RegexOptions.Compiled);

    [Fact]
    public void Every_server_message_shown_to_users_has_an_english_translation()
    {
        // Đọc thẳng mọi Localization/en*.json trong src (cả project test không tham chiếu, vd Ems.Api); việc nhúng vào assembly có test riêng.
        var src = Path.Combine(Repo.Root, "src");
        var english = new HashSet<string>(StringComparer.Ordinal);
        foreach (var json in Directory.EnumerateFiles(src, "en*.json", SearchOption.AllDirectories)
                     .Where(f => Path.GetFileName(Path.GetDirectoryName(f)) == "Localization" && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}")))
            foreach (var (key, value) in JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(json)) ?? [])
                if (!string.IsNullOrWhiteSpace(value)) english.Add(key);

        var missing = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var file in Directory.EnumerateFiles(src, "*.cs", SearchOption.AllDirectories))
        {
            if (file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") || file.Contains("Migrations")) continue;
            var text = string.Join('\n', File.ReadLines(file).Where(l => !l.TrimStart().StartsWith("//", StringComparison.Ordinal)));
            foreach (var message in Messages(file, text))
                if (!english.Contains(message)) missing.Add($"{Path.GetFileName(file)}: {message}");
        }

        Assert.True(missing.Count == 0,
            $"{missing.Count} câu chưa có bản tiếng Anh (thêm vào Localization/en.json của project – chạy công cụ trích i18n):\n"
            + string.Join('\n', missing.Take(40)));
    }

    private static IEnumerable<string> Messages(string file, string text)
    {
        if (WholeFile.IsMatch(file))
            foreach (var literal in PlainLiterals(text)) yield return literal;
        foreach (Match m in TextsCall.Matches(text)) yield return Unescape(m.Groups[2].Value);
        foreach (Match m in Calls.Matches(text))
        {
            var open = m.Index + m.Length - 1;
            var close = MatchParen(text, open);
            if (close < 0) continue;
            foreach (var literal in PlainLiterals(text[open..(close + 1)])) yield return literal;
        }
    }

    private static IEnumerable<string> PlainLiterals(string span)
    {
        for (var k = 0; k < span.Length; k++)
        {
            if (span[k] != '"') continue;
            var end = SkipString(span, k);
            var prev = k > 0 ? span[k - 1] : ' ';
            if (prev != '$' && prev != '@')
            {
                var literal = span[(k + 1)..Math.Max(k + 1, end - 1)];
                if (Vietnamese.IsMatch(literal)) yield return Unescape(literal);
            }
            k = end - 1;
        }
    }

    private static int SkipString(string s, int i)
    {
        i++;
        while (i < s.Length)
        {
            if (s[i] == '\\') { i += 2; continue; }
            if (s[i] == '"') return i + 1;
            i++;
        }
        return i;
    }

    private static int MatchParen(string s, int i)
    {
        var depth = 0;
        for (; i < s.Length; i++)
        {
            var c = s[i];
            if (c == '"') { i = SkipString(s, i) - 1; continue; }
            if (c == '(') depth++;
            else if (c == ')' && --depth == 0) return i;
        }
        return -1;
    }

    private static string Unescape(string literal)
    {
        var sb = new StringBuilder(literal.Length);
        for (var i = 0; i < literal.Length; i++)
        {
            if (literal[i] == '\\' && i + 1 < literal.Length)
            {
                var next = literal[++i];
                sb.Append(next switch { 'n' => '\n', 'r' => '\r', 't' => '\t', _ => next });
                continue;
            }
            sb.Append(literal[i]);
        }
        return sb.ToString();
    }
}
