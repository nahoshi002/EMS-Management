using Ems.SharedKernel.Domain;

namespace Ems.Modules.Communication.Domain;

/// <summary>
/// Thư thực tế riêng từng người (BR-EML-01, BR-EML-03): nội dung đã điền biến và ảnh chụp tệp đúng người nhận.
/// <code>
/// Queued ─BeginSending→ Sending ─→ Accepted_By_Provider ─(sự kiện nhà cung cấp/đối soát)→ Delivered | Bounced
///                               ├→ Retry_Scheduled (lỗi tạm thời, còn lượt) ─→ Sending …
///                               ├→ Failed (lỗi hẳn / hết lượt)
///                               └→ Unknown (mất phản hồi) ─đối soát→ Queued (gửi lại) | Accepted_By_Provider | Delivered | Bounced | Failed
/// Queued / Retry_Scheduled ─Cancel→ Cancelled
/// Queued / Retry_Scheduled ─GiveUp (Worker hết cửa sổ thử lại – A7)→ Failed;  Sending ─GiveUp→ Unknown
/// </code>
/// Tiếp nhận không đồng nghĩa đã phát; không có trạng thái "đã đọc" (BR-EML-05, FR-EML-010).
/// </summary>
public sealed partial class EmailMessage
{
    private static readonly StateMachine<EmailMessageStatus> Transitions = new StateMachine<EmailMessageStatus>("EML_MESSAGE")
        .Allow(EmailMessageStatus.Queued, EmailMessageStatus.Sending, EmailMessageStatus.Cancelled, EmailMessageStatus.Failed)
        .Allow(EmailMessageStatus.Retry_Scheduled, EmailMessageStatus.Sending, EmailMessageStatus.Cancelled, EmailMessageStatus.Failed)
        .Allow(EmailMessageStatus.Sending, EmailMessageStatus.Accepted_By_Provider, EmailMessageStatus.Retry_Scheduled,
            EmailMessageStatus.Failed, EmailMessageStatus.Unknown)
        .Allow(EmailMessageStatus.Accepted_By_Provider, EmailMessageStatus.Delivered, EmailMessageStatus.Bounced)
        .Allow(EmailMessageStatus.Unknown, EmailMessageStatus.Queued, EmailMessageStatus.Accepted_By_Provider, EmailMessageStatus.Delivered,
            EmailMessageStatus.Bounced, EmailMessageStatus.Failed);

