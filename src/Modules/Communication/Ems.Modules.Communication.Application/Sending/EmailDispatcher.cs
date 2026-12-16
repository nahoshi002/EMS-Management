using System.Text.Json;
using Ems.BuildingBlocks.Application.Errors;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Paging;
using Ems.BuildingBlocks.Application.Persistence;
using Ems.BuildingBlocks.Application.Security;
using Ems.BuildingBlocks.Application.Validation;
using Ems.Modules.Communication.Contracts;
using Ems.Modules.Communication.Domain;
using Ems.Modules.Documents.Contracts;
using Ems.SharedKernel.Results;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Ems.Modules.Communication.Application.Sending;

/// <summary>Kết quả cho Worker Outbox (ánh xạ sang Outbox_Event_State ở Infrastructure).</summary>
public enum DispatchOutcome
{
    Done,
    Retry,
    Failed,
    NeedsReconciliation,
}

/// <summary>
/// Gửi một thư (SQ08, AC14, BR-EML-04, FR-EML-009..011). Chạy trong Worker với công ty của sự kiện.
/// <list type="number">
/// <item>Thư đã hủy/đã có kết quả → bỏ qua. Đợt đã hủy → hủy thư (FR-EML-008: hủy trước khi bắt đầu không gửi).</item>
/// <item>Thư đang <c>Sending</c> khi nhận lại việc = lần trước chết giữa chừng → Unknown, chờ đối soát, KHÔNG tự gửi lại.</item>
/// <item>Ghi <c>Sending</c> và lưu TRƯỚC khi gọi dịch vụ (không giữ transaction khi gọi ngoài – quy tắc 8).</item>
/// <item>Kết quả: tiếp nhận → Accepted_By_Provider; lỗi tạm thời còn lượt → Retry_Scheduled; lỗi hẳn/hết lượt → Failed; chưa rõ → Unknown.</item>
/// </list>
/// Mỗi lần gọi ghi một Email_Attempt. Hết thư chờ thì đợt chuyển Completed (thư gửi thử không tính – FR-EML-006).
/// </summary>
public sealed class EmailDispatcher(
    ICommunicationDbContext db,
    IEmailSender sender,
    IDocumentsModuleApi documents,
    IOptions<EmailOptions> options,
    TimeProvider clock,
    ILogger<EmailDispatcher> logger)
{
    private sealed record AttachmentRef(Guid DocumentVersionId, string? FileName, string? Checksum);

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<DispatchOutcome> SendAsync(Guid messageId, CancellationToken cancellationToken)
    {
        var message = await db.EmailMessages.FirstOrDefaultAsync(m => m.Id == messageId, cancellationToken);
        if (message is null) return DispatchOutcome.Done;
        var attempts = await db.EmailAttempts.CountAsync(a => a.EmailMessageId == messageId, cancellationToken);
        var now = clock.GetUtcNow();

        if (message.Status == EmailMessageStatus.Sending)
        {
            message.MarkUnknown();
            // B12: lần gửi bị gián đoạn chưa có dòng Email_Attempt nào → số lần thử kế tiếp (trước đây dùng lại số của lần trước → trùng số).
            db.EmailAttempts.Add(EmailAttempt.Create(message.CompanyId, message.Id, attempts + 1, now, EmailAttemptResult.Unknown, null,
                "Tiến trình gửi bị gián đoạn sau khi bắt đầu gửi; chưa biết dịch vụ đã nhận hay chưa."));
            await db.SaveChangesAsync(cancellationToken);
            return DispatchOutcome.NeedsReconciliation;
        }
        if (message.Status is not (EmailMessageStatus.Queued or EmailMessageStatus.Retry_Scheduled)) return DispatchOutcome.Done;

        var campaign = await db.EmailCampaigns.FirstAsync(c => c.Id == message.EmailCampaignId, cancellationToken);
        if (campaign.Status == EmailCampaignStatus.Cancelled)
        {
            message.Cancel();
            await db.SaveChangesAsync(cancellationToken);
            return DispatchOutcome.Done;
        }
        var recipient = await db.EmailRecipients.AsNoTracking().FirstAsync(r => r.Id == message.EmailRecipientId, cancellationToken);

        message.BeginSending();
        await db.SaveChangesAsync(cancellationToken);

        var number = attempts + 1;
        var files = new List<EmailAttachment>();
        foreach (var file in Attachments(message))
        {
            var content = await documents.ReadVersionForSystemAsync(file.DocumentVersionId, "Email_Attachment", cancellationToken);
            if (content is null || (file.Checksum is { Length: > 0 } expected && !string.Equals(expected, content.Checksum, StringComparison.OrdinalIgnoreCase)))
                return await FinishAsync(message, campaign, number, new EmailSendResult(EmailSendOutcome.PermanentFailure, null, "ATTACHMENT_UNAVAILABLE",
                    $"Không đọc được đúng phiên bản tệp {file.DocumentVersionId}."), cancellationToken);
            files.Add(new EmailAttachment(content.FileName, content.MimeType, content.Content));
        }

        EmailSendResult result;
        try
        {
            result = await sender.SendAsync(new EmailEnvelope(message.Id, recipient.Address, message.RenderedSubject, message.RenderedBody, files),
                cancellationToken);
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning(ex, "Dịch vụ email lỗi không phân loại với thư {MessageId}; coi là chưa rõ.", message.Id);
            result = new EmailSendResult(EmailSendOutcome.Unknown, null, null, ex.GetType().Name);
        }
        // FR-CRM-006: thư tới người liên hệ CRM (không phải gửi thử) được nhận → CRM ghi tương tác Email.
        var contactId = recipient.Status == EmailRecipientStatus.Test ? null : recipient.ContactId;
        return await FinishAsync(message, campaign, number, result, cancellationToken, contactId);
    }

    /// <summary>
    /// A7, SQ08: Worker hết cửa sổ thử lại cho thư này → thư chờ gửi/chờ thử lại thành Failed, thư đang gửi dở thành Unknown (chờ đối soát); không gọi dịch vụ
    /// email, không tự gửi lại. Sau đó đợt gửi hoàn tất được nếu không còn thư mở. Trả true nếu đổi trạng thái thư.
    /// </summary>
    public async Task<bool> GiveUpAsync(Guid messageId, CancellationToken cancellationToken)
    {
        var message = await db.EmailMessages.FirstOrDefaultAsync(m => m.Id == messageId, cancellationToken);
        if (message is null || !message.GiveUp()) return false;
        logger.LogWarning("Thư {MessageId} hết cửa sổ thử lại; chuyển {Status}.", message.Id, message.Status);
        db.RecordAccess("Email_Message", message.Id, "Retry_Exhausted", new { status = message.Status.ToString() });
        await db.SaveChangesAsync(cancellationToken);
        var campaign = await db.EmailCampaigns.FirstAsync(c => c.Id == message.EmailCampaignId, cancellationToken);
        await CampaignCompletion.TryCompleteAsync(db, campaign, cancellationToken);
        return true;
    }

    private async Task<DispatchOutcome> FinishAsync(EmailMessage message, EmailCampaign campaign, int number, EmailSendResult result,
        CancellationToken cancellationToken, Guid? contactId = null)
    {
        var (attemptResult, outcome) = result.Outcome switch
        {
            EmailSendOutcome.Accepted => (EmailAttemptResult.Accepted, DispatchOutcome.Done),
            EmailSendOutcome.TransientFailure when number < options.Value.MaxAttempts => (EmailAttemptResult.Transient_Failure, DispatchOutcome.Retry),
            EmailSendOutcome.TransientFailure => (EmailAttemptResult.Transient_Failure, DispatchOutcome.Failed),
            EmailSendOutcome.PermanentFailure => (EmailAttemptResult.Permanent_Failure, DispatchOutcome.Done),
            _ => (EmailAttemptResult.Unknown, DispatchOutcome.NeedsReconciliation),
        };

        switch (attemptResult)
        {
            case EmailAttemptResult.Accepted: message.Accepted(result.ProviderMessageId, contactId, clock.GetUtcNow()); break;
            case EmailAttemptResult.Transient_Failure when outcome == DispatchOutcome.Retry: message.RetryLater(); break;
            case EmailAttemptResult.Unknown: message.MarkUnknown(); break;
            default: message.Fail(); break;
        }
        db.EmailAttempts.Add(EmailAttempt.Create(message.CompanyId, message.Id, number, clock.GetUtcNow(), attemptResult,
            result.ResponseCode, result.ErrorSummary));
        await db.SaveChangesAsync(cancellationToken);
        await CampaignCompletion.TryCompleteAsync(db, campaign, cancellationToken);
        return outcome;
    }

    private static IReadOnlyList<AttachmentRef> Attachments(EmailMessage message) =>
        string.IsNullOrEmpty(message.AttachmentSnapshot) ? [] : JsonSerializer.Deserialize<List<AttachmentRef>>(message.AttachmentSnapshot, Json) ?? [];
}

