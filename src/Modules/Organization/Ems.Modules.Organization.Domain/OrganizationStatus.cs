using Ems.SharedKernel.Domain;

namespace Ems.Modules.Organization.Domain;

/// <summary>
/// Trạng thái Company/Branch/Department/Position.
/// TẠM THỜI: sổ 06 chưa liệt kê giá trị; chỉ dùng "đang hoạt động / ngừng hoạt động" theo FR-ORG-001
/// ("đơn vị ngừng hoạt động vẫn xuất hiện trong hồ sơ lịch sử"). Cập nhật khi có status-values.json.
/// </summary>
public enum OrganizationStatus
{
    Active,
    Inactive,

    /// <summary>
    /// Chỉ Department: phương án thành lập chờ duyệt (FR-ORG-005, AC11 – đã chốt 2026-11-11). Chưa dùng được cho vị trí,
    /// phân công hay phạm vi quyền; duyệt qua SYS Workflow mới chuyển Active.
    /// </summary>
    Draft,
}

internal static class OrganizationStatusRules
{
    public static StateMachine<OrganizationStatus> For(string errorPrefix) =>
        new StateMachine<OrganizationStatus>(errorPrefix)
            .Allow(OrganizationStatus.Active, OrganizationStatus.Inactive)
            .Allow(OrganizationStatus.Inactive, OrganizationStatus.Active);
}
