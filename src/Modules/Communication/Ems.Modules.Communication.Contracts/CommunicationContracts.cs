using Ems.SharedKernel.Contracts;

namespace Ems.Modules.Communication.Contracts;

/// <summary>
/// Cổng công khai của EML cho phân hệ khác: tạo thông báo nội bộ (FR-EML-012), vd nhắc hạn giấy thiết bị (FR-EQC-011).
/// Chống trùng theo <c>{DeduplicationPrefix}:{User_ID}</c> – gọi lại cùng khóa không tạo thông báo thứ hai cho cùng người nhận.
/// </summary>
public interface INotificationPublisher
{
    /// <summary>Trả số thông báo mới đã tạo (bỏ qua người đã có cùng khóa).</summary>
    Task<int> PublishAsync(NotificationRequest request, CancellationToken cancellationToken = default);
}

/// <param name="SourceType">Tên thực thể sổ 06 của hồ sơ nguồn (vd Equipment_Certificate) – mở hồ sơ kiểm tra quyền theo loại này.</param>
public sealed record NotificationRequest(IReadOnlyCollection<Guid> UserIds, string SourceType, Guid SourceId, string Title, string DeduplicationPrefix);

/// <summary>Thông báo của người đang đăng nhập. <paramref name="Category"/>: nhóm suy từ loại hồ sơ nguồn (Case, Document, Personnel,
/// Schedule, Equipment, Other).</summary>
public sealed record MyNotificationDto(Guid Id, string SourceType, Guid SourceId, string Title, DateTimeOffset CreatedAt, DateTimeOffset? ReadAt,
    string RowVersion, string Category) : IVersionedDto;

/// <summary>Số thông báo chưa đọc: tổng và theo nhóm (đủ mọi nhóm, kể cả 0).</summary>
public sealed record NotificationSummaryDto(int Unread, IReadOnlyDictionary<string, int> UnreadByCategory);

/// <summary>Mở hồ sơ từ thông báo: <paramref name="CanOpen"/> = false khi người nhận không còn quyền xem hồ sơ nguồn (FR-EML-012).</summary>
public sealed record NotificationTargetDto(Guid NotificationId, string SourceType, Guid SourceId, bool CanOpen);

/// <summary>Mẫu kèm các phiên bản.</summary>
public sealed record EmailTemplateDetailDto(EmailTemplateDto Template, IReadOnlyList<EmailTemplateVersionDto> Versions) : IVersionedDto
{
    public string RowVersion => Template.RowVersion;
}

/// <summary>Số người nhận theo trạng thái (FR-EML-004: số người, địa chỉ lỗi, trùng) và số thư theo trạng thái.</summary>
public sealed record EmailCampaignDetailDto(EmailCampaignDto Campaign, IReadOnlyDictionary<string, int> Recipients,
    IReadOnlyDictionary<string, int> Messages) : IVersionedDto
{
    public string RowVersion => Campaign.RowVersion;
}

/// <summary>Xem trước một người nhận (API-EML-07): nội dung đã cá nhân hóa, biến thiếu, tệp đính kèm.</summary>
public sealed record EmailPreviewDto(Guid RecipientId, string Address, string Subject, string Body, IReadOnlyList<string> MissingVariables,
    IReadOnlyList<string> Attachments);

/// <summary>Kết quả thêm người nhận: số người được thêm, địa chỉ lỗi, trùng (FR-EML-004).</summary>
public sealed record AddRecipientsResultDto(int Included, int InvalidAddress, int Duplicate, IReadOnlyList<EmailRecipientDto> Recipients);

/// <summary>Kết quả hủy (API-EML-10): số thư đã hủy và số thư đã bắt đầu gửi (không hủy được).</summary>
public sealed record CancelCampaignResultDto(EmailCampaignDto Campaign, int CancelledMessages, int AlreadyStarted);

public sealed record CampaignStatusCountDto(string Status, int Count);

public sealed record MessageStatusCountDto(string Status, int Count);

