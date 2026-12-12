using Ems.BuildingBlocks.Application.Persistence;
using Ems.BuildingBlocks.Application.Security;
using Ems.Modules.Asset.Application.Eligibility;
using Ems.Modules.Asset.Domain;
using Ems.Modules.Communication.Contracts;
using Ems.Modules.Security.Contracts;
using Ems.SharedKernel.Time;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Ems.Modules.Asset.Application.Assets;

/// <summary>Lịch dùng thiết bị chưa kết thúc (Booked/In_Use, kết thúc sau hiện tại) và người đặt – C10.</summary>
internal static class BookingHolders
{
    public static async Task<IReadOnlyList<EquipmentBookingHolder>> OpenAsync(IAssetDbContext db, Guid equipmentId, DateTimeOffset now,
        CancellationToken cancellationToken) =>
        await db.EquipmentBookings.AsNoTracking()
            .Where(b => b.EquipmentId == equipmentId && b.EndAt > now
                        && (b.Status == EquipmentBookingStatus.Booked || b.Status == EquipmentBookingStatus.In_Use))
            .OrderBy(b => b.StartAt)
            .Select(b => new EquipmentBookingHolder(b.Id, b.RequestedByUserId, b.StartAt, b.EndAt))
            .ToListAsync(cancellationToken);
}

/// <summary>
/// C10 (docs/architecture/equipment-eligibility.md, chốt 2026-12-12): thiết bị thuộc diện kiểm định/hiệu chuẩn (có yêu cầu bắt buộc còn hiệu lực
/// tại thời điểm bàn giao) chỉ được bàn giao khi Eligible trong khoảng bàn giao; đánh giá ghi Equipment_Eligibility_Log. Thiết bị không có yêu cầu
/// bắt buộc nào không bị chặn ở đây (bàn giao không phải giao dịch sử dụng có đặt lịch).
/// </summary>
internal static class AssignmentEligibility
{
    public static async Task<bool> RequiresInspectionAsync(IAssetDbContext db, Equipment equipment, DateTimeOffset at, CancellationToken cancellationToken)
    {
        var day = EmsTime.ToLocalDate(at);
        return await db.EquipmentRequirements.AsNoTracking().AnyAsync(r =>
            (r.EquipmentId == equipment.Id || (r.EquipmentId == null && r.EquipmentTypeId == equipment.TypeId))
            && r.IsRequired && r.EffectiveFrom <= day && (r.EffectiveTo == null || r.EffectiveTo > day), cancellationToken);
    }

    /// <summary>Khoảng đánh giá: [từ, đến) – bàn giao không thời hạn đánh giá tại thời điểm bắt đầu (1 phút); nhắc hạn giấy lo phần sau.</summary>
    public static async Task<bool> IsEligibleAsync(IAssetDbContext db, EligibilityService eligibility, Equipment equipment, DateTimeOffset from,
        DateTimeOffset? to, CancellationToken cancellationToken)
    {
        if (!await RequiresInspectionAsync(db, equipment, from, cancellationToken)) return true;
        var end = to is { } t && t > from ? t : from.AddMinutes(1);
        var (_, evaluation) = await eligibility.EvaluateAsync(equipment, from, end, null, cancellationToken);
        return evaluation.Result == EquipmentEligibilityLogResult.Eligible;
    }
}

/// <summary>
/// C10: Worker nhận <see cref="EquipmentBookingsAffected"/> và báo người đặt lịch (thu hồi giấy kiểm định / báo hỏng). Lịch không tự hủy;
/// bắt đầu dùng vẫn đánh giá lại (SQ06). Khóa chống trùng theo nguyên nhân + lịch.
/// </summary>
public sealed class BookingHolderNotifier(IAssetDbContext db, INotificationPublisher notifications)
{
    public async Task<int> NotifyAsync(EquipmentBookingsAffected affected, CancellationToken cancellationToken)
    {
        var equipment = await db.Equipment.AsNoTracking().FirstOrDefaultAsync(e => e.Id == affected.EquipmentId, cancellationToken);
        if (equipment is null) return 0;
        var created = 0;
        foreach (var holder in affected.Holders)
        {
            created += await notifications.PublishAsync(NotificationRequest.Localized([holder.RequestedByUserId], "Equipment_Booking", holder.BookingId,
                () => affected.Cause == "Certificate_Revoked"
                    ? Texts.F("Giấy kiểm định/hiệu chuẩn của thiết bị {0} đã bị thu hồi: lịch dùng từ {1:dd/MM/yyyy HH:mm} có thể không bắt đầu được.",
                        equipment.Code, EmsTime.ToLocal(holder.StartAt))
                    : Texts.F("Thiết bị {0} được báo hỏng: lịch dùng từ {1:dd/MM/yyyy HH:mm} có thể không bắt đầu được.",
                        equipment.Code, EmsTime.ToLocal(holder.StartAt)),
                $"AST-BOOKING-AFFECTED:{affected.Cause}:{affected.CauseId:N}"), cancellationToken);
        }
        return created;
    }
}

/// <summary>
/// C8 (chốt 2026-12-12, AC03 "Tạo thiết bị cá thể nếu cần"): Worker nhận sự kiện PUR <c>GoodsReceiptEquipmentReceived</c> và tạo mỗi đơn vị nhận đạt
/// một hồ sơ thiết bị nháp (Draft, chờ phát hành API-AST-05) liên kết dòng phiếu nhận qua Equipment_Origin (đa loại, không FK). Idempotent: đơn vị
/// đã có hồ sơ (cùng nguồn + số thứ tự) không tạo lại; unique index chặn hai Worker cùng tạo.
/// </summary>
public sealed class EquipmentFromReceiptService(IAssetDbContext db, ICurrentUser currentUser, ILogger<EquipmentFromReceiptService> logger)
{
    public sealed record Line(Guid GoodsReceiptLineId, Guid EquipmentTypeId, Guid? ItemId, string Description, int Quantity, string? SerialNumber);

