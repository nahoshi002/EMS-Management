using Ems.SharedKernel.Results;

namespace Ems.Modules.HumanResource.Domain;

public static class HumanResourceErrors
{
    /// <summary>BR-HR-01, FR-ORG-006: mỗi nhân viên chỉ có một phân công chính tại một thời điểm.</summary>
    public static readonly Error PrimaryAssignmentOverlap = Error.BusinessRule(
        "HR_PRIMARY_ASSIGNMENT_OVERLAP",
        "Nhân viên đã có phân công chính trong khoảng thời gian này; kiêm nhiệm ghi thành phân công không chính (BR-HR-01).");

    /// <summary>CL02 Employee_Assignment_End(): chỉ rút ngắn, không kéo dài phân công.</summary>
    public static readonly Error AssignmentEndInvalid = Error.BusinessRule(
        "HR_ASSIGNMENT_END_INVALID",
        "Ngày kết thúc phải sau ngày bắt đầu và trước ngày kết thúc hiện tại của phân công.");

    /// <summary>FR-HR-001, API-HR-05.</summary>
    public static readonly Error EmployeeRequiresApproval = Error.Conflict(
        "HR_EMPLOYEE_REQUIRES_APPROVAL", "Hồ sơ nháp chỉ được phát hành sau khi được duyệt (FR-HR-001); hãy trình duyệt.");

    public static readonly Error EmployeeNotDraft = Error.Conflict(
        "HR_EMPLOYEE_NOT_DRAFT", "Hồ sơ không ở trạng thái nháp chờ phát hành.");

    /// <summary>AC01 "Tạo nhân viên và phân công" trước khi duyệt.</summary>
    public static readonly Error EmployeeNoPrimaryAssignment = Error.BusinessRule(
        "HR_EMPLOYEE_NO_PRIMARY_ASSIGNMENT", "Hồ sơ cần có phân công chính còn hoặc sắp có hiệu lực trước khi trình duyệt (AC01).");

    public static readonly Error IdentityNumberRestricted = Error.Forbidden(
        "HR_IDENTITY_NUMBER_RESTRICTED",
        "Bạn không có quyền xem hoặc sửa số định danh cá nhân (FR-IAM-005).");
}
