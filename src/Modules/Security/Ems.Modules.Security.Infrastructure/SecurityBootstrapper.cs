using Ems.BuildingBlocks.Application.Security;
using Ems.Modules.Security.Application.Credentials;
using Ems.Modules.Security.Domain;
using Ems.Modules.Security.Domain.Permissions;
using Ems.Modules.Security.Domain.Roles;
using Ems.Modules.Security.Domain.Users;
using Ems.Modules.Security.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Ems.Modules.Security.Infrastructure;

/// <summary>
/// Khởi tạo quyền và tài khoản hệ thống cho một công ty (roadmap GĐ 1). Chạy lại nhiều lần không tạo trùng.
/// Chưa có phiên nên bỏ bộ lọc công ty và tự lọc theo <c>companyId</c>.
/// </summary>
public sealed class SecurityBootstrapper(
    SecurityDbContext db, IEnumerable<IPermissionDefinitionProvider> providers, TimeProvider clock, IPasswordHasher hasher)
{
    public const string CompanyScopePolicy = Domain.RoleScopePolicies.Assignment;

    /// <summary>Đồng bộ định nghĩa quyền của mọi phân hệ vào [Security].[Permission].</summary>
    public async Task SyncPermissionsAsync(Guid companyId, CancellationToken cancellationToken)
    {
        var existing = await db.Permissions.IgnoreQueryFilters()
            .Where(p => p.CompanyId == companyId).Select(p => p.Code).ToListAsync(cancellationToken);
        var known = existing.ToHashSet(StringComparer.Ordinal);

        foreach (var definition in providers.SelectMany(p => p.GetDefinitions()).DistinctBy(d => d.Code))
        {
            if (known.Contains(definition.Code)) continue;
            db.Permissions.Add(Permission.Create(companyId, definition.Code, definition.Resource, definition.Action, definition.SensitiveField));
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>
    /// Bảo đảm có vai trò quản trị và tài khoản hệ thống. Chỉ cấp các quyền khớp tiền tố được cấu hình –
    /// BR-IAM-02: quản trị kỹ thuật không tự có quyền lương, định danh hay khiếu nại hạn chế.
    /// </summary>
    public async Task<Guid> EnsureAdministratorAsync(Guid companyId, string loginName, string roleCode, string roleName,
        IReadOnlyCollection<string> permissionPrefixes, string? initialPassword, CancellationToken cancellationToken)
    {
        var role = await db.Roles.IgnoreQueryFilters()
            .FirstOrDefaultAsync(r => r.CompanyId == companyId && r.Code == roleCode, cancellationToken);
        if (role is null)
        {
            role = Role.Create(companyId, roleCode, roleName);
            db.Roles.Add(role);
        }

        var permissions = await db.Permissions.IgnoreQueryFilters()
            .Where(p => p.CompanyId == companyId).ToListAsync(cancellationToken);
        var granted = await db.RolePermissions.IgnoreQueryFilters()
            .Where(rp => rp.CompanyId == companyId && rp.RoleId == role.Id).Select(rp => rp.PermissionId).ToListAsync(cancellationToken);

        foreach (var permission in permissions.Where(p =>
                     permissionPrefixes.Any(prefix => p.Code.StartsWith(prefix, StringComparison.Ordinal)) && !granted.Contains(p.Id)))
        {
            db.RolePermissions.Add(RolePermission.Create(companyId, role.Id, permission.Id, CompanyScopePolicy));
        }

        var user = await db.Users.IgnoreQueryFilters()
            .FirstOrDefaultAsync(u => u.CompanyId == companyId && u.LoginName == loginName, cancellationToken);
        if (user is null)
        {
            user = User.Create(companyId, loginName, UserType.Service, employeeId: null, identitySubject: null);
            db.Users.Add(user);
        }

        var hasRole = await db.UserRoles.IgnoreQueryFilters()
            .AnyAsync(ur => ur.CompanyId == companyId && ur.UserId == user.Id && ur.RoleId == role.Id && ur.EffectiveTo == null, cancellationToken);
        if (!hasRole)
        {
            db.UserRoles.Add(UserRole.Create(companyId, user.Id, role.Id, RoleScopeType.Company, null, clock.GetUtcNow(), null));
        }

        // KT-01: mật khẩu ban đầu (từ biến môi trường) chỉ cấp khi chưa có; buộc đổi ở lần đăng nhập đầu.
        if (!string.IsNullOrEmpty(initialPassword)
            && !await db.UserCredentials.IgnoreQueryFilters().AnyAsync(c => c.CompanyId == companyId && c.UserId == user.Id, cancellationToken))
        {
            if (UserCredential.CheckStrength(initialPassword) is { } weak)
                throw new InvalidOperationException($"Bootstrap:AdminInitialPassword không đạt chính sách mật khẩu: {weak.Message}");
            db.UserCredentials.Add(UserCredential.Issue(companyId, user.Id, hasher.Hash(initialPassword), clock.GetUtcNow()));
        }

        await db.SaveChangesAsync(cancellationToken);
        return user.Id;
    }
}
