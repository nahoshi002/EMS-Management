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

/// <summary>Thông báo của chính người đăng nhập (không cần quyền riêng).</summary>
[AllowAuthenticated]
/// <summary>Search: tiêu đề thông báo chứa từ khóa.</summary>
public sealed record ListMyNotificationsQuery(PageRequest Page, bool UnreadOnly, string? Search = null) : IQuery<PagedResult<MyNotificationDto>>;

[AllowAuthenticated]
public sealed record MarkNotificationReadCommand(Guid Id) : ICommand<MyNotificationDto>;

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
    IQueryHandler<OpenNotificationQuery, NotificationTargetDto>
{
    private static readonly SortMap<Notification> Sort = new SortMap<Notification>().Add("createdAt", n => n.CreatedAt).Default("-createdAt");

    private static MyNotificationDto ToDto(Notification n) =>
        new(n.Id, n.SourceType, n.SourceId, n.Title, n.CreatedAt, n.ReadAt, Convert.ToBase64String(n.RowVersion));

    public Task<Result<PagedResult<MyNotificationDto>>> Handle(ListMyNotificationsQuery query, CancellationToken cancellationToken) =>
        db.Notifications.AsNoTracking().Where(n => n.UserId == currentUser.UserId)
            .WhereIf(query.UnreadOnly, n => n.ReadAt == null)
            .WhereIf(!string.IsNullOrWhiteSpace(query.Search), n => n.Title.Contains(query.Search!.Trim()))
            .ToPageAsync(query.Page, Sort, n => new MyNotificationDto(n.Id, n.SourceType, n.SourceId, n.Title, n.CreatedAt, n.ReadAt,
                Convert.ToBase64String(n.RowVersion)), cancellationToken);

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
internal sealed class NotificationPublisher(ICommunicationDbContext db, ICurrentUser currentUser, ILogger<NotificationPublisher> logger)
    : INotificationPublisher
{
    public async Task<int> PublishAsync(NotificationRequest request, CancellationToken cancellationToken = default)
    {
        var keys = request.UserIds.Distinct().ToDictionary(u => u, u => $"{request.DeduplicationPrefix}:{u:N}");
        var values = keys.Values.ToList();
        var existing = (await db.Notifications.IgnoreQueryFilters().Where(n => values.Contains(n.DeduplicationKey))
            .Select(n => n.DeduplicationKey).ToListAsync(cancellationToken)).ToHashSet();

        var created = 0;
        foreach (var (userId, key) in keys.Where(k => !existing.Contains(k.Value)))
        {
            var notification = Notification.Create(currentUser.CompanyId, userId, request.SourceType, request.SourceId, request.Title, key);
            db.Notifications.Add(notification);
            try
            {
                await db.SaveChangesAsync(cancellationToken);
                created++;
            }
            catch (UniqueConstraintViolationException)
            {
                logger.LogDebug("Thông báo {Key} đã được tạo song song; bỏ qua.", key);
                ((Microsoft.EntityFrameworkCore.DbContext)db).Entry(notification).State = EntityState.Detached;
            }
        }
        return created;
    }
}
