using Ems.SharedKernel.Results;

namespace Ems.Modules.Organization.Domain;

public static class OrganizationErrors
{
    /// <summary>BR-ORG-01, FR-ORG-002: chặn quan hệ tự tham chiếu.</summary>
    public static readonly Error DepartmentSelfParent = Error.BusinessRule(
        "ORG_DEPARTMENT_SELF_PARENT", "Phòng ban không thể là cấp trên của chính nó (BR-ORG-01).");

    /// <summary>BR-ORG-01, FR-ORG-002, AC11: không cho phép vòng lặp phòng ban.</summary>
    public static readonly Error DepartmentCycle = Error.BusinessRule(
        "ORG_DEPARTMENT_CYCLE", "Thay đổi tạo vòng lặp trong cây phòng ban (BR-ORG-01).");

    /// <summary>FR-ORG-005: thành lập đơn vị phải được duyệt.</summary>
    public static readonly Error DepartmentRequiresApproval = Error.Conflict(
        "ORG_DEPARTMENT_REQUIRES_APPROVAL", "Phương án thành lập đơn vị chỉ có hiệu lực sau khi được duyệt (FR-ORG-005); hãy trình duyệt.");

    public static readonly Error DepartmentNotDraft = Error.Conflict(
        "ORG_DEPARTMENT_NOT_DRAFT", "Đơn vị không ở trạng thái phương án chờ duyệt.");

    /// <summary>Đơn vị chưa được duyệt thành lập chưa dùng được cho vị trí, phân công, phạm vi quyền.</summary>
    public static readonly Error DepartmentNotEstablished = Error.BusinessRule(
        "ORG_DEPARTMENT_NOT_ESTABLISHED", "Đơn vị chưa được duyệt thành lập (FR-ORG-005).");

    public static readonly Error InvalidTimeZone = Error.Validation("timeZone", "Múi giờ không hợp lệ (vd Asia/Ho_Chi_Minh).");
}
