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
internal sealed class PermissionService(GrantResolver resolver, ICurrentUser currentUser, PermissionCache cache) : IPermissionService
{
    private Grants? _grants;

    public async Task<bool> HasPermissionAsync(string permissionCode, CancellationToken cancellationToken = default) =>
        (await LoadAsync(cancellationToken)).Scopes.ContainsKey(permissionCode);

    public async Task<IReadOnlyList<PermissionScope>> GetScopesAsync(string permissionCode, CancellationToken cancellationToken = default) =>
        (await LoadAsync(cancellationToken)).Scopes.TryGetValue(permissionCode, out var scopes) ? scopes : [];

    public async Task<IReadOnlyCollection<string>> GetGrantedCodesAsync(CancellationToken cancellationToken = default) =>
        (await LoadAsync(cancellationToken)).Codes;

    private async Task<Grants> LoadAsync(CancellationToken cancellationToken)
    {
        if (_grants is not null) return _grants;
        if (!currentUser.IsAuthenticated) return _grants = Grants.Empty;
        // Nhớ trong request và (nếu bật) giữ 60 giây theo người dùng – xem PermissionCache.
        return _grants = await cache.GetOrLoadAsync(currentUser.CompanyId, currentUser.UserId, async () =>
            Grants.From(await resolver.ResolveAsync(currentUser.UserId, cancellationToken)));
    }

    /// <summary>Quyền đã giải, tra theo mã quyền (bất biến – dùng chung giữa các request khi lấy từ bộ nhớ tạm).</summary>
    private sealed record Grants(IReadOnlyDictionary<string, IReadOnlyList<PermissionScope>> Scopes, IReadOnlyCollection<string> Codes)
    {
        public static readonly Grants Empty = new(new Dictionary<string, IReadOnlyList<PermissionScope>>(), []);

        public static Grants From(IEnumerable<ResolvedGrant> resolved)
        {
            var scopes = resolved.GroupBy(g => g.Code, StringComparer.Ordinal).ToDictionary(g => g.Key,
                g => (IReadOnlyList<PermissionScope>)g.Select(x => new PermissionScope(x.ScopeType.ToString(), x.ScopeId)).Distinct().ToList(),
                StringComparer.Ordinal);
            return new Grants(scopes, scopes.Keys.Order(StringComparer.Ordinal).ToList());
        }
    }
}
