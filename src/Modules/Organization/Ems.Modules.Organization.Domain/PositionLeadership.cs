using Ems.SharedKernel.Domain;

namespace Ems.Modules.Organization.Domain;

/// <summary>Vai trò lãnh đạo của chức danh (chốt 2026-11-28).</summary>
public static class PositionLeadershipRoles
{
    /// <summary>Trưởng đơn vị: nhận các bước duyệt theo cấp.</summary>
    public const string Head = "Head";

    /// <summary>Phó đơn vị: chỉ nhận bước duyệt khi trưởng vắng.</summary>
    public const string Deputy = "Deputy";

    public static readonly IReadOnlyList<string> All = [Head, Deputy];
}

/// <summary>
/// [Organization].[Position_Leadership] – chức danh Trưởng / Phó (bảng mở rộng, chốt 2026-11-28): ai giữ chức danh này trong đơn vị là lãnh đạo
/// đơn vị. Một dòng cho mỗi chức danh; bỏ vai trò = để trống (không xóa – BR-DATA-03).
/// </summary>
public sealed partial class PositionLeadership
{
    public static PositionLeadership Create(Guid companyId, Guid positionId, string? role) => new()
    {
        CompanyId = Guard.Required(companyId, "companyId"),
        PositionId = Guard.Required(positionId, "positionId"),
        Role = role,
    };

    public void Change(string? role) => Role = role;
}
