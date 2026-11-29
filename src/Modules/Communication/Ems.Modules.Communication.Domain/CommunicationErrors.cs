using Ems.SharedKernel.Results;

namespace Ems.Modules.Communication.Domain;

/// <summary>Lỗi nghiệp vụ EML (mã ổn định, dẫn FR/BR).</summary>
public static class CommunicationErrors
{
    private static Dictionary<string, string[]> Field(string field, string message) => new() { [field] = [message] };

    public static readonly Error TemplateInactive = Error.BusinessRule("EML_TEMPLATE_INACTIVE", "Mẫu email đã ngừng dùng.");

    /// <summary>FR-EML-001: phiên bản đã phát hành không sửa – tạo phiên bản mới.</summary>
    public static readonly Error TemplateVersionNotDraft = Error.Conflict("EML_TEMPLATE_VERSION_NOT_DRAFT",
        "Phiên bản mẫu đã phát hành: sửa bằng cách tạo phiên bản mới (FR-EML-001).");

    public static readonly Error TemplateVersionNotActive = Error.BusinessRule("EML_TEMPLATE_VERSION_NOT_ACTIVE",
        "Chỉ dùng được phiên bản mẫu đang phát hành (Active).");

    /// <summary>FR-EML-003: chỉ dùng biến trong danh sách được phép.</summary>
    public static Error VariablesNotAllowed(IEnumerable<string> names) => Error.Validation("EML_VARIABLE_NOT_ALLOWED",
        Texts.F("Biến không nằm trong danh sách được phép: {0} (FR-EML-003).", string.Join(", ", names)),
        Field("body", "Có biến không được phép."));

    public static readonly Error VariableNameInvalid = Error.Validation("EML_VARIABLE_NAME_INVALID",
        "Tên biến chỉ gồm chữ không dấu, số và dấu gạch dưới.", Field("allowedVariables", "Tên biến không hợp lệ."));

    /// <summary>FR-EML-007, BR-EML-02: đợt đã hẹn giờ/hoàn tất/hủy không sửa.</summary>
    public static readonly Error CampaignNotEditable = Error.Conflict("EML_CAMPAIGN_NOT_EDITABLE",
        "Đợt gửi đã xếp lịch, hoàn tất hoặc đã hủy: không sửa nội dung, người nhận, tệp.");

    public static readonly Error CampaignNoRecipients = Error.BusinessRule("EML_CAMPAIGN_NO_RECIPIENTS", "Đợt gửi chưa có người nhận hợp lệ (FR-EML-004).");

    /// <summary>FR-EML-003, BR-EML-03, UAT-X-009: thiếu biến → chặn phát hành, chỉ rõ người và biến thiếu.</summary>
    public static Error MissingVariables(IReadOnlyDictionary<string, string[]> perRecipient) => new(
        "EML_MISSING_VARIABLES", "Có người nhận thiếu giá trị biến bắt buộc; bổ sung hoặc loại người nhận trước khi chốt (FR-EML-003).",
        ErrorType.BusinessRule) { FieldErrors = perRecipient };

    /// <summary>FR-EML-005: tệp đính kèm phải trong quyền tải của người soạn.</summary>
    public static Error AttachmentNotAllowed(IReadOnlyDictionary<string, string[]> perAttachment) => new(
        "EML_ATTACHMENT_NOT_ALLOWED", "Có tệp đính kèm ngoài quyền tải của bạn hoặc không còn tồn tại (FR-EML-005).", ErrorType.BusinessRule)
    { FieldErrors = perAttachment };

    /// <summary>FR-EML-005 "quyền chia sẻ ra ngoài".</summary>
    public static readonly Error ExternalSharingNotAllowed = Error.Forbidden("EML_EXTERNAL_SHARING_NOT_ALLOWED",
        "Gửi tệp đính kèm tới địa chỉ ngoài hệ thống cần quyền chia sẻ ra ngoài (FR-EML-005).");

    public static readonly Error CampaignNotFrozen = Error.Conflict("EML_CAMPAIGN_NOT_FROZEN",
        "Đợt gửi chưa được chốt ảnh chụp nội dung và người nhận (API-EML-08) hoặc đã thay đổi sau khi chốt.");

    /// <summary>BR-EML-02: nội dung, người nhận, tệp lệch bản đã duyệt → duyệt lại.</summary>
    public static readonly Error CampaignChangedAfterApproval = Error.Conflict("EML_CAMPAIGN_CHANGED_AFTER_APPROVAL",
        "Nội dung, người nhận hoặc tệp không còn khớp bản đã duyệt: cần chốt và duyệt lại (FR-EML-007, BR-EML-02).");

    public static readonly Error CampaignNotApproved = Error.Conflict("EML_CAMPAIGN_NOT_APPROVED", "Đợt gửi chưa được duyệt (FR-EML-007).");

    public static readonly Error RecipientAddressInvalid = Error.Validation("EML_RECIPIENT_ADDRESS_INVALID",
        "Địa chỉ email không hợp lệ.", Field("address", "Địa chỉ email không hợp lệ."));

    public static readonly Error RecipientNotIncluded = Error.Conflict("EML_RECIPIENT_NOT_INCLUDED", "Người nhận không còn trong danh sách gửi.");

    public static readonly Error ScheduleInPast = Error.Validation("EML_SCHEDULE_IN_PAST", "Thời điểm hẹn gửi đã qua.",
        Field("scheduledAt", "Thời điểm hẹn gửi đã qua."));

    public static readonly Error MessageNotUnknown = Error.Conflict("EML_MESSAGE_NOT_RECONCILABLE",
        "Chỉ đối soát thư có kết quả chưa rõ (Unknown) hoặc cập nhật phát/trả lại cho thư đã được tiếp nhận (SQ08).");

    public static readonly Error ChannelMessageNotFailed = Error.Conflict("EML_CHANNEL_MESSAGE_NOT_FAILED", "Chỉ gửi lại tin đã thất bại.");

    public static Error ChannelDisabled(string channel) => Error.BusinessRule("EML_CHANNEL_DISABLED",
        Texts.F("Kênh {0} chưa được cấu hình (Channels:{1}:Mode) – chưa gửi được.", channel, channel));

    public static readonly Error ZaloTemplateRequired = Error.Validation("templateId", "Chọn mẫu tin ZBS cho kênh Zalo mẫu.");

    public static readonly Error ZaloTemplateNotUsable = Error.BusinessRule("EML_ZALO_TEMPLATE_NOT_USABLE",
        "Mẫu ZBS không dùng được: mẫu chưa được Zalo duyệt (ENABLE), đã gỡ, hoặc còn tham số bắt buộc chưa đặt cách điền.");

    public static readonly Error ChannelAddressInvalid =Error.Validation("address", "Địa chỉ nhận không hợp lệ (SMS: số điện thoại Việt Nam; Zalo: user id).");
}