internal static class CampaignCompletion
{
    /// <summary>Đợt đã xếp lịch hoàn tất khi không còn thư (không phải gửi thử) chờ gửi, đang gửi hoặc chờ đối soát.</summary>
    public static async Task TryCompleteAsync(ICommunicationDbContext db, EmailCampaign campaign, CancellationToken cancellationToken)
    {
        if (campaign.Status != EmailCampaignStatus.Scheduled) return;
        var tests = db.EmailRecipients.Where(r => r.EmailCampaignId == campaign.Id && r.Status == EmailRecipientStatus.Test).Select(r => r.Id);
        var open = await db.EmailMessages.AnyAsync(m => m.EmailCampaignId == campaign.Id && !tests.Contains(m.EmailRecipientId)
                                                        && (m.Status == EmailMessageStatus.Queued || m.Status == EmailMessageStatus.Sending
                                                            || m.Status == EmailMessageStatus.Retry_Scheduled || m.Status == EmailMessageStatus.Unknown),
            cancellationToken);
        if (open) return;
        campaign.Complete();
        await db.SaveChangesAsync(cancellationToken);
    }
}

// ---- Theo dõi từng người (FR-EML-010) và đối soát (FR-EML-011) ----

[RequirePermission(CommunicationPermissions.MessageRead)]
public sealed record ListEmailMessagesQuery(Guid CampaignId, PageRequest Page, EmailMessageStatus? Status) : IQuery<PagedResult<EmailMessageDto>>;

