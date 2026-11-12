using System.Linq.Expressions;
using Ems.BuildingBlocks.Application.Security;
using Ems.Modules.Asset.Domain;
using Ems.Modules.Security.Contracts;
using Microsoft.EntityFrameworkCore;

namespace Ems.Modules.Asset.Application;

/// <summary>
/// Phạm vi thiết bị theo quyền đã cấp (FR-IAM-004, NFR-SEC-001, ma trận sổ 06 "Được giao" / "Đơn vị được giao"):
/// <list type="bullet">
/// <item>Company – mọi thiết bị trong công ty.</item>
/// <item>Department – thiết bị đang được bàn giao (đã nhận) cho đơn vị đó tại thời điểm hiện tại.</item>
/// <item>Self – thiết bị đang được bàn giao cho nhân viên gắn với tài khoản.</item>
/// <item>Assigned_Record – đúng thiết bị được giao (Scope_ID = Equipment_ID).</item>
/// </list>
/// EQA "Nhóm thiết bị được giao": IAM chưa có loại phạm vi theo nhóm thiết bị – cấp Assigned_Record từng thiết bị (cần chủ nghiệp vụ chốt).
/// Giấy, yêu cầu theo thiết bị, lịch, bảo trì theo phạm vi của thiết bị. Ngoài phạm vi trả 404.
/// </summary>
internal sealed class AssetAccess(
    IAssetDbContext db,
    IPermissionService permissions,
    ICurrentUser currentUser,
    ISecurityModuleApi security,
    TimeProvider clock)
{
    public async Task<IQueryable<Equipment>> VisibleAsync(string permissionCode, CancellationToken cancellationToken)
    {
        var predicate = await PredicateAsync(permissionCode, cancellationToken);
        return predicate is null ? db.Equipment : db.Equipment.Where(predicate);
    }

    public async Task<Equipment?> FindAsync(string permissionCode, Guid equipmentId, CancellationToken cancellationToken) =>
        await (await VisibleAsync(permissionCode, cancellationToken)).FirstOrDefaultAsync(e => e.Id == equipmentId, cancellationToken);

    public async Task<bool> CanSeeAsync(string permissionCode, Guid equipmentId, CancellationToken cancellationToken) =>
        await (await VisibleAsync(permissionCode, cancellationToken)).AnyAsync(e => e.Id == equipmentId, cancellationToken);

    /// <summary>Giấy của thiết bị trong phạm vi quyền.</summary>
    public async Task<IQueryable<EquipmentCertificate>> VisibleCertificatesAsync(string permissionCode, CancellationToken cancellationToken)
    {
        var equipment = (await VisibleAsync(permissionCode, cancellationToken)).Select(e => e.Id);
        return db.EquipmentCertificates.Where(c => equipment.Contains(c.EquipmentId));
    }

    public async Task<EquipmentCertificate?> FindCertificateAsync(string permissionCode, Guid certificateId, CancellationToken cancellationToken) =>
        await (await VisibleCertificatesAsync(permissionCode, cancellationToken)).FirstOrDefaultAsync(c => c.Id == certificateId, cancellationToken);

    private async Task<Expression<Func<Equipment, bool>>?> PredicateAsync(string permissionCode, CancellationToken cancellationToken)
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
        var now = clock.GetUtcNow();
        var assignments = db.EquipmentAssignments.Where(a => a.Status == EquipmentAssignmentStatus.Active
                                                             && a.StartAt <= now && (a.EndAt == null || a.EndAt > now));

        return e => records.Contains(e.Id)
                    || assignments.Any(a => a.EquipmentId == e.Id
                                            && (departments.Contains(a.DepartmentId) || (self != null && a.EmployeeId == self)));
    }
}
