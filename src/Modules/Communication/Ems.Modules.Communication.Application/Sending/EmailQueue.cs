using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Paging;
using Ems.BuildingBlocks.Application.Security;
using Ems.Modules.Communication.Domain;
using Ems.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace Ems.Modules.Communication.Application.Sending;

// Hàng chờ email (2026-11-28, chủ dự án): một màn xem MỌI thư (đợt gửi, thư hệ thống, gửi thử) thay vì mở từng đợt – trạng thái, số lần thử, lỗi gần nhất.
// Chỉ đọc; đối soát thư Unknown vẫn qua ReconcileEmailMessageCommand (SQ08). Phạm vi = phạm vi đợt gửi của quyền EML.EmailMessage.Read (FR-IAM-004).

/// <param name="Search">Địa chỉ người nhận hoặc tiêu đề.</param>
/// <param name="From">Thư tạo từ thời điểm này.</param>
/// <param name="To">Thư tạo trước thời điểm này (khoảng [From, To)).</param>
[RequirePermission(CommunicationPermissions.MessageRead)]
public sealed record ListEmailQueueQuery(PageRequest Page, EmailMessageStatus? Status, string? Search, DateTimeOffset? From, DateTimeOffset? To)
    : IQuery<PagedResult<EmailQueueItemDto>>;

/// <summary>Số thư theo trạng thái trong phạm vi được xem.</summary>
[RequirePermission(CommunicationPermissions.MessageRead)]
public sealed record GetEmailQueueSummaryQuery : IQuery<IReadOnlyList<EmailQueueCountDto>>;

/// <param name="Subject">Tiêu đề đợt gửi (thư hệ thống, gửi thử cũng là một đợt một người nhận).</param>
/// <param name="LastError">Lỗi của lần thử gần nhất (nếu có).</param>
public sealed record EmailQueueItemDto(Guid Id, Guid EmailCampaignId, string Address, string Subject, string Status, int Attempts, string? LastError,
    DateTimeOffset CreatedAt, DateTimeOffset? UpdatedAt, string RowVersion);

public sealed record EmailQueueCountDto(string Status, int Count);

internal sealed class EmailQueueHandlers(ICommunicationDbContext db, CampaignAccess access) :
    IQueryHandler<ListEmailQueueQuery, PagedResult<EmailQueueItemDto>>,
    IQueryHandler<GetEmailQueueSummaryQuery, IReadOnlyList<EmailQueueCountDto>>
{
    private static readonly SortMap<EmailMessage> Sort = new SortMap<EmailMessage>()
        .Add("status", m => m.Status).Add("createdAt", m => m.CreatedAt).Add("updatedAt", m => m.UpdatedAt).Default("-createdAt"); // hàng chờ: thư mới nhất trước

    public async Task<Result<PagedResult<EmailQueueItemDto>>> Handle(ListEmailQueueQuery query, CancellationToken cancellationToken)
    {
        var messages = await VisibleAsync(cancellationToken);
        var search = query.Search?.Trim();
        return await messages
            .WhereIf(query.Status.HasValue, m => m.Status == query.Status)
            .WhereIf(query.From.HasValue, m => m.CreatedAt >= query.From)
            .WhereIf(query.To.HasValue, m => m.CreatedAt < query.To)
            .WhereIf(!string.IsNullOrEmpty(search), m => m.RenderedSubject.Contains(search!)
                || db.EmailRecipients.Any(r => r.Id == m.EmailRecipientId && r.Address.Contains(search!)))
            .ToPageAsync(query.Page, Sort, m => new EmailQueueItemDto(
                m.Id,
                m.EmailCampaignId,
                db.EmailRecipients.Where(r => r.Id == m.EmailRecipientId).Select(r => r.Address).FirstOrDefault() ?? "",
                m.RenderedSubject,
                m.Status.ToString(),
                db.EmailAttempts.Count(a => a.EmailMessageId == m.Id),
                db.EmailAttempts.Where(a => a.EmailMessageId == m.Id).OrderByDescending(a => a.AttemptNumber).Select(a => a.ErrorSummary).FirstOrDefault(),
                m.CreatedAt,
                m.UpdatedAt,
                Convert.ToBase64String(m.RowVersion)), cancellationToken);
    }

    public async Task<Result<IReadOnlyList<EmailQueueCountDto>>> Handle(GetEmailQueueSummaryQuery query, CancellationToken cancellationToken)
    {
        var counts = await (await VisibleAsync(cancellationToken)).GroupBy(m => m.Status)
            .Select(g => new { g.Key, Count = g.Count() }).ToListAsync(cancellationToken);
        return Result.Success<IReadOnlyList<EmailQueueCountDto>>(
            counts.OrderBy(c => c.Key).Select(c => new EmailQueueCountDto(c.Key.ToString(), c.Count)).ToList());
    }

    private async Task<IQueryable<EmailMessage>> VisibleAsync(CancellationToken cancellationToken)
    {
        var campaigns = await access.VisibleAsync(CommunicationPermissions.MessageRead, cancellationToken);
        return db.EmailMessages.AsNoTracking().Where(m => campaigns.Any(c => c.Id == m.EmailCampaignId));
    }
}
