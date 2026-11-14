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
internal sealed class PermissionService(GrantResolver resolver, ICurrentUser currentUser) : IPermissionService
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

        _grants = (await resolver.ResolveAsync(currentUser.UserId, cancellationToken)).Select(g => new Grant(g.Code, g.ScopeType, g.ScopeId)).ToList();
        return _grants;
    }

    private sealed record Grant(string Code, RoleScopeType ScopeType, Guid? ScopeId);
}