[RequirePermission(CommunicationPermissions.MessageRead)]
public sealed record ListEmailAttemptsQuery(Guid MessageId) : IQuery<IReadOnlyList<EmailAttemptDto>>;

/// <summary>SQ08 "Yêu cầu đối soát trước phát lại": người vận hành quyết định sau khi tra nhà cung cấp; lý do ghi Audit_Log.</summary>
[RequirePermission(CommunicationPermissions.MessageReconcile)]
public sealed record ReconcileEmailMessageCommand(Guid MessageId, byte[] RowVersion, EmailMessageStatus Outcome, string Reason) : ICommand<EmailMessageDto>;

internal sealed class ReconcileEmailMessageValidator : AbstractValidator<ReconcileEmailMessageCommand>
{
    public ReconcileEmailMessageValidator() => RuleFor(x => x.Reason).Reason();
}

internal sealed class MessageHandlers(ICommunicationDbContext db, CampaignAccess access, TimeProvider clock) :
    IQueryHandler<ListEmailMessagesQuery, PagedResult<EmailMessageDto>>,
    IQueryHandler<ListEmailAttemptsQuery, IReadOnlyList<EmailAttemptDto>>,
    ICommandHandler<ReconcileEmailMessageCommand, EmailMessageDto>
{
    private static readonly SortMap<EmailMessage> Sort = new SortMap<EmailMessage>()
        .Add("status", m => m.Status).Add("createdAt", m => m.CreatedAt).Add("updatedAt", m => m.UpdatedAt).Default("createdAt");

    public async Task<Result<PagedResult<EmailMessageDto>>> Handle(ListEmailMessagesQuery query, CancellationToken cancellationToken)
    {
        if (await access.FindAsync(CommunicationPermissions.MessageRead, query.CampaignId, cancellationToken) is null)
            return CommonErrors.NotFound(nameof(EmailCampaign));
        return await db.EmailMessages.AsNoTracking().Where(m => m.EmailCampaignId == query.CampaignId)
            .WhereIf(query.Status.HasValue, m => m.Status == query.Status)
            .ToPageAsync(query.Page, Sort, EmailMessageMappings.Projection, cancellationToken);
    }

    public async Task<Result<IReadOnlyList<EmailAttemptDto>>> Handle(ListEmailAttemptsQuery query, CancellationToken cancellationToken)
    {
        var message = await FindAsync(query.MessageId, cancellationToken);
        if (message is null) return CommonErrors.NotFound(nameof(EmailMessage));
        var items = await db.EmailAttempts.AsNoTracking().Where(a => a.EmailMessageId == message.Id).OrderBy(a => a.AttemptNumber)
            .Select(EmailAttemptMappings.Projection).ToListAsync(cancellationToken);
        return Result.Success<IReadOnlyList<EmailAttemptDto>>(items);
    }

    public async Task<Result<EmailMessageDto>> Handle(ReconcileEmailMessageCommand command, CancellationToken cancellationToken)
    {
        var message = await FindAsync(command.MessageId, cancellationToken, CommunicationPermissions.MessageReconcile);
        if (message is null) return CommonErrors.NotFound(nameof(EmailMessage));
        var version = db.CheckAndTrackVersion(message, command.RowVersion);
        if (version.IsFailure) return version.Error;

        var before = message.Status;
        var attempts = await db.EmailAttempts.CountAsync(a => a.EmailMessageId == message.Id, cancellationToken);
        var recipient = await db.EmailRecipients.AsNoTracking().FirstAsync(r => r.Id == message.EmailRecipientId, cancellationToken);
        message.Reconcile(command.Outcome, attempts, clock.GetUtcNow(), recipient.Status == EmailRecipientStatus.Test ? null : recipient.ContactId);
        db.RecordAccess("Email_Message", message.Id, "Reconcile", new { before, after = command.Outcome, reason = command.Reason.Trim() });
        await db.SaveChangesAsync(cancellationToken);

        var campaign = await db.EmailCampaigns.FirstAsync(c => c.Id == message.EmailCampaignId, cancellationToken);
        await CampaignCompletion.TryCompleteAsync(db, campaign, cancellationToken);
        return message.ToDto();
    }

    private async Task<EmailMessage?> FindAsync(Guid id, CancellationToken cancellationToken, string permission = CommunicationPermissions.MessageRead)
    {
        var message = await db.EmailMessages.FirstOrDefaultAsync(m => m.Id == id, cancellationToken);
        return message is not null && await access.FindAsync(permission, message.EmailCampaignId, cancellationToken) is not null ? message : null;
    }
}
