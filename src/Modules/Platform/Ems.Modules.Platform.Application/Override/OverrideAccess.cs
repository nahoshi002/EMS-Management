using Ems.BuildingBlocks.Application.DataCorrection;
using Ems.BuildingBlocks.Application.Security;
using Ems.Modules.Security.Contracts;
using Ems.SharedKernel.Results;

namespace Ems.Modules.Platform.Application.Override;

/// <summary>Mức của công cụ vượt quyền (chốt 2026-11-28): mức trên bao gồm mức dưới.</summary>
public enum OverrideLevel
{
    None = 0,
    Read = 1,
    Workflow = 2,
    Edit = 3,
}

public static class OverrideErrors
{
    public static readonly Error NotAllowed = Error.Forbidden("OVERRIDE_FORBIDDEN",
        "Cần quyền công cụ quản trị vượt quyền đủ mức (phạm vi toàn công ty).");

    public static Error TablePermission(string permission) => Error.Forbidden("OVERRIDE_TABLE_FORBIDDEN",
        $"Bảng này chứa dữ liệu nhạy cảm – cần thêm quyền {permission} của phân hệ.");

    public static Error SelfProtected(string reason) => Error.Forbidden("OVERRIDE_SELF_FORBIDDEN", reason);
}

/// <summary>Mức hiện tại của người dùng; quyền chỉ có tác dụng với phạm vi toàn công ty (CompanyWideOnly).</summary>
internal sealed class OverrideAccess(IPermissionService permissions, ICurrentUser currentUser, ISecurityModuleApi security)
{
    private OverrideLevel? _level;
    private IReadOnlySet<Guid>? _roles;

    public async Task<OverrideLevel> LevelAsync(CancellationToken cancellationToken)
    {
        if (_level is { } cached) return cached;
        var level = OverrideLevel.None;
        foreach (var (code, value) in new[]
                 {
                     (PlatformPermissions.Override.Edit, OverrideLevel.Edit), (PlatformPermissions.Override.Workflow, OverrideLevel.Workflow),
                     (PlatformPermissions.Override.Read, OverrideLevel.Read),
                 })
        {
            var scopes = await permissions.GetScopesAsync(code, cancellationToken);
            if (!scopes.Any(s => s.ScopeType == ScopeTypes.Company)) continue;
            level = value;
            break;
        }
        _level = level;
        return level;
    }

    public async Task<Result> RequireAsync(OverrideLevel needed, CancellationToken cancellationToken) =>
        await LevelAsync(cancellationToken) >= needed ? Result.Success() : OverrideErrors.NotAllowed;

    /// <summary>Quyền phân hệ cho bảng/trường nhạy cảm (lương, hồ sơ hạn chế, số định danh) – không có thì không xem.</summary>
    public Task<bool> HasAsync(string permission, CancellationToken cancellationToken) => permissions.HasPermissionAsync(permission, cancellationToken);

    public Guid Me => currentUser.UserId;

    public async Task<IReadOnlySet<Guid>> MyRolesAsync(CancellationToken cancellationToken) =>
        _roles ??= await security.GetActiveRoleIdsAsync(currentUser.UserId, cancellationToken);

    public async Task<string?> SelfProtectionAsync(CorrectionTable table, CorrectionRecord record, CancellationToken cancellationToken) =>
        CorrectionPolicy.SelfProtection(table.Schema, table.Table, record.Id, record.Values, Me, await MyRolesAsync(cancellationToken));
}
