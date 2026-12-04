using Ems.SharedKernel.Results;

namespace Ems.Modules.Security.Domain;

public static class SecurityErrors
{
    /// <summary>FR-IAM-001: một nhân viên có tối đa một tài khoản đang hoạt động.</summary>
    public static readonly Error EmployeeHasActiveUser = Error.Conflict(
        "IAM_EMPLOYEE_HAS_ACTIVE_USER", "Nhân viên đã có một tài khoản đang hoạt động (FR-IAM-001).");

    public static readonly Error DuplicateLoginName = Error.Conflict(
        "IAM_USER_DUPLICATE_LOGIN", "Tên đăng nhập đã tồn tại trong công ty.");

    public static readonly Error ScopeIdRequired = Error.Validation(
        "scopeId", "Phạm vi Department hoặc Assigned_Record cần mã đối tượng phạm vi.");

    public static readonly Error ScopeIdNotAllowed = Error.Validation(
        "scopeId", "Phạm vi Company hoặc Self không dùng mã đối tượng phạm vi.");

    public static readonly Error RoleInactive = Error.BusinessRule(
        "IAM_ROLE_INACTIVE", "Vai trò đã ngừng sử dụng, không thể gán.");

    public static readonly Error DelegationToSelf = Error.Validation("toUserId", "Không thể ủy quyền cho chính mình.");

    public static readonly Error DelegationPeriodInvalid = Error.Validation("effectiveTo", "Ngày kết thúc ủy quyền phải sau ngày bắt đầu.");

    public static Error DelegationScopeInvalid(string scope) => Error.Validation("scopeType",
        Texts.F("Phạm vi ủy quyền '{0}' không hợp lệ: dùng 'All' hoặc loại hồ sơ có quy trình duyệt.", scope));

    public static readonly Error UserRoleAlreadyEnded = Error.Conflict(
        "IAM_USER_ROLE_ALREADY_ENDED", "Phân quyền đã hết hiệu lực.");

    /// <summary>Tách nhiệm vụ (chốt 2026-11-12, BR-IAM-02): không tự cấp quyền cho mình – quản trị khác thực hiện.</summary>
    public static readonly Error SelfGrantForbidden = Error.Forbidden("IAM_SELF_GRANT_FORBIDDEN",
        "Không tự gán vai trò cho chính mình hoặc sửa quyền của vai trò mình đang giữ (tách nhiệm vụ, BR-IAM-02).");
}