public sealed record UnknownMessageDto(Guid MessageId, Guid CampaignId, string Address, string Subject, DateTimeOffset? LastAttemptAt);

/// <summary>API-EML-06: đợt tạo trong kỳ [From, To) theo trạng thái, thư theo trạng thái, thư chờ đối soát.</summary>
public sealed record EmailReportDto(DateOnly From, DateOnly To, IReadOnlyList<CampaignStatusCountDto> Campaigns,
    IReadOnlyList<MessageStatusCountDto> Messages, IReadOnlyList<UnknownMessageDto> NeedsReconciliation);

// ---- Thân yêu cầu HTTP ----

public sealed record CreateEmailTemplateRequest(string Code, string Name, string ModuleCode);

public sealed record CreateEmailTemplateVersionRequest(Guid EmailTemplateId, string Subject, string Body, IReadOnlyList<string> AllowedVariables);

/// <summary>Tự soạn (Subject, Body) hoặc từ mẫu (<paramref name="EmailTemplateVersionId"/>; Subject/Body trống = lấy từ mẫu).</summary>
public sealed record CreateEmailCampaignRequest(Guid? EmailTemplateVersionId, string? Subject, string? Body);

public sealed record UpdateEmailCampaignRequest(string Subject, string Body);

/// <summary>Chọn người nhận: nhân viên, đơn vị (chốt theo phân công chính tại ngày), địa chỉ ngoài; <paramref name="Values"/> = giá trị biến chung.</summary>
/// <summary>
/// FR-EML-004 + FR-CRM-006: nhân viên, đơn vị, địa chỉ ngoài, người liên hệ CRM (<paramref name="ContactIds"/>), khách hàng (mọi người liên hệ đang dùng
/// có email của <paramref name="CustomerIds"/>) hoặc nhóm khách hàng (<paramref name="CustomerSegment"/>) – danh sách chốt lúc thêm (BR-EML-02).
/// </summary>
public sealed record AddRecipientsRequest(IReadOnlyList<Guid>? EmployeeIds, Guid? DepartmentId, IReadOnlyList<string>? Addresses,
    IReadOnlyDictionary<string, string?>? Values, IReadOnlyList<Guid>? ContactIds = null, IReadOnlyList<Guid>? CustomerIds = null,
    string? CustomerSegment = null);

/// <summary>
/// Lập đợt gửi NHÁP (tự soạn) tới người liên hệ của khách hàng – vd phản hồi kết quả hồ sơ CASE (FR-CASE-006). Đợt nháp vẫn phải chốt, duyệt SYS,
/// xếp lịch như mọi đợt gửi (FR-EML, BR-EML-02); người nhận lấy theo phạm vi xem CRM của người gọi.
/// </summary>
public interface IEmailDraftFactory
{
    Task<Ems.SharedKernel.Results.Result<EmailDraftInfo>> CreateCustomerDraftAsync(string subject, string htmlBody, IReadOnlyCollection<Guid> customerIds,
        CancellationToken cancellationToken = default);
}

public sealed record EmailDraftInfo(Guid CampaignId, int Included);

/// <summary>
/// Thư hệ thống gửi ngay tới MỘT người nhận, không qua chốt/duyệt SYS – chỉ cho thông báo nghiệp vụ đã được chủ nghiệp vụ chốt là tự động (vd cổng EXT
/// 2026-11-14: yêu cầu bổ sung, trao đổi công khai, phản hồi đóng hồ sơ tới người liên hệ đã gửi). Lưu như một đợt một người nhận (duyệt tự động,
/// ghi Audit_Log "System_Send" kèm hồ sơ nguồn và lý do); Worker gửi, đối soát và ghi tương tác CRM như mọi thư (FR-EML, FR-CRM-006).
/// </summary>
public interface ISystemEmailSender
{
    /// <summary>Trả mã đợt; địa chỉ sai cú pháp → lỗi kiểm tra.</summary>
    Task<Ems.SharedKernel.Results.Result<Guid>> SendAsync(SystemEmailRequest request, CancellationToken cancellationToken = default);
}

