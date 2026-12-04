using Ems.BuildingBlocks.Application.Security;
using Ems.Modules.Security.Contracts;

namespace Ems.Modules.Security.Application.Services;

/// <summary>
/// Danh mục quyền đã khai báo trong mã nguồn của mọi phân hệ, kèm tên/mô tả tiếng Việt lấy từ <see cref="PermissionInfoAttribute"/> trên hằng mã quyền
/// (chốt 2026-11-14). Dùng để làm giàu danh sách quyền trong cơ sở dữ liệu và đánh dấu quyền không còn khai báo.
/// </summary>
public sealed class PermissionDirectory
{
    private readonly IReadOnlyDictionary<string, (PermissionDefinition Definition, PermissionDescription? Description)> _byCode;

    public PermissionDirectory(IEnumerable<IPermissionDefinitionProvider> providers)
    {
        var map = new Dictionary<string, (PermissionDefinition, PermissionDescription?)>(StringComparer.Ordinal);
        foreach (var provider in providers)
        {
            var descriptions = PermissionCatalog.Describe(provider.GetType().Assembly);
            foreach (var definition in provider.GetDefinitions())
                map[definition.Code] = (definition, descriptions.GetValueOrDefault(definition.Code));
        }
        _byCode = map;
    }

    public IReadOnlyCollection<string> Codes => _byCode.Keys.ToList();

    public PermissionDescription? Describe(string code) => _byCode.TryGetValue(code, out var entry) ? entry.Description : null;

    public static string ModuleOf(string code) => code.Split('.')[0];

    /// <summary>Gắn phân hệ, tên, mô tả, cờ; mã không còn khai báo → <c>Obsolete</c>, tên = mã.</summary>
    public PermissionDto Enrich(PermissionDto permission)
    {
        if (!_byCode.TryGetValue(permission.Code, out var entry))
            return permission with { Module = ModuleOf(permission.Code), Name = permission.Code, Obsolete = true };
        var d = entry.Description;
        return permission with
        {
            Module = ModuleOf(permission.Code),
            Name = d is null ? permission.Code : Texts.T(d.Name), // đa ngôn ngữ (ADR-0013): tên/mô tả quyền theo ngôn ngữ người xem
            Description = d is null ? "" : Texts.T(d.Description),
            Sensitive = (d?.Sensitive ?? false) || entry.Definition.SensitiveField is not null,
            CompanyWideOnly = d?.CompanyWideOnly ?? false,
        };
    }
}
