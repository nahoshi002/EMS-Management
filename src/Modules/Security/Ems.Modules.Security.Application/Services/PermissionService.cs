using Ems.BuildingBlocks.Application.Security;
using Ems.Modules.Security.Application.Abstractions;
using Ems.Modules.Security.Domain;
using Microsoft.EntityFrameworkCore;

namespace Ems.Modules.Security.Application.Services;

/// <summary>
/// BR-IAM-01: quyền hợp lệ khi tài khoản đang hoạt động, vai trò đang hoạt động, User_Role còn hiệu lực [From, To)
/// và vai trò được cấp quyền. Chưa cấp thì từ chối. Kết quả được nhớ trong phạm vi một yêu cầu.
/// </summary>
/// <remarks>
/// Lọc hồ sơ theo phạm vi Department/Self/Assigned_Record (FR-IAM-004) do từng use case áp dụng qua
/// <see cref="GetScopesAsync"/> – cần dữ liệu phân công của HR. Ủy quyền (Delegation, FR-IAM-006) chờ chốt NV-02.
/// </remarks>
internal sealed class PermissionService(ISecurityDbContext db, ICurrentUser currentUser, TimeProvider clock) : IPermissionService
{
    private List<Grant>? _grants;

    public async Task<bool> HasPermissionAsync(string permissionCode, CancellationToken cancellationToken = default) =>
        (await LoadAsync(cancellationToken)).Any(g => g.Code == permissionCode);

    public async Task<IReadOnlyList<PermissionScope>> GetScopesAsync(string permissionCode, CancellationToken cancellationToken = default) =>
        (await LoadAsync(cancellationToken))
            .Where(g => g.Code == permissionCode)
            .Select(g => new PermissionScope(g.ScopeType.ToString(), g.ScopeId))
            .Distinct()
            .ToList();

    public async Task<IReadOnlyCollection<string>> GetGrantedCodesAsync(CancellationToken cancellationToken = default) =>
        (await LoadAsync(cancellationToken)).Select(g => g.Code).Distinct().Order().ToList();

    private async Task<List<Grant>> LoadAsync(CancellationToken cancellationToken)
    {
        if (_grants is not null) return _grants;
        if (!currentUser.IsAuthenticated) return _grants = [];

        var now = clock.GetUtcNow();
        var userId = currentUser.UserId;
        _grants = await (from u in db.Users
                         join ur in db.UserRoles on u.Id equals ur.UserId
                         join r in db.Roles on ur.RoleId equals r.Id
                         join rp in db.RolePermissions on r.Id equals rp.RoleId
                         join p in db.Permissions on rp.PermissionId equals p.Id
                         where u.Id == userId
                               && u.Status == UserStatus.Active
                               && r.Status == RoleStatus.Active
                               && ur.EffectiveFrom <= now
                               && (ur.EffectiveTo == null || ur.EffectiveTo > now)
                         select new Grant(p.Code, ur.ScopeType, ur.ScopeId))
            .AsNoTracking()
            .ToListAsync(cancellationToken);
        return _grants;
    }

    private sealed record Grant(string Code, RoleScopeType ScopeType, Guid? ScopeId);
}
