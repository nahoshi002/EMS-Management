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
/// <param name="Title">Tiêu đề tiếng Việt (khi không có <see cref="LocalizedTitle"/>).</param>
public sealed record NotificationRequest(IReadOnlyCollection<Guid> UserIds, string SourceType, Guid SourceId, string Title, string DeduplicationPrefix)
{
    /// <summary>
    /// Đa ngôn ngữ (ADR-0013): tạo tiêu đề theo ngôn ngữ của TỪNG người nhận – hàm được gọi một lần cho mỗi ngôn ngữ, trong phạm vi
    /// <c>LanguageContext.Use(ngôn ngữ người nhận)</c>, nên viết <c>() =&gt; Texts.F("…{0}…", x)</c>. Tiêu đề lưu theo ngôn ngữ lúc tạo.
    /// </summary>
    public Func<string>? LocalizedTitle { get; init; }

    /// <summary>Thông báo có tiêu đề theo ngôn ngữ người nhận.</summary>
    public static NotificationRequest Localized(IReadOnlyCollection<Guid> userIds, string sourceType, Guid sourceId, Func<string> title,
        string deduplicationPrefix) =>
        new(userIds, sourceType, sourceId, "", deduplicationPrefix) { LocalizedTitle = title };
}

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

/// <summary>
/// <paramref name="Channel"/>: Sms, Zalo (tin Tư vấn OA) hoặc Zalo_Template (tin mẫu ZBS – tính phí); <paramref name="Address"/>: số điện thoại (Sms,
/// Zalo_Template) hoặc Zalo user id (Zalo). <paramref name="ZaloTemplateId"/>: mẫu ZBS (bắt buộc với Zalo_Template). <paramref name="Variables"/>: biến
/// điền mẫu (Contact_Name, Customer_Name, Message). <paramref name="FallbackPhone"/>: số điện thoại để tin Tư vấn Zalo chuyển sang mẫu ZBS dự phòng khi
/// người nhận không tương tác với OA trong 7 ngày (2026-11-23).
/// </summary>
public sealed record ChannelMessageRequest(string Channel, string Address, string Body, Guid? ContactId, string SourceType, Guid? SourceId,
    Guid? ZaloTemplateId = null, IReadOnlyDictionary<string, string>? Variables = null, string? FallbackPhone = null);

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

// ---- Zalo OA: mẫu ZBS, người quan tâm OA (2026-11-23) ----

/// <summary>Mẫu ZBS để chọn khi gửi tin (không kèm cách điền). <paramref name="Usable"/> = Zalo đã duyệt và đủ cách điền tham số.</summary>
public sealed record ZaloTemplateOption(Guid Id, string ZaloId, string Name, bool Usable, decimal? Price, string? Tag, bool UsesMessage);

/// <summary>Người dùng Zalo quan tâm / tương tác với OA (từ webhook).</summary>
public sealed record ZaloFollowerInfo(string UserId, string Status, string? Source, DateTimeOffset? FollowedAt, DateTimeOffset? UnfollowedAt,
    DateTimeOffset? LastInteractionAt, string? SharedName, string? SharedPhone, DateTimeOffset? SharedAt);

/// <summary>Người dùng Zalo chia sẻ thông tin với OA (mẫu "yêu cầu thông tin").</summary>
public sealed record ZaloUserInfoShared(string UserId, string? Name, string? Phone, DateTimeOffset SharedAt);

/// <summary>Tra cứu mẫu ZBS, người quan tâm OA và gửi mẫu "yêu cầu chia sẻ thông tin" (phân hệ CRM gọi).</summary>
public interface IZaloOaDirectory
{
    Task<IReadOnlyList<ZaloTemplateOption>> ListTemplatesAsync(CancellationToken cancellationToken = default);

    /// <summary>Tối đa 500 người, tương tác/quan tâm gần nhất trước; <paramref name="search"/> theo user id, tên hoặc số đã chia sẻ.</summary>
    Task<IReadOnlyList<ZaloFollowerInfo>> ListFollowersAsync(string? search, CancellationToken cancellationToken = default);

    Task<ZaloFollowerInfo?> GetFollowerAsync(string userId, CancellationToken cancellationToken = default);

    /// <summary>Gửi tin Tư vấn mẫu "request_user_info" (người dùng điền tên, số điện thoại… rồi gửi lại OA).</summary>
    Task<Ems.SharedKernel.Results.Result> RequestUserInfoAsync(string userId, CancellationToken cancellationToken = default);
}

/// <summary>Phân hệ CRM đăng ký để tự gắn người liên hệ trùng số điện thoại; phải idempotent (Outbox có thể giao lại).</summary>
public interface IZaloUserInfoListener
{
    Task OnInfoSharedAsync(ZaloUserInfoShared info, CancellationToken cancellationToken = default);
}

/// <summary>App di động đăng ký Expo push token (KT-05 / GĐ 7). <paramref name="Platform"/>: Android hoặc Ios.</summary>
public sealed record RegisterMobileDeviceRequest(string PushToken, string Platform, string? DeviceName);

public sealed record UnregisterMobileDeviceRequest(string PushToken);

/// <summary>Trạng thái đăng ký trả cho app (không trả token); <paramref name="PushEnabled"/> = máy chủ đang bật đẩy thông báo.</summary>
public sealed record MobileDeviceStateDto(bool Registered, bool PushEnabled);

/// <summary>Gửi thử cấu hình: <paramref name="Channel"/> Email, Sms, Zalo hoặc Zalo_Template (kèm <paramref name="ZaloTemplateId"/>).</summary>
public sealed record DeliveryTestRequest(string Channel, string Address, Guid? ZaloTemplateId);
