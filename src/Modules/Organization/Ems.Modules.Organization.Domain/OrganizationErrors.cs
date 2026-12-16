using Ems.SharedKernel.Results;

namespace Ems.Modules.Organization.Domain;

public static class OrganizationErrors
{
    /// <summary>BR-ORG-01, FR-ORG-002: chặn quan hệ tự tham chiếu.</summary>
    public static readonly Error DepartmentSelfParent = Error.BusinessRule(
        "ORG_DEPARTMENT_SELF_PARENT", "Đơn vị không thể là cấp trên của chính nó (BR-ORG-01).");

    /// <summary>BR-ORG-01, FR-ORG-002, AC11: không cho phép vòng lặp phòng ban.</summary>
    public static readonly Error DepartmentCycle = Error.BusinessRule(
        "ORG_DEPARTMENT_CYCLE", "Thay đổi tạo vòng lặp trong cây đơn vị (BR-ORG-01).");

    /// <summary>FR-ORG-005: thành lập đơn vị phải được duyệt.</summary>
    public static readonly Error DepartmentRequiresApproval = Error.Conflict(
        "ORG_DEPARTMENT_REQUIRES_APPROVAL", "Phương án thành lập đơn vị chỉ có hiệu lực sau khi được duyệt (FR-ORG-005); hãy trình duyệt.");

    public static readonly Error DepartmentNotDraft = Error.Conflict(
        "ORG_DEPARTMENT_NOT_DRAFT", "Đơn vị không ở trạng thái phương án chờ duyệt.");

    /// <summary>Đơn vị chưa được duyệt thành lập chưa dùng được cho vị trí, phân công, phạm vi quyền.</summary>
    public static readonly Error DepartmentNotEstablished = Error.BusinessRule(
        "ORG_DEPARTMENT_NOT_ESTABLISHED", "Đơn vị chưa được duyệt thành lập (FR-ORG-005).");

    /// <summary>C4 (chốt 2026-12-12, AC11): đổi cấp trên, đổi tên, ngừng đơn vị đang có phải qua phương án thay đổi có duyệt và ngày hiệu lực.</summary>
    public static readonly Error ChangePlanRequired = Error.Conflict("ORG_CHANGE_PLAN_REQUIRED",
        "Đổi cấp trên, đổi tên hoặc ngừng đơn vị đã thành lập phải lập phương án thay đổi cơ cấu có duyệt và ngày hiệu lực (AC11).");

    public static readonly Error ChangePlanNameRequired = Error.Validation("newName", "Phương án đổi tên cần tên mới.");

    public static readonly Error ChangePlanOneChange = Error.Validation("type", "Mỗi phương án chỉ một loại thay đổi: đổi cấp trên, đổi tên hoặc ngừng.");

    public static readonly Error ChangePlanNoChange = Error.Validation("type", "Phương án không làm thay đổi đơn vị (cấp trên hoặc tên mới trùng hiện tại).");

    public static readonly Error ChangePlanDepartmentNotActive = Error.BusinessRule("ORG_CHANGE_PLAN_DEPARTMENT_NOT_ACTIVE",
        "Chỉ lập phương án thay đổi cho đơn vị đang hoạt động; phương án thành lập chưa duyệt thì sửa trực tiếp.");

    public static readonly Error ChangePlanOpenExists = Error.Conflict("ORG_CHANGE_PLAN_OPEN",
        "Đơn vị đang có phương án thay đổi chưa áp dụng: hủy hoặc chờ áp dụng trước khi lập phương án mới.");

    public static readonly Error ChangePlanNotDraft = Error.Conflict("ORG_CHANGE_PLAN_NOT_DRAFT", "Phương án không ở trạng thái nháp.");

    public static readonly Error ChangePlanClosed = Error.Conflict("ORG_CHANGE_PLAN_CLOSED", "Phương án đã áp dụng, không áp dụng được hoặc đã hủy.");

    public static readonly Error ChangePlanEffectiveDatePast = Error.Validation("effectiveDate", "Ngày hiệu lực không được trước hôm nay.");

    /// <summary>C4: ngừng đơn vị còn nhân sự đang được phân công → chặn.</summary>
    public static readonly Error DepartmentHasStaff = Error.BusinessRule("ORG_DEPARTMENT_HAS_STAFF",
        "Đơn vị còn nhân sự đang được phân công: điều chuyển hoặc kết thúc phân công trước khi ngừng đơn vị (C4).");

    public static readonly Error DepartmentParentInactive = Error.BusinessRule("ORG_DEPARTMENT_PARENT_INACTIVE",
        "Đơn vị cấp trên mới không tồn tại hoặc không còn hoạt động.");

    public static readonly Error InvalidTimeZone = Error.Validation("timeZone", "Múi giờ không hợp lệ (vd Asia/Ho_Chi_Minh).");
}
