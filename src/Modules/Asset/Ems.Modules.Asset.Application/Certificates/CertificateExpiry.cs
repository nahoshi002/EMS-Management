using Ems.Modules.Asset.Domain;
using Ems.SharedKernel.Time;
using Microsoft.EntityFrameworkCore;

namespace Ems.Modules.Asset.Application.Certificates;

/// <summary>
/// Hạn giấy kiểm định dùng chung cho thẻ trang chủ EQC.Certificates_Expired/Expiring và bộ lọc Expiry của danh sách (ui-gaps 2026-11-22: số trên thẻ
/// = số dòng danh sách). Mỗi (thiết bị đang dùng, loại giấy) lấy giấy còn hiệu lực có ngày hết hạn muộn nhất; nhóm có giấy không thời hạn thì bỏ qua.
/// </summary>
internal static class CertificateExpiry
{
    public const int SoonDays = 30;

    public static async Task<IReadOnlyList<(Guid Id, DateOnly End)>> LatestAsync(IQueryable<EquipmentCertificate> visible, IAssetDbContext db,
        CancellationToken cancellationToken)
    {
        var activeEquipment = db.Equipment.Where(e => e.LifecycleStatus == EquipmentLifecycleStatus.Active).Select(e => e.Id);
        var rows = await visible.AsNoTracking()
            .Where(c => c.LifecycleStatus == EquipmentCertificateLifecycleStatus.Active && c.VerificationStatus != EquipmentCertificateVerificationStatus.Rejected
                        && c.AcceptanceResult != EquipmentCertificateAcceptanceResult.Not_Accepted && activeEquipment.Contains(c.EquipmentId))
            .Select(c => new { c.Id, c.EquipmentId, c.Kind, c.NoExpiry, c.TimeBasis, c.ValidTo, c.ValidUntilAt }).ToListAsync(cancellationToken);
        return rows.GroupBy(r => (r.EquipmentId, r.Kind))
            .Select(g => g.Select(r => (r.Id, End: r.NoExpiry ? null
                    : r.TimeBasis == EquipmentCertificateTimeBasis.Exact_Time ? (r.ValidUntilAt is { } at ? EmsTime.ToLocalDate(at) : (DateOnly?)null) : r.ValidTo))
                .ToList())
            .Where(group => group.All(x => x.End is not null))
            .Select(group => group.OrderByDescending(x => x.End).First())
            .Select(x => (x.Id, x.End!.Value)).ToList();
    }

    /// <summary>Expired: hết hạn trước hôm nay; Expiring: hết hạn từ hôm nay đến <see cref="SoonDays"/> ngày tới.</summary>
    public static bool Matches(string expiry, DateOnly end, DateOnly today) => expiry switch
    {
        "Expired" => end < today,
        "Expiring" => end >= today && end <= today.AddDays(SoonDays),
        _ => false,
    };
}
