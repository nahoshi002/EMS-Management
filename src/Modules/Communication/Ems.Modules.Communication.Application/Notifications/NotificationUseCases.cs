using Ems.BuildingBlocks.Application.Errors;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Paging;
using Ems.BuildingBlocks.Application.Persistence;
using Ems.BuildingBlocks.Application.Security;
using Ems.Modules.Communication.Contracts;
using Ems.Modules.Communication.Domain;
using Ems.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Ems.Modules.Communication.Application.Notifications;

// FR-EML-012: thông báo trong EMS liên kết hồ sơ; người dùng chỉ mở hồ sơ khi còn quyền; lỗi gửi email không làm mất thông báo nội bộ
// (thông báo ghi riêng, không phụ thuộc thư). "Chính sách kênh nhận" chưa có bảng trong sổ 06 – hiện chỉ kênh trong EMS.

/// <summary>Thông báo của chính người đăng nhập (không cần quyền riêng). Search: tiêu đề chứa từ khóa; Category: nhóm
/// (<see cref="NotificationCategories"/>).</summary>
[AllowAuthenticated]
public sealed record ListMyNotificationsQuery(PageRequest Page, bool UnreadOnly, string? Search = null, string? Category = null)
    : IQuery<PagedResult<MyNotificationDto>>;

[AllowAuthenticated]
public sealed record MarkNotificationReadCommand(Guid Id) : ICommand<MyNotificationDto>;

/// <summary>Đánh dấu đã đọc mọi thông báo chưa đọc của tôi (chỉ nhóm <paramref name="Category"/> nếu có) – trả số thông báo vừa đánh dấu.</summary>
[AllowAuthenticated]
public sealed record MarkAllNotificationsReadCommand(string? Category = null) : ICommand<int>;

/// <summary>Số thông báo chưa đọc của tôi, tổng và theo nhóm (chuông trên thanh tiêu đề).</summary>
[AllowAuthenticated]
public sealed record GetMyNotificationSummaryQuery : IQuery<NotificationSummaryDto>;

/// <summary>Mở hồ sơ nguồn: kiểm tra quyền xem HIỆN TẠI qua bộ kiểm tra của phân hệ sở hữu (IResourceAccessProvider).</summary>
[AllowAuthenticated]
public sealed record OpenNotificationQuery(Guid Id) : IQuery<NotificationTargetDto>;

internal sealed class NotificationHandlers(
    ICommunicationDbContext db,
    ICurrentUser currentUser,
    IServiceProvider services,
    TimeProvider clock) :
    IQueryHandler<ListMyNotificationsQuery, PagedResult<MyNotificationDto>>,
    ICommandHandler<MarkNotificationReadCommand, MyNotificationDto>,
    ICommandHandler<MarkAllNotificationsReadCommand, int>,
    IQueryHandler<GetMyNotificationSummaryQuery, NotificationSummaryDto>,
    IQueryHandler<OpenNotificationQuery, NotificationTargetDto>
{
    private static readonly SortMap<Notification> Sort = new SortMap<Notification>().Add("createdAt", n => n.CreatedAt).Default("-createdAt");

    private static MyNotificationDto ToDto(Notification n) =>
        new(n.Id, n.SourceType, n.SourceId, n.Title, n.CreatedAt, n.ReadAt, Convert.ToBase64String(n.RowVersion), NotificationCategories.Of(n.SourceType));

    private static Error InvalidCategory(string category) =>
        Error.Validation("Category", Texts.F("Nhóm thông báo '{0}' không hợp lệ ({1}).", category, string.Join(", ", NotificationCategories.All)));

    private IQueryable<Notification> Mine(string? category)
    {
        var mine = db.Notifications.Where(n => n.UserId == currentUser.UserId);
        if (string.IsNullOrWhiteSpace(category)) return mine;
        if (category == NotificationCategories.Other)
        {
            var known = NotificationCategories.KnownSourceTypes.ToList();
            return mine.Where(n => !known.Contains(n.SourceType));
        }
        var sources = NotificationCategories.SourcesOf(category).ToList();
        return mine.Where(n => sources.Contains(n.SourceType));
    }

    public async Task<Result<PagedResult<MyNotificationDto>>> Handle(ListMyNotificationsQuery query, CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(query.Category) && !NotificationCategories.IsValid(query.Category)) return InvalidCategory(query.Category);
        return await Mine(query.Category).AsNoTracking()
            .WhereIf(query.UnreadOnly, n => n.ReadAt == null)
            .WhereIf(!string.IsNullOrWhiteSpace(query.Search), n => n.Title.Contains(query.Search!.Trim()))
            .ToPageAsync(query.Page, Sort, n => new MyNotificationDto(n.Id, n.SourceType, n.SourceId, n.Title, n.CreatedAt, n.ReadAt,
                Convert.ToBase64String(n.RowVersion), NotificationCategories.Of(n.SourceType)), cancellationToken);
    }

    public async Task<Result<int>> Handle(MarkAllNotificationsReadCommand command, CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(command.Category) && !NotificationCategories.IsValid(command.Category)) return InvalidCategory(command.Category);
        var unread = await Mine(command.Category).Where(n => n.ReadAt == null).ToListAsync(cancellationToken);
        var now = clock.GetUtcNow();
        foreach (var notification in unread) notification.MarkRead(now);
        if (unread.Count > 0) await db.SaveChangesAsync(cancellationToken);
        return unread.Count;
    }

    public async Task<Result<NotificationSummaryDto>> Handle(GetMyNotificationSummaryQuery query, CancellationToken cancellationToken)
    {
        var bySource = await db.Notifications.AsNoTracking().Where(n => n.UserId == currentUser.UserId && n.ReadAt == null)
            .GroupBy(n => n.SourceType).Select(g => new { g.Key, Count = g.Count() }).ToListAsync(cancellationToken);
        var byCategory = NotificationCategories.All.ToDictionary(c => c, _ => 0);
        foreach (var row in bySource) byCategory[NotificationCategories.Of(row.Key)] += row.Count;
        return new NotificationSummaryDto(bySource.Sum(r => r.Count), byCategory);
    }

    public async Task<Result<MyNotificationDto>> Handle(MarkNotificationReadCommand command, CancellationToken cancellationToken)
    {
        var notification = await db.Notifications.FirstOrDefaultAsync(n => n.Id == command.Id && n.UserId == currentUser.UserId, cancellationToken);
        if (notification is null) return CommonErrors.NotFound(nameof(Notification));
        notification.MarkRead(clock.GetUtcNow());
        await db.SaveChangesAsync(cancellationToken);
        return ToDto(notification);
    }

    public async Task<Result<NotificationTargetDto>> Handle(OpenNotificationQuery query, CancellationToken cancellationToken)
    {
        var notification = await db.Notifications.AsNoTracking().FirstOrDefaultAsync(n => n.Id == query.Id && n.UserId == currentUser.UserId,
            cancellationToken);
        if (notification is null) return CommonErrors.NotFound(nameof(Notification));
        var provider = services.GetServices<IResourceAccessProvider>().FirstOrDefault(p => p.ResourceType == notification.SourceType);
        var canOpen = provider is not null && await provider.CanReadAsync(notification.SourceId, cancellationToken);
        return new NotificationTargetDto(notification.Id, notification.SourceType, notification.SourceId, canOpen);
    }
}

