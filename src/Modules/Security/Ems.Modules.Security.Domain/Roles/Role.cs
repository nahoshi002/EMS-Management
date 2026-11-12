using Ems.SharedKernel.Domain;

namespace Ems.Modules.Security.Domain.Roles;

/// <summary>[Security].[Role] – vai trò nghiệp vụ (FR-IAM-003).</summary>
public sealed class Role : CompanyEntity
{
    private static readonly StateMachine<RoleStatus> Transitions = new StateMachine<RoleStatus>("IAM_ROLE")
        .Allow(RoleStatus.Active, RoleStatus.Inactive)
        .Allow(RoleStatus.Inactive, RoleStatus.Active);

    private Role() { }

    public string Code { get; private set; } = null!;
    public string Name { get; private set; } = null!;
    public RoleStatus Status { get; private set; }

    public static Role Create(Guid companyId, string code, string name)
    {
        var role = new Role { CompanyId = Guard.Required(companyId, "companyId"), Status = RoleStatus.Active };
        role.Update(code, name);
        return role;
    }

    public void Update(string code, string name)
    {
        Code = Guard.Required(code, "code", 50);
        Name = Guard.Required(name, "name", 200);
    }

    public void ChangeStatus(RoleStatus status) => Status = Transitions.Move(Status, status);
}

/// <summary>
/// [Security].[Role_Permission] – quyền cấp cho vai trò. Bảng cấu hình không có trạng thái/hiệu lực trong sổ 06,
/// nên gỡ quyền là xóa dòng (ngoại lệ có chủ đích, vẫn ghi Audit_Log trước/sau – FR-IAM-008). Cần chủ nghiệp vụ xác nhận.
/// </summary>
public sealed class RolePermission : CompanyEntity, IHardDeletable
{
    private RolePermission() { }

    public Guid RoleId { get; private set; }
    public Guid PermissionId { get; private set; }

    /// <summary>Role_Permission_Scope_Policy – giá trị chính thức chờ ma trận phân quyền sổ 06.</summary>
    public string ScopePolicy { get; private set; } = null!;

    public static RolePermission Create(Guid companyId, Guid roleId, Guid permissionId, string scopePolicy) => new()
    {
        CompanyId = Guard.Required(companyId, "companyId"),
        RoleId = Guard.Required(roleId, "roleId"),
        PermissionId = Guard.Required(permissionId, "permissionId"),
        ScopePolicy = Guard.Required(scopePolicy, "scopePolicy", 100),
    };

    public void ChangeScopePolicy(string scopePolicy) => ScopePolicy = Guard.Required(scopePolicy, "scopePolicy", 100);
}
