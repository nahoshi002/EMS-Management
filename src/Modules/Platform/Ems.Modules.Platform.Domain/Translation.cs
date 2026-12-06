using System.Text.RegularExpressions;
using Ems.SharedKernel.Domain;

namespace Ems.Modules.Platform.Domain;

/// <summary>
/// [Platform].[Translation] – thư viện ngôn ngữ (2026-11-29, ADR-0013): bản sửa chữ của một ngôn ngữ, thắng bản dịch gốc đi kèm mã nguồn.
/// Khóa: <c>web:&lt;đường dẫn từ điển&gt;</c>, <c>app:&lt;đường dẫn&gt;</c> hoặc <c>server:&lt;câu tiếng Việt gốc&gt;</c>.
/// Màn Thư viện ngôn ngữ (2026-12-06, quyền SYS.Language.Manage) sửa bảng này; bỏ bản sửa = để trống giá trị (không xóa dòng – AGENTS.md quy tắc 10).
/// </summary>
public sealed partial class Translation
{
    public const string WebPrefix = "web:";
    public const string AppPrefix = "app:";
    public const string ServerPrefix = "server:";
    public const int KeyMaxLength = 400;
    public const int ValueMaxLength = 100_000;

    private static readonly Regex DictionaryPath = new(@"^[A-Za-z0-9_$\-]+(\.[A-Za-z0-9_$\-]+)*$", RegexOptions.CultureInvariant);

    public static Translation Create(Guid companyId, string language, string key, string value) => new()
    {
        CompanyId = Guard.Required(companyId, "companyId"),
        Language = Guard.Required(Languages.Match(language) ?? "", "language", 10),
        Key = Guard.Required(key, "key", KeyMaxLength),
        Value = Guard.Required(value, "value", ValueMaxLength),
    };

    /// <summary>Đặt bản sửa; <c>null</c>/trống = bỏ bản sửa, dùng lại bản gốc.</summary>
    public void Set(string? value) => Value = string.IsNullOrEmpty(value) ? null : Guard.Required(value, "value", ValueMaxLength);

    /// <summary>Khóa hợp lệ: tiền tố web:/app: + đường dẫn từ điển (a.b.c), hoặc server: + câu gốc không rỗng.</summary>
    public static bool IsValidKey(string? key)
    {
        if (string.IsNullOrWhiteSpace(key) || key.Length > KeyMaxLength) return false;
        if (key.StartsWith(ServerPrefix, StringComparison.Ordinal)) return key.Length > ServerPrefix.Length;
        foreach (var prefix in new[] { WebPrefix, AppPrefix })
            if (key.StartsWith(prefix, StringComparison.Ordinal)) return DictionaryPath.IsMatch(key[prefix.Length..]);
        return false;
    }
}
