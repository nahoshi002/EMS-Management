namespace Ems.Modules.Security.Domain;

/// <summary>User_Type – FR-IAM-001: tài khoản nhân viên, đối tác hoặc dịch vụ.</summary>
public enum UserType
{
    Employee,
    Partner,
    Service,
}

/// <summary>
/// User_Status. TẠM THỜI: sổ 06 chưa liệt kê giá trị; dùng Active/Locked theo FR-IAM-007 ("Khóa tài khoản").
/// </summary>
public enum UserStatus
{
    Active,
    Locked,
}

/// <summary>Role_Status. TẠM THỜI: chờ danh sách chính thức từ sổ 06.</summary>
public enum RoleStatus
{
    Active,
    Inactive,
}

/// <summary>Delegation_Status. TẠM THỜI: sổ 06 chưa liệt kê; hết hạn tính theo thời gian, thu hồi sớm → Revoked.</summary>
public enum DelegationStatus
{
    Active,
    Revoked,
}

/// <summary>User_Role_Scope_Type – FR-IAM-004: công ty, đơn vị, bản thân hoặc hồ sơ được giao.</summary>
public enum RoleScopeType
{
    Company,
    Department,
    Self,
    Assigned_Record,
}

/// <summary>
/// Role_Permission_Scope_Policy – chính sách GIỚI HẠN phạm vi của một quyền trong vai trò (chốt 2026-11-14). Phạm vi thực = hẹp hơn giữa phạm vi gán vai trò cho
/// người dùng (User_Role) và chính sách: Assignment = theo phân công (không giới hạn); Department = tối đa trong đơn vị (gán toàn công ty → đơn vị chính của
/// người dùng hôm nay); Self = chỉ bản thân. "Company" và "Assigned_Record" là giá trị cũ, nghĩa như Assignment.
/// </summary>
public static class RoleScopePolicies
{
    public const string Assignment = "Assignment";
    public const string Department = "Department";
    public const string Self = "Self";
    public const string LegacyCompany = "Company";

    /// <summary>Giá trị cũ màn hình trước gợi ý (tên loại phạm vi gán) – trước đây không có tác dụng, nay hiểu như Assignment để không đổi quyền hiện có.</summary>
    public const string LegacyAssignedRecord = "Assigned_Record";

    public static readonly IReadOnlyList<string> Accepted = [Assignment, Department, Self, LegacyCompany, LegacyAssignedRecord];

    public static string Normalize(string? policy) => policy switch
    {
        Department => Department,
        Self => Self,
        _ => Assignment,
    };
}
