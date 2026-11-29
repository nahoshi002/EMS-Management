using Ems.Modules.HumanResource.Contracts;
using Ems.Modules.Security.Application.Abstractions;
using Ems.Modules.Security.Domain;
using Ems.SharedKernel.Time;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Ems.Modules.Security.Application.Services;

/// <summary>Một quyền hiệu lực của người dùng: nguồn (vai trò, phạm vi gán, chính sách) và phạm vi thực sau khi giới hạn.</summary>
public sealed record ResolvedGrant(string Code, Guid RoleId, string RoleCode, string RoleName, RoleScopeType AssignedScope, Guid? AssignedScopeId,
    string Policy, RoleScopeType ScopeType, Guid? ScopeId);

/// <summary>
/// BR-IAM-01 + FR-IAM-004: quyền hiệu lực khi tài khoản đang hoạt động, vai trò đang hoạt động, User_Role còn hiệu lực [From, To) và vai trò được cấp quyền;
/// phạm vi thực = phạm vi gán (User_Role) thu hẹp theo chính sách của quyền trong vai trò (Role_Permission_Scope_Policy – <see cref="RoleScopePolicies"/>).
/// Dùng chung cho kiểm tra quyền của người gọi và màn hình "quyền hiệu lực" của một người dùng.
/// </summary>
internal sealed class GrantResolver(ISecurityDbContext db, IServiceProvider services, TimeProvider clock)
{
    public async Task<List<ResolvedGrant>> ResolveAsync(Guid userId, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var rows = await (from u in db.Users
                          join ur in db.UserRoles on u.Id equals ur.UserId
                          join r in db.Roles on ur.RoleId equals r.Id
                          join rp in db.RolePermissions on r.Id equals rp.RoleId
                          join p in db.Permissions on rp.PermissionId equals p.Id
                          where u.Id == userId
                                && u.Status == UserStatus.Active
                                && r.Status == RoleStatus.Active
                                && ur.EffectiveFrom <= now
                                && (ur.EffectiveTo == null || ur.EffectiveTo > now)
                          select new { p.Code, RoleId = r.Id, RoleCode = r.Code, RoleName = r.Name, ur.ScopeType, ur.ScopeId, rp.ScopePolicy, u.EmployeeId })
            .AsNoTracking()
            .ToListAsync(cancellationToken);
        if (rows.Count == 0) return [];

        // "Tối đa trong đơn vị" với vai trò gán toàn công ty: cần đơn vị chính của người dùng hôm nay (lấy khi thật sự cần – tránh vòng phụ thuộc HR ↔ IAM).
        Guid? department = null;
        var employeeId = rows[0].EmployeeId;
        if (employeeId is { } employee
            && rows.Any(x => RoleScopePolicies.Normalize(x.ScopePolicy) == RoleScopePolicies.Department && x.ScopeType == RoleScopeType.Company))
            department = (await services.GetRequiredService<IHumanResourceModuleApi>().GetPrimaryPlacementAsync(employee, clock.GetLocalToday(), cancellationToken))
                ?.DepartmentId;

        return rows.Select(x =>
        {
            var policy = RoleScopePolicies.Normalize(x.ScopePolicy);
            var (type, id) = policy switch
            {
                RoleScopePolicies.Self => (RoleScopeType.Self, (Guid?)null),
                RoleScopePolicies.Department when x.ScopeType == RoleScopeType.Company =>
                    department is { } d ? (RoleScopeType.Department, d) : (RoleScopeType.Self, (Guid?)null),
                _ => (x.ScopeType, x.ScopeId),
            };
            return new ResolvedGrant(x.Code, x.RoleId, x.RoleCode, x.RoleName, x.ScopeType, x.ScopeId, policy, type, id);
        }).ToList();
    }
}
