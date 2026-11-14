using System.Reflection;

namespace Ems.BuildingBlocks.Application.Security;

/// <summary>
/// Tên và mô tả tiếng Việt của một quyền (chốt 2026-11-14), đặt ngay trên hằng mã quyền của phân hệ để người quản trị hiểu quyền làm được gì. Mô tả nêu đúng
/// chức năng mà mã nguồn mở ra cho quyền đó – không thêm quy tắc nghiệp vụ. Test kiến trúc chặn quyền mới thiếu mô tả.
/// </summary>
[AttributeUsage(AttributeTargets.Field)]
public sealed class PermissionInfoAttribute(string name, string description) : Attribute
{
    /// <summary>Tên ngắn, bắt đầu bằng động từ (vd "Xem hồ sơ nhân viên").</summary>
    public string Name { get; } = name;

    /// <summary>Một câu: màn hình / thao tác mở ra và giới hạn đáng chú ý.</summary>
    public string Description { get; } = description;

    /// <summary>Mở dữ liệu nhạy cảm hoặc tác động lớn (lương, định danh, hồ sơ hạn chế, quản trị quyền – FR-IAM-005, BR-IAM-02): giao diện cảnh báo khi cấp.</summary>
    public bool Sensitive { get; init; }

    /// <summary>Chỉ có tác dụng khi phạm vi là toàn công ty (vd công nợ, tổng lương); phạm vi hẹp hơn bị từ chối.</summary>
    public bool CompanyWideOnly { get; init; }
}

/// <summary>Mô tả đã gom của một quyền.</summary>
public sealed record PermissionDescription(string Name, string Description, bool Sensitive, bool CompanyWideOnly);

public static class PermissionCatalog
{
    /// <summary>Mã quyền → mô tả, từ mọi hằng chuỗi có <see cref="PermissionInfoAttribute"/> trong assembly (lớp lồng nhau cũng tính).</summary>
    public static IReadOnlyDictionary<string, PermissionDescription> Describe(Assembly assembly) =>
        assembly.GetTypes()
            .SelectMany(t => t.GetFields(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly))
            .Where(f => f.IsLiteral && f.FieldType == typeof(string))
            .Select(f => (Code: (string)f.GetRawConstantValue()!, Info: f.GetCustomAttribute<PermissionInfoAttribute>()))
            .Where(x => x.Info is not null)
            .GroupBy(x => x.Code, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => new PermissionDescription(g.First().Info!.Name, g.First().Info!.Description, g.First().Info!.Sensitive,
                g.First().Info!.CompanyWideOnly), StringComparer.Ordinal);
}
