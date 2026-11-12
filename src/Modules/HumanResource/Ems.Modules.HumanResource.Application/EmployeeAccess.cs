using System.Linq.Expressions;
using Ems.BuildingBlocks.Application.Security;
using Ems.Modules.HumanResource.Contracts;
using Ems.Modules.HumanResource.Domain;
using Ems.Modules.Security.Contracts;
using Ems.SharedKernel.Time;
using Microsoft.EntityFrameworkCore;

namespace Ems.Modules.HumanResource.Application;

/// <summary>
/// Phạm vi hồ sơ nhân viên theo quyền đã cấp (FR-IAM-004, NFR-SEC-001, BR-IAM-01):
/// <list type="bullet">
/// <item>Company – mọi nhân viên trong công ty.</item>
/// <item>Department – nhân viên có phân công còn hiệu lực hôm nay tại đơn vị đó (chưa gồm đơn vị con – cần chủ nghiệp vụ xác nhận).</item>
/// <item>Self – hồ sơ gắn với tài khoản đang đăng nhập.</item>
/// <item>Assigned_Record – đúng hồ sơ được giao.</item>
/// </list>
/// Hồ sơ ngoài phạm vi trả 404 như không tồn tại; đổi mã trên URL không lộ dữ liệu.
/// </summary>
internal sealed class EmployeeAccess(
    IHumanResourceDbContext db,
    IPermissionService permissions,
    ICurrentUser currentUser,
    ISecurityModuleApi security,
    TimeProvider clock)
{
    /// <summary>Nhân viên được thấy với quyền <paramref name="permissionCode"/>.</summary>
    public async Task<IQueryable<Employee>> VisibleAsync(string permissionCode, CancellationToken cancellationToken)
    {
        var predicate = await PredicateAsync(permissionCode, cancellationToken);
        return predicate is null ? db.Employees : db.Employees.Where(predicate);
    }

    /// <summary>Trong các nhân viên đã cho, những ai người gọi được xem số định danh (quyền + phạm vi của chính quyền đó).</summary>
    public async Task<HashSet<Guid>> IdentityVisibleAsync(IReadOnlyCollection<Guid> employeeIds, CancellationToken cancellationToken)
    {
        if (employeeIds.Count == 0 ||
            !await permissions.HasPermissionAsync(HumanResourcePermissions.Employee.Identity, cancellationToken)) return [];

        var visible = await VisibleAsync(HumanResourcePermissions.Employee.Identity, cancellationToken);
        var ids = await visible.Where(e => employeeIds.Contains(e.Id)).Select(e => e.Id).ToListAsync(cancellationToken);
        return ids.ToHashSet();
    }

    public Task<bool> CanTouchIdentityAsync(CancellationToken cancellationToken) =>
        permissions.HasPermissionAsync(HumanResourcePermissions.Employee.Identity, cancellationToken);

    /// <summary>Bỏ số định danh khỏi DTO mà người gọi không được xem.</summary>
    public async Task<IReadOnlyList<EmployeeDto>> MaskAsync(IReadOnlyList<EmployeeDto> items, CancellationToken cancellationToken)
    {
        var allowed = await IdentityVisibleAsync(items.Where(i => i.IdentityNumber is not null).Select(i => i.Id).ToList(), cancellationToken);
        return items.Select(i => allowed.Contains(i.Id) ? i : i with { IdentityNumber = null }).ToList();
    }

    private async Task<Expression<Func<Employee, bool>>?> PredicateAsync(string permissionCode, CancellationToken cancellationToken)
    {
        var scopes = await permissions.GetScopesAsync(permissionCode, cancellationToken);
        if (scopes.Any(s => s.ScopeType == ScopeTypes.Company)) return null;

        var records = scopes.Where(s => s.ScopeType == ScopeTypes.AssignedRecord && s.ScopeId is not null)
            .Select(s => s.ScopeId!.Value).Distinct().ToList();
        var departments = scopes.Where(s => s.ScopeType == ScopeTypes.Department && s.ScopeId is not null)
            .Select(s => s.ScopeId!.Value).Distinct().ToList();
        var self = scopes.Any(s => s.ScopeType == ScopeTypes.Self)
            ? await security.GetLinkedEmployeeIdAsync(currentUser.UserId, cancellationToken)
            : null;
        var today = clock.GetLocalToday();
        var assignments = db.EmployeeAssignments;

        return e => records.Contains(e.Id)
                    || (self != null && e.Id == self)
                    || assignments.Any(a => a.EmployeeId == e.Id
                                            && departments.Contains(a.DepartmentId)
                                            && a.EffectiveFrom <= today
                                            && (a.EffectiveTo == null || a.EffectiveTo > today));
    }
}
