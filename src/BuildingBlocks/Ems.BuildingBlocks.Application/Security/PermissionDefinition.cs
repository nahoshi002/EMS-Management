namespace Ems.BuildingBlocks.Application.Security;

/// <summary>
/// Định nghĩa quyền của một phân hệ. Mã dạng <c>{MODULE}.{Resource}.{Action}</c>, vd <c>ORG.Department.Read</c>;
/// được đồng bộ vào bảng <c>[Security].[Permission]</c> của từng công ty.
/// </summary>
public sealed record PermissionDefinition(string Code, string Resource, string Action, string? SensitiveField = null)
{
    public static PermissionDefinition FromCode(string code, string? sensitiveField = null)
    {
        var parts = code.Split('.');
        if (parts.Length != 3) throw new ArgumentException($"Mã quyền '{code}' phải có dạng MODULE.Resource.Action.", nameof(code));
        return new PermissionDefinition(code, parts[1], parts[2], sensitiveField);
    }
}

/// <summary>Mỗi phân hệ khai báo danh sách quyền của mình.</summary>
public interface IPermissionDefinitionProvider
{
    IEnumerable<PermissionDefinition> GetDefinitions();
}

/// <summary>
/// Provider quyền đọc mọi hằng số chuỗi công khai của một lớp quyền tĩnh (vd <c>CasePermissions</c>) – dùng chung cho các phân hệ có lớp quyền phẳng
/// (gộp 2026-11-29; lớp tĩnh không làm tham số kiểu được nên truyền <see cref="Type"/>).
/// </summary>
public abstract class ConstantsPermissionProvider(Type constants) : IPermissionDefinitionProvider
{
    public IEnumerable<PermissionDefinition> GetDefinitions() =>
        constants.GetFields().Select(f => PermissionDefinition.FromCode((string)f.GetValue(null)!));
}
