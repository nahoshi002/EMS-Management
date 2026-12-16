using Ems.BuildingBlocks.Application.Errors;
using Ems.Modules.Security.Application.Abstractions;
using Ems.Modules.Security.Contracts;
using Ems.Modules.Security.Domain;
using Ems.Modules.Security.Domain.Roles;
using Ems.Modules.Security.Domain.Users;
using Ems.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace Ems.Modules.Security.Application.Services;

/// <summary>Chạy trước khi có phiên (lúc kiểm tra token) nên bỏ bộ lọc công ty và tự lọc theo công ty trong token.</summary>
/// <summary>Ngôn ngữ người nhận (ADR-0013) cho phân hệ khác qua BuildingBlocks – không cần tham chiếu Contracts của IAM.</summary>
internal sealed class UserLanguages(ISecurityModuleApi security) : Ems.BuildingBlocks.Application.Localization.IUserLanguages
{
    public Task<IReadOnlyDictionary<Guid, string>> GetAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken = default) =>
        security.GetUserLanguagesAsync(userIds, cancellationToken);
}

internal sealed class SecurityModuleApi(ISecurityDbContext db, TimeProvider clock, GrantResolver grants) : ISecurityModuleApi
{
    public async Task<IReadOnlyList<Guid>> GetActiveUserIdsWithPermissionAsync(string permissionCode, Guid? departmentId,
        CancellationToken cancellationToken = default)
    {
        var now = clock.GetUtcNow();
        // Ứng viên: tài khoản đang hoạt động có vai trò hiệu lực chứa quyền; phạm vi thực giải như kiểm tra quyền (GrantResolver – gồm chính sách giới hạn).
        var candidates = await (from u in db.Users
                                join ur in db.UserRoles on u.Id equals ur.UserId
                                join r in db.Roles on ur.RoleId equals r.Id
                                join rp in db.RolePermissions on r.Id equals rp.RoleId
                                join p in db.Permissions on rp.PermissionId equals p.Id
                                where p.Code == permissionCode && u.Status == UserStatus.Active && r.Status == RoleStatus.Active
                                      && ur.EffectiveFrom <= now && (ur.EffectiveTo == null || ur.EffectiveTo > now)
                                select u.Id).Distinct().ToListAsync(cancellationToken);
        // Thứ tự ưu tiên (LN-C2 – "quản lý tài sản của khoa"): người có quyền theo đúng khoa của nhân viên trước, rồi người có quyền toàn công ty;
        // trong cùng nhóm ưu tiên tài khoản nhân viên (không phải tài khoản dịch vụ), sau đó theo thứ tự ổn định.
        var employeeAccounts = (await db.Users.Where(u => candidates.Contains(u.Id) && u.EmployeeId != null).Select(u => u.Id).ToListAsync(cancellationToken)).ToHashSet();
        var ranked = new List<(Guid UserId, int Rank)>();
        foreach (var userId in candidates.Order())
        {
            var resolved = await grants.ResolveAsync(userId, cancellationToken);
            var department = departmentId is not null && resolved.Any(g => g.Code == permissionCode && g.ScopeType == RoleScopeType.Department && g.ScopeId == departmentId);
            var company = resolved.Any(g => g.Code == permissionCode && g.ScopeType == RoleScopeType.Company);
            if (!department && !company) continue;
            ranked.Add((userId, (department ? 0 : 2) + (employeeAccounts.Contains(userId) ? 0 : 1)));
        }
        return ranked.OrderBy(x => x.Rank).ThenBy(x => x.UserId).Select(x => x.UserId).ToList();
    }

    public async Task<int> LockEmployeeAccountsAsync(Guid employeeId, string reason, CancellationToken cancellationToken = default)
    {
        var users = await db.Users.Where(u => u.EmployeeId == employeeId && u.Status == UserStatus.Active).ToListAsync(cancellationToken);
        foreach (var user in users) db.SessionRevocations.Add(user.Lock(reason, clock.GetUtcNow()));
        if (users.Count > 0) await db.SaveChangesAsync(cancellationToken);
        return users.Count;
    }

    public async Task<SessionValidationResult> ValidateSessionAsync(Guid userId, Guid companyId, DateTimeOffset issuedAt,
        CancellationToken cancellationToken = default)
    {
        // Một truy vấn cho mỗi request (trước đây hai): trạng thái tài khoản + có thu hồi phiên sau thời điểm cấp token.
        var revocations = db.SessionRevocations.IgnoreQueryFilters();
        var row = await db.Users.IgnoreQueryFilters().AsNoTracking()
            .Where(u => u.Id == userId && u.CompanyId == companyId)
            .Select(u => new { u.Status, Revoked = revocations.Any(r => r.UserId == userId && r.CompanyId == companyId && r.RevokedAt >= issuedAt) })
            .FirstOrDefaultAsync(cancellationToken);

        if (row is null) return SessionValidationResult.UserNotFound;
        if (row.Status != UserStatus.Active) return SessionValidationResult.UserLocked;
        return row.Revoked ? SessionValidationResult.SessionRevoked : SessionValidationResult.Valid;
    }

