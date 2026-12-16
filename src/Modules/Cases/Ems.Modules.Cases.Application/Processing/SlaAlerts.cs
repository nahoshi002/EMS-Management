using Ems.Modules.Cases.Domain;
using Ems.Modules.Communication.Contracts;
using Ems.Modules.Security.Contracts;
using Ems.SharedKernel.Localization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Ems.Modules.Cases.Application.Processing;

/// <summary>Cảnh báo SLA hồ sơ (C14 – chốt 2026-12-12, SQ10). Mục cấu hình "Case:SlaAlerts", sửa được ở màn hình Cấu hình.</summary>
public sealed class CaseSlaAlertOptions
{
    public bool Enabled { get; set; } = true;

    /// <summary>Nhắc sắp quá hạn khi phút làm việc đã dùng ≥ tỉ lệ này của thời hạn (1–99).</summary>
    public int WarningPercent { get; set; } = 80;

    /// <summary>Vai trò nhận leo thang khi đã quá hạn (ngoài người chủ trì); trống = chỉ chủ trì.</summary>
    public string? EscalationRoleCode { get; set; } = "CASE";

    public int IntervalMinutes { get; set; } = 15;
}

/// <summary>
/// C14 (SQ10): Worker nhắc chủ trì khi hồ sơ sắp quá hạn phản hồi/xử lý và leo thang (chủ trì + vai trò cấu hình) khi đã quá hạn.
/// <list type="bullet">
/// <item>Chỉ hồ sơ đang xử lý, có chính sách SLA, đồng hồ đang chạy – hồ sơ tạm dừng SLA (NV-09) không bị nhắc.</item>
/// <item>Idempotent theo hồ sơ + hạn (phản hồi/xử lý) + mức (sắp/đã quá hạn) + phiên bản chính sách + số lần mở lại: chạy lại hoặc hai Worker cùng chạy
/// không tạo thông báo thứ hai (khóa chống trùng của thông báo theo người nhận).</item>
/// <item>Hồ sơ hạn chế (AC12): chỉ báo chủ trì, không báo vai trò leo thang (có thể không được xem hồ sơ).</item>
/// </list>
/// </summary>
public interface ICaseSlaAlerts
{
    /// <summary>Trả số thông báo mới đã tạo.</summary>
    Task<int> RunAsync(CancellationToken cancellationToken);
}

/// <inheritdoc cref="ICaseSlaAlerts"/>
internal sealed class CaseSlaAlertService(
    ICasesDbContext db,
    SlaService sla,
    ISecurityModuleApi security,
    INotificationPublisher notifications,
    IOptions<CaseOptions> options,
    TimeProvider clock) : ICaseSlaAlerts
{
    public const string Warning = "Warning";
    public const string Breached = "Breached";

    /// <summary>Trả số thông báo mới đã tạo.</summary>
    public async Task<int> RunAsync(CancellationToken cancellationToken)
    {
        var settings = options.Value.SlaAlerts;
        if (!settings.Enabled) return 0;
        var percent = Math.Clamp(settings.WarningPercent, 1, 99);
        var open = await db.Cases.AsNoTracking()
            .Where(c => c.SLAPolicyId != null && (c.Status == CaseStatus.Received || c.Status == CaseStatus.In_Progress
                                                  || c.Status == CaseStatus.Waiting_Info || c.Status == CaseStatus.Pending_Approval))
            .Select(c => new { c.Id, c.Number, c.OwnerUserId, c.Classification }).ToListAsync(cancellationToken);
        if (open.Count == 0) return 0;
        var figures = await sla.ComputeAsync(open.Select(c => c.Id).ToList(), cancellationToken);
        IReadOnlyList<Guid>? escalation = null;
        var created = 0;
        foreach (var item in open)
        {
            if (!figures.TryGetValue(item.Id, out var computed)) continue;
            var (f, events) = computed;
            if (!f.Running || f.Paused) continue; // NV-09: đang tạm dừng thì không nhắc
            var cycle = events.Count(e => e.Type == SLAEventType.Reopened);
            foreach (var (stage, target, done) in new[] { ("Response", f.ResponseTargetMinutes, f.ResponseMinutes), ("Resolution", f.ResolutionTargetMinutes, f.ResolutionMinutes) })
            {
                if (done is not null || target <= 0) continue;
                var level = f.ElapsedMinutes > target ? Breached : f.ElapsedMinutes * 100 >= target * percent ? Warning : null;
                if (level is null) continue;
                var recipients = new HashSet<Guid>();
                if (item.OwnerUserId is { } owner) recipients.Add(owner);
                var restricted = item.Classification == CaseClassification.Restricted;
                // Leo thang khi đã quá hạn; hồ sơ chưa có chủ trì thì báo luôn vai trò ở mức sắp quá hạn (không ai khác nhận nhắc).
                if (!restricted && (level == Breached || recipients.Count == 0) && !string.IsNullOrWhiteSpace(settings.EscalationRoleCode))
                {
                    escalation ??= await security.GetActiveUserIdsInRoleAsync(settings.EscalationRoleCode.Trim(), clock.GetUtcNow(), cancellationToken);
                    recipients.UnionWith(escalation);
                }
                if (recipients.Count == 0) continue;
                var number = item.Number;
                Func<string> title = (stage, level) switch
                {
                    ("Response", Warning) => () => Texts.F("Hồ sơ {0} sắp quá hạn phản hồi theo SLA", number),
                    ("Response", _) => () => Texts.F("Hồ sơ {0} đã quá hạn phản hồi theo SLA", number),
                    (_, Warning) => () => Texts.F("Hồ sơ {0} sắp quá hạn xử lý theo SLA", number),
                    _ => () => Texts.F("Hồ sơ {0} đã quá hạn xử lý theo SLA", number),
                };
                created += await notifications.PublishAsync(NotificationRequest.Localized(recipients, CaseWorkflow.Type, item.Id, title,
                    $"Case_SLA:{item.Id:N}:{stage}:{level}:{f.PolicyId:N}:{cycle}"), cancellationToken);
            }
        }
        return created;
    }
}