    public static EmailMessage Create(Guid companyId, Guid campaignId, Guid recipientId, string subject, string body, string? attachmentSnapshot,
        DateTimeOffset notBefore)
    {
        var message = new EmailMessage
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            EmailCampaignId = Guard.Required(campaignId, "campaignId"),
            EmailRecipientId = Guard.Required(recipientId, "recipientId"),
            RenderedSubject = Guard.Required(subject, "subject", 500),
            RenderedBody = Guard.Required(body, "body", int.MaxValue),
            AttachmentSnapshot = attachmentSnapshot,
            Status = EmailMessageStatus.Queued,
        };
        message.Raise(new EmailMessageQueued(message.EnsureId(), 0, notBefore));
        return message;
    }

    /// <summary>Còn chờ gửi hoặc đang gửi (chưa có kết quả cuối).</summary>
    public bool IsPending => Status is EmailMessageStatus.Queued or EmailMessageStatus.Sending or EmailMessageStatus.Retry_Scheduled;

    /// <summary>Đợt chỉ hoàn tất khi không còn thư chờ, đang gửi hoặc chờ đối soát.</summary>
    public bool BlocksCompletion => IsPending || Status == EmailMessageStatus.Unknown;

    /// <summary>Ghi trạng thái Sending và lưu TRƯỚC khi gọi dịch vụ ngoài: tiến trình chết giữa chừng → lần nhận lại thấy Sending → Unknown.</summary>
    public void BeginSending() => Status = Transitions.Move(Status, EmailMessageStatus.Sending);

    /// <param name="contactId">Người nhận là người liên hệ CRM (không phải gửi thử): phát sự kiện để CRM ghi tương tác Email (FR-CRM-006).</param>
    public void Accepted(string? providerMessageId, Guid? contactId = null, DateTimeOffset? at = null)
    {
        Status = Transitions.Move(Status, EmailMessageStatus.Accepted_By_Provider);
        ProviderMessageId = Guard.Optional(providerMessageId, "providerMessageId", 300);
        RaiseContactAccepted(contactId, at);
    }

    private void RaiseContactAccepted(Guid? contactId, DateTimeOffset? at)
    {
        if (contactId is { } contact && at is { } when) Raise(new EmailContactMessageAccepted(Id, contact, RenderedSubject, when));
    }

    public void RetryLater() => Status = Transitions.Move(Status, EmailMessageStatus.Retry_Scheduled);

    public void Fail() => Status = Transitions.Move(Status, EmailMessageStatus.Failed);

    public void MarkUnknown() => Status = Transitions.Move(Status, EmailMessageStatus.Unknown);

    public void Cancel() => Status = Transitions.Move(Status, EmailMessageStatus.Cancelled);

    /// <summary>
    /// A7, SQ08: Worker hết cửa sổ thử lại → thư không được kẹt chờ. Chưa gửi hoặc chờ thử lại → Failed; đang gửi (chết giữa chừng, có thể dịch vụ đã nhận)
    /// → Unknown chờ đối soát. Không tự gửi lại. Thư đã có kết quả → giữ nguyên, trả false.
    /// </summary>
    public bool GiveUp()
    {
        switch (Status)
        {
            case EmailMessageStatus.Queued or EmailMessageStatus.Retry_Scheduled:
                Status = Transitions.Move(Status, EmailMessageStatus.Failed);
                return true;
            case EmailMessageStatus.Sending:
                Status = Transitions.Move(Status, EmailMessageStatus.Unknown);
                return true;
            default:
                return false;
        }
    }

    /// <summary>
    /// FR-EML-011, SQ08: người vận hành đối soát. <paramref name="outcome"/> = Queued nghĩa là xác nhận nhà cung cấp CHƯA nhận và cho gửi lại
    /// (sự kiện Outbox mới, khóa chống trùng theo lần thử). Accepted/Delivered/Bounced cũng ghi nhận sự kiện phát/trả lại (AC14).
    /// </summary>
    public void Reconcile(EmailMessageStatus outcome, int attempts, DateTimeOffset now, Guid? contactId = null)
    {
        var wasUnknown = Status == EmailMessageStatus.Unknown;
        // Chỉ đối soát thư Unknown (SQ08), hoặc ghi sự kiện phát/trả lại cho thư nhà cung cấp đã nhận (AC14) – không can thiệp thư đang xếp hàng/đang gửi.
        var allowed = Status switch
        {
            EmailMessageStatus.Unknown => outcome is EmailMessageStatus.Queued or EmailMessageStatus.Accepted_By_Provider or EmailMessageStatus.Delivered
                or EmailMessageStatus.Bounced or EmailMessageStatus.Failed,
            EmailMessageStatus.Accepted_By_Provider => outcome is EmailMessageStatus.Delivered or EmailMessageStatus.Bounced,
            _ => false,
        };
        Guard.Against(!allowed || !Transitions.CanMove(Status, outcome), CommunicationErrors.MessageNotUnknown);
        Status = outcome;
        if (outcome == EmailMessageStatus.Queued) Raise(new EmailMessageQueued(Id, attempts, now));
        // Đối soát xác nhận nhà cung cấp đã nhận (từ Unknown): lần đầu thư tới tay nhà cung cấp → CRM ghi tương tác.
        if (wasUnknown && outcome is EmailMessageStatus.Accepted_By_Provider or EmailMessageStatus.Delivered) RaiseContactAccepted(contactId, now);
    }

    private Guid EnsureId()
    {
        if (Id == Guid.Empty) Id = Guid.NewGuid();
        return Id;
    }
}

/// <summary>
/// Việc gửi một thư cho Worker (Outbox_Event, BR-EML-04). <see cref="Sequence"/> = số lần đã thử khi xếp hàng → khóa chống trùng
/// riêng cho mỗi lần gửi lại sau đối soát. <see cref="DomainEvent.NotBefore"/> = thời điểm hẹn gửi (FR-EML-008).
/// </summary>
public sealed record EmailMessageQueued(Guid MessageId, int Sequence, DateTimeOffset SendAt) : DomainEvent
{
    public override string? DeduplicationKey => $"EmailMessageQueued:{MessageId:N}:{Sequence}";

    public override DateTimeOffset? NotBefore => SendAt;
}

/// <summary>
/// Thư tới người liên hệ CRM đã được nhà cung cấp nhận (FR-CRM-006: lưu lịch sử vào đúng hồ sơ khách hàng). Worker chuyển cho
/// <c>IContactEmailListener</c> của phân hệ CRM; khóa chống trùng theo thư.
/// </summary>
public sealed record EmailContactMessageAccepted(Guid MessageId, Guid ContactId, string Subject, DateTimeOffset AcceptedAt) : DomainEvent
{
    public override string? DeduplicationKey => $"EmailContactMessageAccepted:{MessageId:N}";
}

/// <summary>Một lần gọi dịch vụ email và kết quả (CL12 <c>Email_Attempt_Record_Result()</c>). Bảng chỉ thêm.</summary>
public sealed partial class EmailAttempt
{
    public static EmailAttempt Create(Guid companyId, Guid messageId, int attemptNumber, DateTimeOffset occurredAt, EmailAttemptResult result,
        string? responseCode, string? errorSummary) =>
        new()
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            EmailMessageId = Guard.Required(messageId, "messageId"),
            AttemptNumber = attemptNumber,
            OccurredAt = occurredAt,
            Result = result,
            ProviderResponseCode = Truncate(responseCode, 50),
            ErrorSummary = Truncate(errorSummary, 1000),
        };

    private static string? Truncate(string? value, int max) => value is null ? null : value.Length <= max ? value : value[..max];
}