/// <summary>
/// Cài đặt <see cref="INotificationPublisher"/>: một thông báo mỗi người nhận, khóa chống trùng <c>{prefix}:{User_ID}</c>
/// (FR-EQC-011 "chạy lại không tạo cùng một thông báo cho cùng giấy cùng mốc cùng người nhận"). Hai Worker cùng tạo → unique index
/// chặn bản thứ hai, bỏ qua lỗi trùng.
/// </summary>
internal sealed class NotificationPublisher(ICommunicationDbContext db, ICurrentUser currentUser, ILogger<NotificationPublisher> logger,
    Ems.BuildingBlocks.Application.Localization.IUserLanguages? languages = null)
    : INotificationPublisher
{
    public async Task<int> PublishAsync(NotificationRequest request, CancellationToken cancellationToken = default)
    {
        var keys = request.UserIds.Distinct().ToDictionary(u => u, u => $"{request.DeduplicationPrefix}:{u:N}");
        var values = keys.Values.ToList();
        var existing = (await db.Notifications.IgnoreQueryFilters().Where(n => values.Contains(n.DeduplicationKey))
            .Select(n => n.DeduplicationKey).ToListAsync(cancellationToken)).ToHashSet();

        var pending = keys.Where(k => !existing.Contains(k.Value)).ToList();
        if (pending.Count == 0) return 0;
        // Đa ngôn ngữ (ADR-0013): tiêu đề theo ngôn ngữ của từng người nhận (mỗi ngôn ngữ dựng một lần).
        var titles = new Dictionary<Guid, string>();
        if (request.LocalizedTitle is { } localized && languages is not null)
        {
            foreach (var (language, users) in await Ems.BuildingBlocks.Application.Localization.UserLanguagesExtensions.GroupAsync(languages, pending.Select(k => k.Key).ToList(), cancellationToken))
            {
                string title;
                using (LanguageContext.Use(language)) title = localized();
                foreach (var user in users) titles[user] = title;
            }
        }
        else if (request.LocalizedTitle is { } vietnamese)
        {
            string title;
            using (LanguageContext.Use(Languages.Default)) title = vietnamese();
            foreach (var k in pending) titles[k.Key] = title;
        }
        var fresh = pending
            .Select(k => Notification.Create(currentUser.CompanyId, k.Key, request.SourceType, request.SourceId,
                titles.TryGetValue(k.Key, out var t) ? t : request.Title, k.Value)).ToList();

        // Thường không trùng: lưu cả nhóm người nhận trong một lần (tối ưu 2026-11-29 – trước đây mỗi người một lần lưu).
        db.Notifications.AddRange(fresh);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return fresh.Count;
        }
        catch (UniqueConstraintViolationException)
        {
            // Worker khác vừa tạo một phần: bỏ cả nhóm rồi lưu từng thông báo như trước để giữ phần chưa có.
            DetachPending();
        }

        var created = 0;
        foreach (var notification in fresh)
        {
            var key = notification.DeduplicationKey;
            db.Notifications.Add(notification);
            try
            {
                await db.SaveChangesAsync(cancellationToken);
                created++;
            }
            catch (UniqueConstraintViolationException)
            {
                logger.LogDebug("Thông báo {Key} đã được tạo song song; bỏ qua.", key);
                DetachPending();
            }
        }
        return created;
    }

    /// <summary>
    /// Lần lưu bị trùng khóa: bỏ thông báo chưa lưu CÙNG dòng nhật ký kiểm toán / Outbox đã sinh cho lần lưu đó (nếu không, lần lưu sau ghi thừa các dòng này).
    /// </summary>
    private void DetachPending()
    {
        var context = (Microsoft.EntityFrameworkCore.DbContext)db;
        foreach (var entry in context.ChangeTracker.Entries().Where(e => e.State == EntityState.Added
                     && e.Metadata.ClrType.Name is nameof(Notification) or "AuditLog" or "OutboxEvent").ToList())
            entry.State = EntityState.Detached;
    }
}
