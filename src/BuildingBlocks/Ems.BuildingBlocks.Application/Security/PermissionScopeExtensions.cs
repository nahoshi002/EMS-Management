namespace Ems.BuildingBlocks.Application.Security;

/// <summary>Đọc phạm vi quyền (FR-IAM-004) – dùng chung thay cho các biểu thức viết lặp ở từng phân hệ (gộp 2026-11-29).</summary>
public static class PermissionScopeExtensions
{
    public static bool HasCompany(this IEnumerable<PermissionScope> scopes) => scopes.Any(s => s.ScopeType == ScopeTypes.Company);

    public static bool HasSelf(this IEnumerable<PermissionScope> scopes) => scopes.Any(s => s.ScopeType == ScopeTypes.Self);

    /// <summary>Mã hồ sơ được giao (Assigned_Record).</summary>
    public static IEnumerable<Guid> AssignedIds(this IEnumerable<PermissionScope> scopes) =>
        scopes.Where(s => s.ScopeType == ScopeTypes.AssignedRecord && s.ScopeId is not null).Select(s => s.ScopeId!.Value);

    /// <summary>Mã đơn vị (Department).</summary>
    public static IEnumerable<Guid> DepartmentIds(this IEnumerable<PermissionScope> scopes) =>
        scopes.Where(s => s.ScopeType == ScopeTypes.Department && s.ScopeId is not null).Select(s => s.ScopeId!.Value);
}
