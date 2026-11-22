using Ems.Modules.Security.Application.Abstractions;
using Ems.Modules.Security.Contracts;
using Ems.Modules.Security.Domain;
using Microsoft.EntityFrameworkCore;

namespace Ems.Modules.Security.Application.Services;

/// <summary>Chạy trước khi có phiên (lúc kiểm tra token) nên bỏ bộ lọc công ty và tự lọc theo công ty trong token.</summary>
internal sealed class SecurityModuleApi(ISecurityDbContext db, TimeProvider clock) : ISecurityModuleApi
{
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
        var status = await db.Users.IgnoreQueryFilters().AsNoTracking()
            .Where(u => u.Id == userId && u.CompanyId == companyId)
            .Select(u => (UserStatus?)u.Status)
            .FirstOrDefaultAsync(cancellationToken);

        if (status is null) return SessionValidationResult.UserNotFound;
        if (status != UserStatus.Active) return SessionValidationResult.UserLocked;

        var revoked = await db.SessionRevocations.IgnoreQueryFilters().AsNoTracking()
            .AnyAsync(r => r.UserId == userId && r.CompanyId == companyId && r.RevokedAt >= issuedAt, cancellationToken);
        return revoked ? SessionValidationResult.SessionRevoked : SessionValidationResult.Valid;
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

    public Task<Guid?> FindActiveUserIdAsync(Guid companyId, string loginName, CancellationToken cancellationToken = default)
    {
        var login = loginName.Trim();
        return db.Users.IgnoreQueryFilters().AsNoTracking()
            .Where(u => u.CompanyId == companyId && u.LoginName == login && u.Status == UserStatus.Active)
            .Select(u => (Guid?)u.Id)
            .FirstOrDefaultAsync(cancellationToken);
    }
}
