using Ems.SharedKernel.Domain;

namespace Ems.Modules.Security.Domain.Permissions;

/// <summary>
/// [Security].[Permission] – tài nguyên và hành động. Do hệ thống đồng bộ từ định nghĩa quyền của các phân hệ,
/// không có API tạo/sửa.
/// </summary>
public sealed class Permission : CompanyEntity
{
    private Permission() { }

    public string Code { get; private set; } = null!;
    public string Resource { get; private set; } = null!;
    public string Action { get; private set; } = null!;

    /// <summary>Trường nhạy cảm được quyền này mở (FR-IAM-005: lương, định danh, khiếu nại hạn chế).</summary>
    public string? SensitiveField { get; private set; }

    public static Permission Create(Guid companyId, string code, string resource, string action, string? sensitiveField) => new()
    {
        CompanyId = Guard.Required(companyId, "companyId"),
        Code = Guard.Required(code, "code", 100),
        Resource = Guard.Required(resource, "resource", 100),
        Action = Guard.Required(action, "action", 50),
        SensitiveField = Guard.Optional(sensitiveField, "sensitiveField", 100),
    };
}