    public Task<Guid?> GetLinkedEmployeeIdAsync(Guid userId, CancellationToken cancellationToken = default) =>
        db.Users.AsNoTracking().Where(u => u.Id == userId).Select(u => u.EmployeeId).FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<Guid>> GetActiveUserIdsAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken = default) =>
        await db.Users.AsNoTracking().Where(u => userIds.Contains(u.Id) && u.Status == UserStatus.Active)
            .Select(u => u.Id).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Guid>> GetActiveUserIdsInRoleAsync(string roleCode, DateTimeOffset at,
        CancellationToken cancellationToken = default) =>
        await (from ur in db.UserRoles
               join r in db.Roles on ur.RoleId equals r.Id
               join u in db.Users on ur.UserId equals u.Id
               where r.Code == roleCode && r.Status == RoleStatus.Active && u.Status == UserStatus.Active
                     && ur.EffectiveFrom <= at && (ur.EffectiveTo == null || ur.EffectiveTo > at)
               select u.Id)
            .Distinct().ToListAsync(cancellationToken);

    public Task<bool> RoleExistsAsync(string roleCode, CancellationToken cancellationToken = default) =>
        db.Roles.AnyAsync(r => r.Code == roleCode && r.Status == RoleStatus.Active, cancellationToken);

    public async Task<IReadOnlyList<UserSummary>> GetUserSummariesAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken = default) =>
        await db.Users.AsNoTracking().Where(u => userIds.Contains(u.Id))
            .Select(u => new UserSummary(u.Id, u.LoginName, u.EmployeeId, u.Status == UserStatus.Active, u.Type.ToString())).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<UserSummary>> SearchActiveInternalUsersAsync(string search, IReadOnlyCollection<Guid> employeeIds, int take,
        CancellationToken cancellationToken = default) =>
        await db.Users.AsNoTracking()
            .Where(u => u.Status == UserStatus.Active && u.Type != UserType.Partner
                && (u.LoginName.Contains(search) || (u.EmployeeId != null && employeeIds.Contains(u.EmployeeId.Value))))
            .OrderBy(u => u.LoginName).Take(take)
            .Select(u => new UserSummary(u.Id, u.LoginName, u.EmployeeId, true, u.Type.ToString())).ToListAsync(cancellationToken);

    public Task<Guid?> FindActiveUserIdByEmployeeAsync(Guid employeeId, CancellationToken cancellationToken = default) =>
        db.Users.AsNoTracking().Where(u => u.EmployeeId == employeeId && u.Status == UserStatus.Active)
            .Select(u => (Guid?)u.Id).FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyDictionary<Guid, Guid>> GetActiveUserIdsByEmployeesAsync(IReadOnlyCollection<Guid> employeeIds,
        CancellationToken cancellationToken = default)
    {
        if (employeeIds.Count == 0) return new Dictionary<Guid, Guid>();
        var ids = employeeIds.Distinct().ToList();
        var rows = await db.Users.AsNoTracking().Where(u => u.EmployeeId != null && ids.Contains(u.EmployeeId.Value) && u.Status == UserStatus.Active)
            .Select(u => new { EmployeeId = u.EmployeeId!.Value, u.Id }).ToListAsync(cancellationToken);
        // FR-IAM-001: tối đa một tài khoản hoạt động mỗi nhân viên – vẫn chọn một nếu dữ liệu cũ lệch.
        return rows.GroupBy(r => r.EmployeeId).ToDictionary(g => g.Key, g => g.First().Id);
    }

    public async Task<IReadOnlyDictionary<Guid, string>> GetUserLanguagesAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken = default)
    {
        if (userIds.Count == 0) return new Dictionary<Guid, string>();
        var ids = userIds.Distinct().ToList();
        return await db.UserPreferences.IgnoreQueryFilters().AsNoTracking().Where(p => ids.Contains(p.UserId))
            .ToDictionaryAsync(p => p.UserId, p => p.Language, cancellationToken);
    }

    public async Task<Guid?> FindEffectiveDelegationAsync(Guid fromUserId, Guid toUserId, string resourceType, DateTimeOffset at,
        CancellationToken cancellationToken = default)
    {
        var candidates = await db.Delegations.AsNoTracking()
            .Where(d => d.FromUserId == fromUserId && d.ToUserId == toUserId && d.Status == DelegationStatus.Active
                        && d.EffectiveFrom <= at && d.EffectiveTo > at)
            .ToListAsync(cancellationToken);
        // Chốt 2026-11-12: ủy quyền chỉ hiệu lực khi cả người ủy quyền và người được ủy quyền đang hoạt động.
        if (candidates.Count == 0
            || await db.Users.CountAsync(u => (u.Id == toUserId || u.Id == fromUserId) && u.Status == UserStatus.Active, cancellationToken) < 2)
            return null;
        return candidates.FirstOrDefault(d => d.Covers(resourceType, at))?.Id;
    }

    public async Task<IReadOnlyList<DelegationGrant>> GetEffectiveDelegationsToAsync(Guid toUserId, DateTimeOffset at,
        CancellationToken cancellationToken = default) =>
        await db.Delegations.AsNoTracking()
            .Where(d => d.ToUserId == toUserId && d.Status == DelegationStatus.Active && d.EffectiveFrom <= at && d.EffectiveTo > at
                        && db.Users.Any(u => u.Id == d.FromUserId && u.Status == UserStatus.Active)) // người ủy quyền bị khóa → ủy quyền dừng
            .Select(d => new DelegationGrant(d.Id, d.FromUserId, d.ScopeType))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlySet<Guid>> GetActiveRoleIdsAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var now = clock.GetUtcNow();
        var ids = await db.UserRoles.AsNoTracking()
            .Where(ur => ur.UserId == userId && ur.EffectiveFrom <= now && (ur.EffectiveTo == null || ur.EffectiveTo > now))
            .Select(ur => ur.RoleId).Distinct().ToListAsync(cancellationToken);
        return ids.ToHashSet();
    }

    public async Task<Result> OverrideUnlockUserAsync(Guid userId, string reason, CancellationToken cancellationToken = default)
    {
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == userId, cancellationToken);
        if (user is null) return CommonErrors.NotFound(nameof(User));
        if (user.Status != UserStatus.Locked) return Error.BusinessRule("OVERRIDE_USER_NOT_LOCKED", "Tài khoản không ở trạng thái khóa.");
        // FR-IAM-001: không mở lại thành tài khoản hoạt động thứ hai của cùng nhân viên.
        if (user.EmployeeId is { } employee &&
            await db.Users.AnyAsync(u => u.EmployeeId == employee && u.Status == UserStatus.Active && u.Id != user.Id, cancellationToken))
            return SecurityErrors.EmployeeHasActiveUser;

        user.Unlock();
        var credential = await db.UserCredentials.FirstOrDefaultAsync(c => c.UserId == user.Id, cancellationToken);
        credential?.ClearLock();
        db.RecordAccess("User", user.Id, "Admin_Override.Edit", new { level = 3, tool = "Unlock", reason });
        await db.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }

    public async Task<Result<Guid>> OverrideGrantRoleAsync(Guid userId, Guid roleId, DateTimeOffset effectiveTo, string reason,
        CancellationToken cancellationToken = default)
    {
        var now = clock.GetUtcNow();
        if (effectiveTo <= now) return Error.Validation("effectiveTo", "Thời hạn vai trò khẩn cấp phải sau thời điểm hiện tại.");
        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId, cancellationToken);
        if (user is null) return CommonErrors.NotFound(nameof(User));
        if (user.Status != UserStatus.Active) return Error.BusinessRule("OVERRIDE_USER_NOT_ACTIVE", "Tài khoản đang khóa – mở khóa trước.");
        var role = await db.Roles.AsNoTracking().FirstOrDefaultAsync(r => r.Id == roleId, cancellationToken);
        if (role is null) return CommonErrors.ReferenceNotFound(nameof(Role), "roleId");
        if (role.Status != RoleStatus.Active) return SecurityErrors.RoleInactive;

        var userRole = UserRole.Create(user.CompanyId, userId, roleId, RoleScopeType.Company, null, now, effectiveTo);
        db.UserRoles.Add(userRole);
        db.RecordAccess("User_Role", userRole.Id, "Admin_Override.Edit",
            new { level = 3, tool = "Emergency_Role", userId, roleId, roleCode = role.Code, effectiveTo, reason });
        await db.SaveChangesAsync(cancellationToken);
        return userRole.Id;
    }

    public Task<Guid?> FindActiveUserIdAsync(Guid companyId, string loginName, CancellationToken cancellationToken = default)
    {
        var login = loginName.Trim();
        return db.Users.IgnoreQueryFilters().AsNoTracking()
            .Where(u => u.CompanyId == companyId && u.LoginName == login && u.Status == UserStatus.Active)
            .Select(u => (Guid?)u.Id)
            .FirstOrDefaultAsync(cancellationToken);
    }
}