    public sealed record Received(Guid GoodsReceiptId, Guid PurchaseOrderId, IReadOnlyList<Line> Lines);

    public async Task<int> CreateDraftsAsync(Received received, CancellationToken cancellationToken)
    {
        var sourceIds = received.Lines.Select(l => l.GoodsReceiptLineId).ToList();
        var existing = (await db.EquipmentOrigins.AsNoTracking()
                .Where(o => o.SourceType == EquipmentOrigin.GoodsReceiptLine && sourceIds.Contains(o.SourceId))
                .Select(o => new { o.SourceId, o.Sequence }).ToListAsync(cancellationToken))
            .Select(o => (o.SourceId, o.Sequence)).ToHashSet();
        var typeIds = received.Lines.Select(l => l.EquipmentTypeId).Distinct().ToList();
        var types = (await db.EquipmentTypes.AsNoTracking().Where(t => typeIds.Contains(t.Id)).Select(t => t.Id).ToListAsync(cancellationToken)).ToHashSet();

        var created = 0;
        foreach (var line in received.Lines)
        {
            if (!types.Contains(line.EquipmentTypeId))
            {
                logger.LogWarning("Nhóm thiết bị {TypeId} của dòng nhận hàng {LineId} không tồn tại: bỏ qua.", line.EquipmentTypeId, line.GoodsReceiptLineId);
                continue;
            }
            for (var sequence = 1; sequence <= line.Quantity; sequence++)
            {
                if (existing.Contains((line.GoodsReceiptLineId, sequence))) continue;
                var code = $"GR{line.GoodsReceiptLineId:N}"[..12] + $"-{sequence:000}";
                var name = line.Description.Length > 200 ? line.Description[..200] : line.Description;
                var equipment = Equipment.Create(currentUser.CompanyId, line.EquipmentTypeId, code, name, null,
                    line.Quantity == 1 ? line.SerialNumber : null, line.ItemId);
                db.Equipment.Add(equipment);
                db.EquipmentOrigins.Add(EquipmentOrigin.Create(currentUser.CompanyId, equipment.Id, EquipmentOrigin.GoodsReceiptLine,
                    line.GoodsReceiptLineId, sequence, received.GoodsReceiptId));
                created++;
            }
        }
        if (created == 0) return 0;
        db.RecordAccess("Goods_Receipt", received.GoodsReceiptId, "Equipment_Drafts_Created", new { count = created });
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (UniqueConstraintViolationException)
        {
            return 0; // Worker khác đã tạo cùng lúc (giao lại sự kiện)
        }
        return created;
    }
}

/// <summary>
/// C11 (chốt 2026-12-12, AC04 "giữ chưa đủ điều kiện và lập xử lý"): giấy bị từ chối/không chấp nhận → mở yêu cầu Recertification (cơ chế hồ sơ
/// xử lý sẵn có của AST – Maintenance_Request) cho thiết bị, không trùng khi đã có yêu cầu cùng loại đang mở; báo Quản lý thiết bị (EQM).
/// Chưa nối sang Mua sắm.
/// </summary>
internal static class RecertificationCase
{
    public static async Task<MaintenanceRequest?> OpenAsync(IAssetDbContext db, Guid companyId, EquipmentCertificate certificate,
        CancellationToken cancellationToken)
    {
        if (await db.MaintenanceRequests.AnyAsync(r => r.EquipmentId == certificate.EquipmentId && r.Type == MaintenanceRequestType.Recertification
                                                       && (r.Status == MaintenanceRequestStatus.Open || r.Status == MaintenanceRequestStatus.In_Progress),
                cancellationToken))
            return null;
        var request = MaintenanceRequest.Create(companyId, certificate.EquipmentId, MaintenanceRequestType.Recertification, null);
        db.MaintenanceRequests.Add(request); // thêm trước để có định danh cho sự kiện
        request.RaiseRecertificationOpened(certificate.Id, certificate.Number);
        return request;
    }
}

/// <summary>C11: Worker báo người có vai trò EQM khi mở hồ sơ xử lý giấy bị từ chối.</summary>
public sealed class RecertificationNotifier(IAssetDbContext db, ISecurityModuleApi security, INotificationPublisher notifications, TimeProvider clock)
{
    public const string RecipientRoleCode = "EQM";

    public async Task<int> NotifyAsync(RecertificationRequested requested, CancellationToken cancellationToken)
    {
        var recipients = await security.GetActiveUserIdsInRoleAsync(RecipientRoleCode, clock.GetUtcNow(), cancellationToken);
        if (recipients.Count == 0) return 0;
        var code = await db.Equipment.AsNoTracking().Where(e => e.Id == requested.EquipmentId).Select(e => e.Code).FirstOrDefaultAsync(cancellationToken);
        return await notifications.PublishAsync(NotificationRequest.Localized(recipients, "Maintenance_Request", requested.MaintenanceRequestId,
            () => Texts.F("Giấy {0} của thiết bị {1} bị từ chối hoặc không chấp nhận: đã mở yêu cầu xử lý (kiểm định/hiệu chuẩn lại).",
                requested.CertificateNumber, code ?? ""),
            $"EQC-RECERTIFICATION:{requested.MaintenanceRequestId:N}"), cancellationToken);
    }
}
