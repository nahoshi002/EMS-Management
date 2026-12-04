using Ems.Modules.Asset.Domain;
using Ems.Modules.Communication.Contracts;
using Ems.Modules.Security.Contracts;
using Ems.SharedKernel.Time;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Ems.Modules.Asset.Application.Certificates;

/// <summary>
/// FR-EQC-011 (chốt 2026-11-11): nhắc hạn theo mốc cấu hình, mục "Asset:CertificateReminders". Mốc mặc định 60/30/7 ngày trước ngày hết hiệu lực
/// và vai trò nhận "EQM" (Quản lý thiết bị – ma trận sổ 06) là giả định, chỉnh trong cấu hình khi chủ nghiệp vụ chốt.
/// </summary>
public sealed class CertificateReminderOptions
{
    public const string SectionName = "Asset:CertificateReminders";

    private static readonly int[] DefaultDays = [60, 30, 7];

    public bool Enabled { get; set; } = true;

    /// <summary>Không gán sẵn giá trị vì binder cấu hình nối thêm vào danh sách có sẵn.</summary>
    public List<int> DaysBefore { get; set; } = [];

    public string RecipientRoleCode { get; set; } = "EQM";

    public int IntervalMinutes { get; set; } = 60;

    public IReadOnlyList<int> EffectiveDays => (DaysBefore.Count > 0 ? DaysBefore : [.. DefaultDays]).Where(d => d >= 0).Distinct().Order().ToList();
}

/// <summary>
/// Tạo thông báo nhắc hạn cho giấy đang hiệu lực sắp hết hạn mà chưa có giấy hợp lệ cùng loại phủ tiếp (kỳ sau chưa duyệt hoặc chưa có).
/// Mỗi giấy chỉ nhắc ở mốc nhỏ nhất đã tới (chạy trễ không dồn nhiều thông báo); khóa chống trùng giấy + mốc + người nhận
/// (FR-EQC-011 "chạy lại không tạo cùng một thông báo"). Nhắc hạn chỉ phục vụ chuẩn bị, KHÔNG thay kiểm tra trực tiếp khi giao dịch (BR-EQC-07).
/// Chạy trong ngữ cảnh một công ty (Worker đặt công ty trước khi gọi).
/// </summary>
public sealed class CertificateReminderService(
    IAssetDbContext db,
    ISecurityModuleApi security,
    INotificationPublisher notifications,
    IOptions<CertificateReminderOptions> options,
    TimeProvider clock)
{
    public async Task<int> RunAsync(CancellationToken cancellationToken)
    {
        var settings = options.Value;
        var days = settings.EffectiveDays;
        if (!settings.Enabled || days.Count == 0) return 0;

        var now = clock.GetUtcNow();
        var today = clock.GetLocalToday();
        var horizon = EmsTime.StartOfLocalDayUtc(today.AddDays(days.Max() + 1));
        var usable = await db.EquipmentCertificates.AsNoTracking()
            .Where(c => c.LifecycleStatus == EquipmentCertificateLifecycleStatus.Active
                        && c.VerificationStatus == EquipmentCertificateVerificationStatus.Verified
                        && c.AcceptanceResult == EquipmentCertificateAcceptanceResult.Accepted)
            .ToListAsync(cancellationToken);
        var expiring = usable.Where(c => c.ValidUntilAt is { } until && until > now && until <= horizon).ToList();
        if (expiring.Count == 0) return 0;

        var recipients = await security.GetActiveUserIdsInRoleAsync(settings.RecipientRoleCode, now, cancellationToken);
        if (recipients.Count == 0) return 0;
        var equipmentIds = expiring.Select(c => c.EquipmentId).Distinct().ToList();
        var codes = await db.Equipment.AsNoTracking().Where(e => equipmentIds.Contains(e.Id) && e.LifecycleStatus == EquipmentLifecycleStatus.Active)
            .ToDictionaryAsync(e => e.Id, e => e.Code, cancellationToken);

        var created = 0;
        foreach (var certificate in expiring.Where(c => codes.ContainsKey(c.EquipmentId)))
        {
            // BR-EQC-05: giấy khác cùng loại bắt đầu không muộn hơn lúc hết hạn và còn hiệu lực sau đó → không có khoảng trống, không cần nhắc.
            var covered = usable.Any(n => n.Id != certificate.Id && n.EquipmentId == certificate.EquipmentId && n.Kind == certificate.Kind
                                          && n.ValidFromAt <= certificate.ValidUntilAt
                                          && (n.ValidUntilAt is null ? n.NoExpiry : n.ValidUntilAt > certificate.ValidUntilAt));
            if (covered) continue;

            var lastDay = certificate.ValidTo ?? EmsTime.ToLocalDate(certificate.ValidUntilAt!.Value.AddTicks(-1));
            var left = lastDay.DayNumber - today.DayNumber;
            var milestone = days.Where(d => left <= d).DefaultIfEmpty(-1).Min();
            if (milestone < 0) continue;

            created += await notifications.PublishAsync(NotificationRequest.Localized(recipients, "Equipment_Certificate", certificate.Id,
                () => Texts.F("Giấy {0} {1} của thiết bị {2} hết hiệu lực sau ngày {3:dd/MM/yyyy} (còn {4} ngày) – lập kế hoạch thực hiện lại.",
                    Texts.T(certificate.Kind == EquipmentCertificateKind.Inspection ? "kiểm định" : "hiệu chuẩn"), certificate.Number,
                    codes[certificate.EquipmentId], lastDay, Math.Max(left, 0)),
                $"EQC-REMINDER:{certificate.Id:N}:{milestone}"), cancellationToken);
        }
        return created;
    }
}