/// <summary>
/// Thông báo nội bộ theo người (FR-EML-012): liên kết hồ sơ nguồn (đa loại, không FK), chống trùng theo khóa nghiệp vụ.
/// Mở hồ sơ vẫn kiểm tra quyền hiện tại của người nhận. Đánh dấu đã đọc là thao tác trong EMS, không liên quan email.
/// Ngoại lệ "không xóa cứng" (chốt 2026-11-23, người dùng đồng ý): chỉ tác vụ dọn được xóa thông báo ĐÃ ĐỌC quá hạn giữ (mặc định 12 tháng) – thông báo
/// là tin nhắc, hồ sơ nguồn và nhật ký kiểm toán vẫn còn; mỗi lần xóa ghi Audit_Log kèm giá trị trước.
/// </summary>
public sealed partial class Notification : IHardDeletable
{
    public static Notification Create(Guid companyId, Guid userId, string sourceType, Guid sourceId, string title, string deduplicationKey) =>
        new()
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            UserId = Guard.Required(userId, "userId"),
            SourceType = Guard.Required(sourceType, "sourceType", 100),
            SourceId = Guard.Required(sourceId, "sourceId"),
            Title = Guard.Required(title.Length > 300 ? title[..300] : title, "title", 300),
            DeduplicationKey = Guard.Required(deduplicationKey, "deduplicationKey", 300),
        };

    public void MarkRead(DateTimeOffset at) => ReadAt ??= at;
}

/// <summary>
/// Tin SMS / Zalo OA tới một người (bảng mở rộng – chốt 2026-11-14): hàng đợi như thư email; lỗi tạm thời thử lại theo lịch (1, 5, 30 phút…) tới số lần tối
/// đa thì Failed. Không xóa.
/// </summary>
public sealed partial class ChannelMessage
{
    public static ChannelMessage Create(Guid companyId, ChannelMessageChannel channel, string address, Guid? contactId, string body, string sourceType,
        Guid? sourceId, DateTimeOffset now) =>
        new()
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            Channel = channel,
            Address = Guard.Required(address, "address", 200),
            ContactId = contactId,
            Body = Guard.Required(body, "body", 2000),
            SourceType = Guard.Required(sourceType, "sourceType", 80),
            SourceId = sourceId,
            Status = ChannelMessageStatus.Queued,
            NextAttemptAt = now,
        };

    /// <summary>
    /// Thông tin để điền mẫu ZBS (2026-11-23): <paramref name="templateId"/> bắt buộc với kênh Zalo_Template; <paramref name="variablesJson"/> = biến
    /// Contact_Name/Customer_Name/Message; <paramref name="fallbackAddress"/> = số điện thoại (đã chuẩn hóa) cho tin Tư vấn Zalo chuyển sang tin mẫu.
    /// </summary>
    public ChannelMessage WithTemplate(Guid? templateId, string? variablesJson, string? fallbackAddress, Guid? fallbackOfId = null)
    {
        Guard.Against(Channel == ChannelMessageChannel.Zalo_Template && templateId is null, CommunicationErrors.ZaloTemplateRequired);
        ZaloTemplateId = templateId;
        Variables = variablesJson;
        FallbackAddress = Guard.Optional(fallbackAddress, "fallbackAddress", 50);
        FallbackOfId = fallbackOfId;
        return this;
    }

    public void Sent(string? providerMessageId, DateTimeOffset at)
    {
        AttemptCount++;
        Status = ChannelMessageStatus.Sent;
        ProviderMessageId = providerMessageId is { Length: > 200 } ? providerMessageId[..200] : providerMessageId;
        SentAt = at;
        NextAttemptAt = null;
        LastError = null;
    }

    /// <summary>Lỗi một lần gửi: còn lượt thì hẹn lần sau (lùi dần), hết lượt hoặc lỗi vĩnh viễn thì Failed.</summary>
    public void AttemptFailed(string error, DateTimeOffset now, int maxAttempts, bool permanent)
    {
        AttemptCount++;
        LastError = error.Length > 1000 ? error[..1000] : error;
        if (permanent || AttemptCount >= maxAttempts)
        {
            Status = ChannelMessageStatus.Failed;
            NextAttemptAt = null;
            return;
        }
        NextAttemptAt = now + TimeSpan.FromMinutes(AttemptCount switch { 1 => 1, 2 => 5, _ => 30 });
    }

    /// <summary>Gửi lại tin đã Failed (người có quyền, sau khi sửa cấu hình/địa chỉ).</summary>
    public void Retry(DateTimeOffset now)
    {
        Guard.Against(Status != ChannelMessageStatus.Failed, CommunicationErrors.ChannelMessageNotFailed);
        Status = ChannelMessageStatus.Queued;
        AttemptCount = 0;
        NextAttemptAt = now;
    }
}
