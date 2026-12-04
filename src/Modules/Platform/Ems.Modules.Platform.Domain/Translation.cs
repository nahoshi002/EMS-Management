using Ems.SharedKernel.Domain;

namespace Ems.Modules.Platform.Domain;

/// <summary>
/// [Platform].[Translation] – thư viện ngôn ngữ (2026-11-29, ADR-0013): bản sửa chữ của một ngôn ngữ, thắng bản dịch gốc đi kèm mã nguồn.
/// Khóa: <c>web:&lt;đường dẫn từ điển&gt;</c>, <c>app:&lt;đường dẫn&gt;</c> hoặc <c>server:&lt;câu tiếng Việt gốc&gt;</c>.
/// Màn hình sửa (quyền riêng) làm sau; hiện chỉ đọc.
/// </summary>
public sealed partial class Translation
{
    public const string WebPrefix = "web:";
    public const string AppPrefix = "app:";
    public const string ServerPrefix = "server:";

    public static Translation Create(Guid companyId, string language, string key, string value) => new()
    {
        CompanyId = Guard.Required(companyId, "companyId"),
        Language = Guard.Required(Languages.Match(language) ?? "", "language", 10),
        Key = Guard.Required(key, "key", 400),
        Value = Guard.Required(value, "value", 100_000),
    };

    public void Set(string value) => Value = Guard.Required(value, "value", 100_000);
}
