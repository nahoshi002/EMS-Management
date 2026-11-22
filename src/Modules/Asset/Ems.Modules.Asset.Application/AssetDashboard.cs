using Ems.BuildingBlocks.Application.Dashboard;
using Ems.BuildingBlocks.Application.Security;
using Ems.Modules.Asset.Domain;
using Ems.SharedKernel.Time;
using Microsoft.EntityFrameworkCore;

namespace Ems.Modules.Asset.Application;

/// <summary>
/// Trang tổng quan – AST/EQC trong phạm vi thiết bị được xem: tình trạng kỹ thuật thiết bị đang dùng, yêu cầu bảo trì đang mở (quá hạn = nguy cấp), kiểm định /
/// hiệu chuẩn hết hạn và sắp hết hạn 30 ngày (theo giấy hiệu lực xa nhất của mỗi thiết bị × loại, giấy chưa bị từ chối/không chấp nhận).
/// </summary>
internal sealed class AssetDashboard(IAssetDbContext db, IPermissionService permissions, AssetAccess access, TimeProvider clock) : IDashboardContributor
{
    public string Module => "AST";

    public async Task<IReadOnlyList<DashboardWidgetDto>> GetWidgetsAsync(CancellationToken cancellationToken)
    {
        var widgets = new List<DashboardWidgetDto>();
        var today = clock.GetLocalToday();
        if (await permissions.HasPermissionAsync(AssetPermissions.Equipment.Read, cancellationToken))
        {
            var visible = (await access.VisibleAsync(AssetPermissions.Equipment.Read, cancellationToken)).AsNoTracking()
                .Where(e => e.LifecycleStatus == EquipmentLifecycleStatus.Active);
            var byStatus = await visible.GroupBy(e => e.TechnicalStatus).Select(g => new { g.Key, Count = g.Count() }).ToListAsync(cancellationToken);
            var notOk = byStatus.Where(x => x.Key != EquipmentTechnicalStatus.Operational).Sum(x => x.Count);
            widgets.Add(new("AST.Equipment_Not_Operational", "Equipment", notOk, DashboardSeverity.When(notOk), "/ast/equipment?Not_Operational=true", byStatus.Sum(x => x.Count),
                byStatus.OrderBy(x => x.Key).Select(x => new DashboardPointDto(x.Key.ToString(), x.Count)).ToList()));

            var ids = visible.Select(e => e.Id);
            var open = await db.MaintenanceRequests.AsNoTracking()
                .Where(m => (m.Status == MaintenanceRequestStatus.Open || m.Status == MaintenanceRequestStatus.In_Progress) && ids.Contains(m.EquipmentId))
                .Select(m => m.DueDate).ToListAsync(cancellationToken);
            var overdue = open.Count(d => d < today);
            widgets.Add(new("AST.Maintenance_Open", "Equipment", open.Count,
                overdue > 0 ? DashboardSeverity.Danger : DashboardSeverity.When(open.Count, DashboardSeverity.Info), "/ast/equipment",
                Series: [new("Overdue", overdue), new("On_Time", open.Count - overdue)]));
        }
        if (await permissions.HasPermissionAsync(CertificatePermissions.Read, cancellationToken))
        {
            var activeEquipment = db.Equipment.Where(e => e.LifecycleStatus == EquipmentLifecycleStatus.Active).Select(e => e.Id);
            var rows = await (await access.VisibleCertificatesAsync(CertificatePermissions.Read, cancellationToken)).AsNoTracking()
                .Where(c => c.LifecycleStatus == EquipmentCertificateLifecycleStatus.Active && c.VerificationStatus != EquipmentCertificateVerificationStatus.Rejected
                            && c.AcceptanceResult != EquipmentCertificateAcceptanceResult.Not_Accepted && activeEquipment.Contains(c.EquipmentId))
                .Select(c => new { c.EquipmentId, c.Kind, c.NoExpiry, c.TimeBasis, c.ValidTo, c.ValidUntilAt }).ToListAsync(cancellationToken);
            var latest = rows.GroupBy(r => (r.EquipmentId, r.Kind))
                .Select(g => g.Select(r => r.NoExpiry ? null
                        : r.TimeBasis == EquipmentCertificateTimeBasis.Exact_Time ? (r.ValidUntilAt is { } at ? EmsTime.ToLocalDate(at) : (DateOnly?)null) : r.ValidTo)
                    .ToList())
                .Where(ends => ends.All(e => e is not null)).Select(ends => ends.Max()!.Value).ToList();
            var soon = today.AddDays(30);
            var expired = latest.Count(d => d < today);
            var expiring = latest.Count(d => d >= today && d <= soon);
            widgets.Add(new("EQC.Certificates_Expired", "Equipment", expired, DashboardSeverity.When(expired, DashboardSeverity.Danger), "/eqc/certificates"));
            widgets.Add(new("EQC.Certificates_Expiring", "Equipment", expiring, DashboardSeverity.When(expiring), "/eqc/certificates"));
        }
        return widgets;
    }
}
