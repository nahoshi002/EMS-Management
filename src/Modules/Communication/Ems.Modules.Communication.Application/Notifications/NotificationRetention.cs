using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Ems.Modules.Communication.Application.Notifications;

/// <summary>Cấu hình mục "Notifications" (chốt 2026-11-23).</summary>
public sealed class NotificationOptions
{
    public const string SectionName = "Notifications";

    public bool RetentionEnabled { get; set; } = true;

    /// <summary>Thông báo ĐÃ ĐỌC cũ hơn số tháng này (tính từ lúc đọc) được dọn; chưa đọc thì giữ.</summary>
    public int RetentionMonths { get; set; } = 12;

    public int RetentionIntervalHours { get; set; } = 24;
}

/// <summary>
/// Dọn thông báo trong EMS (chốt 2026-11-23, người dùng đồng ý): xóa thông báo đã đọc từ hơn <see cref="NotificationOptions.RetentionMonths"/> tháng.
/// Thông báo chỉ là tin nhắc sinh từ hồ sơ nghiệp vụ – hồ sơ nguồn và nhật ký kiểm toán vẫn giữ nguyên, nên đây không phải xóa dữ liệu nghiệp vụ
/// (AGENTS.md quy tắc 10); thông báo CHƯA đọc không bao giờ bị dọn. Làm theo lô 1.000 dòng của công ty hiện tại.
/// </summary>
public sealed class NotificationRetention(ICommunicationDbContext db, IOptions<NotificationOptions> options, TimeProvider clock)
{
    private const int BatchSize = 1000;

    public async Task<int> RunAsync(CancellationToken cancellationToken)
    {
        var settings = options.Value;
        if (!settings.RetentionEnabled) return 0;
        var cutoff = clock.GetUtcNow().AddMonths(-Math.Max(1, settings.RetentionMonths));
        var removed = 0;
        while (true)
        {
            var old = await db.Notifications.Where(n => n.ReadAt != null && n.ReadAt < cutoff).OrderBy(n => n.ReadAt).Take(BatchSize)
                .ToListAsync(cancellationToken);
            if (old.Count == 0) return removed;
            db.Notifications.RemoveRange(old);
            await db.SaveChangesAsync(cancellationToken);
            removed += old.Count;
            if (old.Count < BatchSize) return removed;
        }
    }
}