/// <param name="HtmlBody">HTML đã mã hóa phần nội dung người dùng; không dùng biến <c>{{…}}</c>.</param>
/// <param name="ContactId">Người liên hệ CRM (thư được nhận → CRM ghi tương tác Email).</param>
public sealed record SystemEmailRequest(string Address, string Subject, string HtmlBody, Guid? ContactId, string SourceType, Guid SourceId, string Reason);

/// <summary>Thư tới người liên hệ CRM đã được nhà cung cấp nhận (FR-CRM-006).</summary>
public sealed record ContactEmailAccepted(Guid EmailMessageId, Guid ContactId, string Subject, DateTimeOffset AcceptedAt);

/// <summary>Phân hệ CRM đăng ký để ghi tương tác Email vào đúng hồ sơ khách hàng; phải idempotent theo thư (Outbox có thể giao lại).</summary>
public interface IContactEmailListener
{
    Task OnAcceptedAsync(ContactEmailAccepted accepted, CancellationToken cancellationToken = default);
}

public sealed record SetRecipientValuesRequest(IReadOnlyDictionary<string, string?> Values);

/// <summary><paramref name="RecipientId"/> trống = tệp dùng chung cho mọi người nhận đang có trong danh sách.</summary>
public sealed record AddAttachmentRequest(Guid DocumentVersionId, Guid? RecipientId);

public sealed record PreviewRequest(Guid? RecipientId);

public sealed record TestSendRequest(Guid RecipientId, string Address);

/// <summary>Trống = gửi ngay.</summary>
public sealed record ScheduleCampaignRequest(DateTimeOffset? ScheduledAt);

/// <summary><paramref name="Outcome"/>: Queued (gửi lại), Accepted_By_Provider, Delivered, Bounced, Failed.</summary>
public sealed record ReconcileMessageRequest(string Outcome, string Reason);

// ---- Kênh SMS / Zalo OA (chốt 2026-11-14) ----

/// <summary><paramref name="Channel"/>: Sms hoặc Zalo; <paramref name="Address"/>: số điện thoại hoặc Zalo user id.</summary>
public sealed record ChannelMessageRequest(string Channel, string Address, string Body, Guid? ContactId, string SourceType, Guid? SourceId);

public sealed record ChannelMessageInfo(Guid Id, string Channel, string Address, string Body, string Status, Guid? ContactId, string SourceType,
    DateTimeOffset CreatedAt, DateTimeOffset? SentAt, string? LastError);

/// <summary>
/// Gửi tin SMS / Zalo OA (chốt 2026-11-14): xếp hàng, Worker gửi qua nhà cung cấp cấu hình ở "Channels:{Sms|Zalo}". Kênh chưa cấu hình → lỗi
/// EML_CHANNEL_DISABLED. KHÔNG kiểm đồng ý nhận tin – phân hệ gọi (CRM) chịu trách nhiệm với tin chăm sóc.
/// </summary>
public interface IChannelMessageSender
{
    bool IsEnabled(string channel);

    Task<Ems.SharedKernel.Results.Result<Guid>> QueueAsync(ChannelMessageRequest request, CancellationToken cancellationToken = default);

    /// <summary>Tin đã gửi tới các người liên hệ (mới nhất trước, tối đa 500).</summary>
    Task<IReadOnlyList<ChannelMessageInfo>> GetForContactsAsync(IReadOnlyCollection<Guid> contactIds, CancellationToken cancellationToken = default);
}

/// <summary>App di động đăng ký Expo push token (KT-05 / GĐ 7). <paramref name="Platform"/>: Android hoặc Ios.</summary>
public sealed record RegisterMobileDeviceRequest(string PushToken, string Platform, string? DeviceName);

public sealed record UnregisterMobileDeviceRequest(string PushToken);

/// <summary>Trạng thái đăng ký trả cho app (không trả token); <paramref name="PushEnabled"/> = máy chủ đang bật đẩy thông báo.</summary>
public sealed record MobileDeviceStateDto(bool Registered, bool PushEnabled);
