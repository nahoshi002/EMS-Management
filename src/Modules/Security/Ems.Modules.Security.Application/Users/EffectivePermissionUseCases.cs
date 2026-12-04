using Ems.BuildingBlocks.Application.Errors;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Security;
using Ems.Modules.Organization.Contracts;
using Ems.Modules.Security.Application.Abstractions;
using Ems.Modules.Security.Application.Services;
using Ems.Modules.Security.Domain;
using Ems.Modules.Security.Domain.Users;
using Ems.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace Ems.Modules.Security.Application.Users;

/// <summary>
/// Một nguồn cấp quyền: vai trò, phạm vi gán cho người dùng, chính sách giới hạn của quyền trong vai trò và phạm vi thực sau khi giới hạn
/// (<paramref name="ScopeName"/>: tên đơn vị khi phạm vi là Department).
/// </summary>
public sealed record EffectivePermissionSourceDto(string RoleCode, string RoleName, string AssignedScope, Guid? AssignedScopeId, string Policy, string Scope,
    Guid? ScopeId, string? ScopeName);

public sealed record EffectivePermissionDto(string Code, string Module, string Name, string Description, bool Sensitive, bool CompanyWideOnly,
    IReadOnlyList<EffectivePermissionSourceDto> Sources);

/// <summary>Người dùng làm được gì (chốt 2026-11-14): quyền hiệu lực tại thời điểm hiện tại, gom theo mã quyền, kèm vai trò nguồn và phạm vi thực.</summary>
[RequirePermission(SecurityPermissions.UserRole.Read)]
public sealed record GetEffectivePermissionsQuery(Guid UserId) : IQuery<IReadOnlyList<EffectivePermissionDto>>;

internal sealed class EffectivePermissionHandler(ISecurityDbContext db, GrantResolver resolver, PermissionDirectory directory, IOrganizationModuleApi organization)
    : IQueryHandler<GetEffectivePermissionsQuery, IReadOnlyList<EffectivePermissionDto>>
{
    public async Task<Result<IReadOnlyList<EffectivePermissionDto>>> Handle(GetEffectivePermissionsQuery query, CancellationToken cancellationToken)
    {
        if (!await db.Users.AnyAsync(u => u.Id == query.UserId, cancellationToken)) return CommonErrors.NotFound(nameof(User));
        var grants = await resolver.ResolveAsync(query.UserId, cancellationToken);
        var departmentIds = grants.Where(g => g.ScopeType == RoleScopeType.Department && g.ScopeId != null).Select(g => g.ScopeId!.Value)
            .Concat(grants.Where(g => g.AssignedScope == RoleScopeType.Department && g.AssignedScopeId != null).Select(g => g.AssignedScopeId!.Value))
            .Distinct().ToList();
        var departments = departmentIds.Count == 0 ? new Dictionary<Guid, DepartmentInfo>() : await organization.GetDepartmentsAsync(departmentIds, cancellationToken);
        string? Name(RoleScopeType type, Guid? id) =>
            type == RoleScopeType.Department && id is { } d && departments.TryGetValue(d, out var info) ? $"{info.Code} – {info.Name}" : null;

        return grants.GroupBy(g => g.Code).OrderBy(g => g.Key, StringComparer.Ordinal).Select(g =>
        {
            var description = directory.Describe(g.Key);
            return new EffectivePermissionDto(g.Key, PermissionDirectory.ModuleOf(g.Key), description is null ? g.Key : Texts.T(description.Name), description is null ? "" : Texts.T(description.Description),
                description?.Sensitive ?? false, description?.CompanyWideOnly ?? false,
                g.Select(x => new EffectivePermissionSourceDto(x.RoleCode, x.RoleName, x.AssignedScope.ToString(), x.AssignedScopeId, x.Policy, x.ScopeType.ToString(),
                    x.ScopeId, Name(x.ScopeType, x.ScopeId))).Distinct().ToList());
        }).ToList();
    }
}
