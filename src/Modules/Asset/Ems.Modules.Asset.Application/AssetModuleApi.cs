using Ems.Modules.Asset.Contracts;
using Ems.Modules.Asset.Domain;
using Microsoft.EntityFrameworkCore;

namespace Ems.Modules.Asset.Application;

/// <summary>Cổng AST cho HR (FR-HR-007, SQ02 "Yêu cầu thu hồi"): thiết bị nhân viên còn giữ, trong công ty hiện hành.</summary>
internal sealed class AssetModuleApi(IAssetDbContext db) : IAssetModuleApi
{
    public async Task<IReadOnlyList<HeldEquipmentInfo>> GetHeldEquipmentAsync(Guid employeeId, CancellationToken cancellationToken = default) =>
        await (from a in db.EquipmentAssignments.AsNoTracking()
               join e in db.Equipment.AsNoTracking() on a.EquipmentId equals e.Id
               where a.EmployeeId == employeeId
                     && (a.Status == EquipmentAssignmentStatus.Active || a.Status == EquipmentAssignmentStatus.Pending_Acceptance)
               orderby a.StartAt
               select new HeldEquipmentInfo(a.Id, e.Id, e.Code, e.Name, a.StartAt, a.Status.ToString())).ToListAsync(cancellationToken);

    public async Task<IReadOnlySet<Guid>> GetActiveEquipmentTypeIdsAsync(IReadOnlyCollection<Guid> equipmentTypeIds,
        CancellationToken cancellationToken = default)
    {
        var ids = equipmentTypeIds.Distinct().ToList();
        return (await db.EquipmentTypes.AsNoTracking().Where(t => ids.Contains(t.Id) && t.PolicyStatus == EquipmentTypePolicyStatus.Active)
            .Select(t => t.Id).ToListAsync(cancellationToken)).ToHashSet();
    }
}
