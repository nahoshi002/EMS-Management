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
