using Ems.SharedKernel.Domain;
using Ems.SharedKernel.Results;

namespace Ems.Modules.Customers.Domain;

/// <summary>
/// Vai trò khách hàng trên đối tác dùng chung (FR-CRM-001/002, CL11): thông tin tổ chức ở Partner (PUR), vai trò và phạm vi nghiệp vụ ở đây.
/// Mỗi đối tác tối đa một hồ sơ khách hàng (chưa hợp nhất).
/// <code>Draft ─duyệt SYS→ Active ⇄ Inactive ; Draft/Active/Inactive ─hợp nhất vào hồ sơ khác→ Merged</code>
/// </summary>
public sealed partial class Customer
{
    public static Customer Create(Guid companyId, Guid partnerId, Guid ownerUserId, string? segment)
    {
        var customer = new Customer
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            PartnerId = Guard.Required(partnerId, "partnerId"),
            Status = CustomerStatus.Draft,
        };
        customer.Update(ownerUserId, segment);
        return customer;
    }

    public bool IsActive => Status == CustomerStatus.Active;

    public bool IsMerged => Status == CustomerStatus.Merged;

    public void Update(Guid ownerUserId, string? segment)
    {
        Guard.Against(IsMerged, CustomerErrors.CustomerMerged);
        OwnerUserId = Guard.Required(ownerUserId, "ownerUserId");
        Segment = Guard.Optional(segment, "segment", 100);
    }

    public void Activate()
    {
        Guard.Against(Status is not (CustomerStatus.Draft or CustomerStatus.Inactive), CustomerErrors.CustomerStatusInvalid);
        Status = CustomerStatus.Active;
    }

    public void Deactivate()
    {
        Guard.Against(!IsActive, CustomerErrors.CustomerNotActive);
        Status = CustomerStatus.Inactive;
    }

    public void MarkMerged()
    {
        Guard.Against(IsMerged, CustomerErrors.CustomerMerged);
        Status = CustomerStatus.Merged;
    }
}

/// <summary>Người liên hệ và địa chỉ gửi của đối tác (FR-CRM-001). Ngừng dùng thay cho xóa.</summary>
public sealed partial class Contact
{
    public static Contact Create(Guid companyId, Guid partnerId, string name, string? email, string? phone)
    {
        var contact = new Contact
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            PartnerId = Guard.Required(partnerId, "partnerId"),
            Status = ContactStatus.Active,
        };
        contact.Update(name, email, phone);
        return contact;
    }

    public bool IsActive => Status == ContactStatus.Active;

    public void Update(string name, string? email, string? phone)
    {
        Name = Guard.Required(name, "name", 200);
        Email = Guard.Optional(email, "email", 320);
        Phone = PhoneNumbers.Assign(Phone, phone); // chuẩn hóa số mới/sửa (2026-12-10); số cũ không đổi thì giữ nguyên
    }

    /// <summary>Hợp nhất khách hàng: người liên hệ chuyển sang đối tác của hồ sơ được giữ lại.</summary>
    public void MoveTo(Guid partnerId) => PartnerId = Guard.Required(partnerId, "partnerId");

    public void Deactivate() => Status = ContactStatus.Inactive;

    public void Activate() => Status = ContactStatus.Active;
}

/// <summary>
/// Cơ hội (FR-CRM-004, CL11 Opportunity_Change_Stage()). Giá trị dự kiến không phải doanh thu. Kết thúc bắt buộc lý do (Audit_Log – chốt 2026-11-12);
/// đã kết thúc không sửa.
/// <code>Open ─→ Won | Lost | Cancelled</code>
/// </summary>
public sealed partial class Opportunity
{
    public static Opportunity Create(Guid companyId, Guid customerId, string name, string stage, decimal? expectedAmount, decimal? probability,
        DateOnly? expectedCloseDate)
    {
        var opportunity = new Opportunity
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            CustomerId = Guard.Required(customerId, "customerId"),
            Status = OpportunityStatus.Open,
        };
        opportunity.Update(name, stage, expectedAmount, probability, expectedCloseDate);
        return opportunity;
    }

    public bool IsOpen => Status == OpportunityStatus.Open;

    public void Update(string name, string stage, decimal? expectedAmount, decimal? probability, DateOnly? expectedCloseDate)
    {
        Guard.Against(!IsOpen, CustomerErrors.OpportunityClosed);
        Guard.Against(expectedAmount < 0, CustomerErrors.AmountNegative);
        Guard.Against(probability is < 0 or > 100, CustomerErrors.ProbabilityInvalid);
        Name = Guard.Required(name, "name", 300);
        Stage = Guard.Required(stage, "stage", 50);
        ExpectedAmount = expectedAmount;
        Probability = probability;
        ExpectedCloseDate = expectedCloseDate;
    }

    public void Close(OpportunityStatus outcome)
    {
        Guard.Against(!IsOpen, CustomerErrors.OpportunityClosed);
        Guard.Against(outcome == OpportunityStatus.Open, CustomerErrors.OutcomeInvalid);
        Status = outcome;
    }

    /// <summary>Hợp nhất khách hàng: cơ hội chuyển sang hồ sơ được giữ lại (giữ nguyên trạng thái).</summary>
    public void MoveTo(Guid customerId) => CustomerId = Guard.Required(customerId, "customerId");
}

/// <summary>
/// Tương tác (FR-CRM-003): gọi, gặp, email, khảo sát. Chủ trì = người ghi (Created_By – chốt 2026-11-12). Lịch sử: không sửa, không xóa.
/// Email do EML ghi kèm Email_Message_ID (FR-CRM-006).
/// </summary>
public sealed partial class Interaction
{
    public static Interaction Create(Guid companyId, Guid customerId, Guid? contactId, Guid? emailMessageId, InteractionType type, DateTimeOffset occurredAt,
        string? result)
    {
        Guard.Against(emailMessageId is not null && type != InteractionType.Email, CustomerErrors.EmailTypeMismatch);
        return new Interaction
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            CustomerId = Guard.Required(customerId, "customerId"),
            ContactId = contactId,
            EmailMessageId = emailMessageId,
            Type = type,
            OccurredAt = occurredAt,
            Result = Guard.Optional(result, "result"),
        };
    }

    /// <summary>Hợp nhất khách hàng: lịch sử chuyển sang hồ sơ được giữ lại.</summary>
    public void MoveTo(Guid customerId) => CustomerId = Guard.Required(customerId, "customerId");
}

/// <summary>
/// Đầu việc chăm sóc (bảng mở rộng, FR-CRM-003 việc tiếp theo, FR-CRM-007 – chốt 2026-11-12). Hoàn thành = ghi tương tác kết quả phản hồi.
/// <code>Open ─ghi kết quả→ Done ; Open → Cancelled</code>
/// </summary>
public sealed partial class CustomerCareTask
{
    public static CustomerCareTask Create(Guid companyId, Guid customerId, Guid? interactionId, string title, Guid ownerUserId, DateTimeOffset dueAt)
    {
        var task = new CustomerCareTask
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            CustomerId = Guard.Required(customerId, "customerId"),
            InteractionId = interactionId,
            Status = CustomerCareTaskStatus.Open,
        };
        task.Reschedule(title, ownerUserId, dueAt);
        return task;
    }

    public bool IsOpen => Status == CustomerCareTaskStatus.Open;

    public void Reschedule(string title, Guid ownerUserId, DateTimeOffset dueAt)
    {
        Guard.Against(!IsOpen, CustomerErrors.CareTaskNotOpen);
        Title = Guard.Required(title, "title", 300);
        OwnerUserId = Guard.Required(ownerUserId, "ownerUserId");
        DueAt = dueAt;
    }

    public void Complete(Guid resultInteractionId)
    {
        Guard.Against(!IsOpen, CustomerErrors.CareTaskNotOpen);
        ResultInteractionId = Guard.Required(resultInteractionId, "resultInteractionId");
        Status = CustomerCareTaskStatus.Done;
    }

    public void Cancel()
    {
        Guard.Against(!IsOpen, CustomerErrors.CareTaskNotOpen);
        Status = CustomerCareTaskStatus.Cancelled;
    }

    public void MoveTo(Guid customerId) => CustomerId = Guard.Required(customerId, "customerId");
}

public static class CustomerErrors
{
    public static readonly Error CustomerExists = Error.Conflict("CRM_CUSTOMER_EXISTS",
        "Đối tác đã có hồ sơ khách hàng: một đối tác một vai trò khách hàng (FR-CRM-002).");

    public static Error PossibleDuplicate(IReadOnlyList<string> matches) => new("CRM_POSSIBLE_DUPLICATE",
        "Có hồ sơ có thể trùng (mã số thuế, email, điện thoại): kiểm tra lại, hoặc xác nhận vẫn tạo (FR-CRM-001).", ErrorType.Conflict)
    {
        FieldErrors = new Dictionary<string, string[]> { ["duplicates"] = [.. matches] },
    };

    public static readonly Error CustomerMerged = Error.Conflict("CRM_CUSTOMER_MERGED", "Hồ sơ khách hàng đã được hợp nhất vào hồ sơ khác.");

    public static readonly Error CustomerStatusInvalid = Error.Conflict("CRM_CUSTOMER_STATUS_INVALID", "Trạng thái hồ sơ khách hàng không cho phép thao tác này.");

    public static readonly Error CustomerNotActive = Error.BusinessRule("CRM_CUSTOMER_NOT_ACTIVE",
        "Khách hàng chưa được duyệt hoặc đã ngừng: không ghi cơ hội, tương tác, việc chăm sóc mới.");

    public static readonly Error CustomerNotDraft = Error.Conflict("CRM_CUSTOMER_NOT_DRAFT", "Chỉ trình duyệt hồ sơ khách hàng đang nháp.");

    public static readonly Error MergeSelf = Error.Validation("mergedCustomerId", "Không hợp nhất một hồ sơ vào chính nó.");

    public static readonly Error PartnerInactive = Error.BusinessRule("CRM_PARTNER_INACTIVE", "Đối tác đã ngừng giao dịch.");

    public static readonly Error PartnerSourceInvalid = Error.Validation("partnerId", "Chọn đối tác có sẵn hoặc khai báo đối tác mới (đúng một).");

    public static readonly Error ContactInactive = Error.BusinessRule("CRM_CONTACT_INACTIVE", "Người liên hệ đã ngừng dùng.");

    public static readonly Error ContactNotOfCustomer = Error.Validation("contactId", "Người liên hệ không thuộc đối tác của khách hàng.");

    public static readonly Error OpportunityClosed = Error.Conflict("CRM_OPPORTUNITY_CLOSED", "Cơ hội đã kết thúc: không sửa.");

    public static readonly Error OutcomeInvalid = Error.Validation("outcome", "Kết thúc cơ hội: Won, Lost hoặc Cancelled.");

    public static readonly Error AmountNegative = Error.Validation("expectedAmount", "Giá trị dự kiến không âm.");

    public static readonly Error ProbabilityInvalid = Error.Validation("probability", "Xác suất từ 0 đến 100 (%).");

    public static Error StageNotConfigured(string stage) => Error.Validation("stage",
        Texts.F("Giai đoạn '{0}' không có trong danh mục cấu hình Crm:OpportunityStages (FR-CRM-004).", stage));

    public static readonly Error EmailTypeMismatch = Error.Validation("emailMessageId", "Chỉ tương tác loại Email gắn thư EML.");

    public static readonly Error EmailRecordedByEml = Error.Validation("type",
        "Tương tác gắn thư hệ thống do EML tự ghi khi thư được nhà cung cấp nhận (FR-CRM-006); ghi tay loại Email không kèm thư.");

    public static readonly Error OccurredInFuture = Error.Validation("occurredAt", "Tương tác đã diễn ra: thời điểm không ở tương lai.");

    public static readonly Error CareTaskNotOpen = Error.Conflict("CRM_CARE_TASK_NOT_OPEN", "Việc chăm sóc đã hoàn thành hoặc đã hủy.");

    public static readonly Error UserNotActive = Error.Validation("ownerUserId", "Người phụ trách phải là tài khoản đang hoạt động.");

    public static readonly Error NotCareTaskOwner = Error.Forbidden("CRM_NOT_CARE_TASK_OWNER",
        "Chỉ người chịu trách nhiệm việc chăm sóc (hoặc người quản lý hồ sơ khách hàng) ghi kết quả.");

    public static readonly Error PortalUserInvalid = Error.Validation("loginName",
        "Tài khoản cổng phải là tài khoản loại đối tác (Partner) đang hoạt động.");

    public static readonly Error PortalUserLinked = Error.Conflict("CRM_PORTAL_USER_LINKED", "Tài khoản này đang gắn với một người liên hệ khác.");

    public static readonly Error PortalContactLinked = Error.Conflict("CRM_PORTAL_CONTACT_LINKED", "Người liên hệ đã có tài khoản cổng đang dùng.");

    public static readonly Error PortalAccountRevoked = Error.Conflict("CRM_PORTAL_ACCOUNT_REVOKED", "Tài khoản cổng đã được thu hồi.");

    public static readonly Error PortalNotLinked = Error.Forbidden("CRM_PORTAL_NOT_LINKED",
        "Tài khoản chưa gắn người liên hệ của khách hàng đang hoạt động: liên hệ đơn vị để được cấp quyền cổng.");
}

/// <summary>
/// Tài khoản cổng EXT của người liên hệ (bảng mở rộng – chốt 2026-11-14): tài khoản loại Partner gắn một người liên hệ của khách hàng đang hoạt động;
/// xem hồ sơ của chính tổ chức. Thu hồi = Revoked (lý do), không xóa.
/// </summary>
public sealed partial class ContactPortalAccount
{
    public static ContactPortalAccount Create(Guid companyId, Guid contactId, Guid userId) =>
        new()
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            ContactId = Guard.Required(contactId, "contactId"),
            UserId = Guard.Required(userId, "userId"),
            Status = ContactPortalAccountStatus.Active,
        };

    public bool IsActive => Status == ContactPortalAccountStatus.Active;

    public void Revoke(string reason)
    {
        Guard.Against(!IsActive, CustomerErrors.PortalAccountRevoked);
        Note = Guard.Required(reason, "reason", 1000);
        Status = ContactPortalAccountStatus.Revoked;
    }
}

/// <summary>
/// Đồng ý / từ chối nhận tin chăm sóc theo kênh (bảng mở rộng – chốt 2026-11-14, NĐ 13/2023, NĐ 91/2020): mỗi lần ghi nhận là một dòng mới (giữ lịch
/// sử); trạng thái hiện hành = dòng mới nhất của kênh.
/// </summary>
public sealed partial class ContactConsent
{
    public static ContactConsent Create(Guid companyId, Guid contactId, ContactConsentChannel channel, bool granted, string source, DateTimeOffset at) =>
        new()
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            ContactId = Guard.Required(contactId, "contactId"),
            Channel = channel,
            Status = granted ? ContactConsentStatus.Granted : ContactConsentStatus.Revoked,
            Source = Guard.Required(source, "source", 300),
            RecordedAt = at,
        };
}

/// <summary>Thông tin chăm sóc của người liên hệ (một dòng mỗi người liên hệ): ngày sinh, Zalo user id.</summary>
public sealed partial class ContactDetail
{
    public static ContactDetail Create(Guid companyId, Guid contactId) =>
        new() { CompanyId = Guard.Required(companyId, "companyId"), ContactId = Guard.Required(contactId, "contactId") };

    public void Update(DateOnly? birthDate, string? zaloUserId)
    {
        BirthDate = birthDate;
        ZaloUserId = Guard.Optional(zaloUserId, "zaloUserId", 100)?.Trim();
    }

    /// <summary>Gắn / bỏ gắn người dùng Zalo quan tâm OA (gắn tay hoặc tự khớp số điện thoại – 2026-11-23).</summary>
    public void LinkZalo(string? zaloUserId) => ZaloUserId = Guard.Optional(zaloUserId, "zaloUserId", 100)?.Trim();
}

/// <summary>Điều kiện nhóm khách hàng động (JSON). Mọi điều kiện có giá trị đều phải thỏa (AND); khách hàng luôn là hồ sơ Active.</summary>
public sealed record SegmentDefinition(string? Segment, int? NoInteractionDays, bool? BirthdayThisMonth, bool? HasOpenCareTask)
{
    private static readonly System.Text.Json.JsonSerializerOptions Json = new(System.Text.Json.JsonSerializerDefaults.Web);

    public string ToJson() => System.Text.Json.JsonSerializer.Serialize(this, Json);

    public static SegmentDefinition FromJson(string json) => System.Text.Json.JsonSerializer.Deserialize<SegmentDefinition>(json, Json) ?? new(null, null, null, null);
}

/// <summary>Nhóm khách hàng động (bảng mở rộng – chốt 2026-11-14).</summary>
public sealed partial class CustomerSegmentRule
{
    public static CustomerSegmentRule Create(Guid companyId, string code, string name, SegmentDefinition definition)
    {
        var rule = new CustomerSegmentRule { CompanyId = Guard.Required(companyId, "companyId"), Code = Guard.Required(code, "code", 30).Trim(),
            Status = CustomerSegmentRuleStatus.Active };
        rule.Update(name, definition);
        return rule;
    }

    public void Update(string name, SegmentDefinition definition)
    {
        Guard.Against(definition.NoInteractionDays is < 1 or > 3650, CareErrors.SegmentInvalid);
        Guard.Against(definition is { Segment: null, NoInteractionDays: null, BirthdayThisMonth: null or false, HasOpenCareTask: null }, CareErrors.SegmentEmpty);
        Name = Guard.Required(name, "name", 200);
        Definition = definition.ToJson();
    }

    public SegmentDefinition Parsed => SegmentDefinition.FromJson(Definition);

    public void SetActive(bool active) => Status = active ? CustomerSegmentRuleStatus.Active : CustomerSegmentRuleStatus.Inactive;
}

/// <summary>
/// Chương trình chăm sóc tự động (bảng mở rộng – chốt 2026-11-14). <code>Draft ─trình→ Pending_Approval ─SYS duyệt→ Active ⇄ Paused ; từ chối/trả → Draft</code>
/// Sửa nội dung/điều kiện đưa về Draft (FR-EML-007: nội dung gửi ra ngoài phải được duyệt).
/// </summary>
public sealed partial class CareProgram
{
    private static readonly StateMachine<CareProgramStatus> Transitions = new StateMachine<CareProgramStatus>("CRM_CARE_PROGRAM")
        .Allow(CareProgramStatus.Draft, CareProgramStatus.Pending_Approval)
        .Allow(CareProgramStatus.Pending_Approval, CareProgramStatus.Active, CareProgramStatus.Draft)
        .Allow(CareProgramStatus.Active, CareProgramStatus.Paused, CareProgramStatus.Draft)
        .Allow(CareProgramStatus.Paused, CareProgramStatus.Active, CareProgramStatus.Draft);

    public static CareProgram Create(Guid companyId, string code, string name, CareProgramTrigger trigger, Guid? segmentRuleId, CareProgramChannel channel,
        string? subject, string template, int offsetDays, int? intervalDays, Guid? zaloTemplateId = null)
    {
        var program = new CareProgram { CompanyId = Guard.Required(companyId, "companyId"), Code = Guard.Required(code, "code", 30).Trim(),
            Status = CareProgramStatus.Draft };
        program.Update(name, trigger, segmentRuleId, channel, subject, template, offsetDays, intervalDays, zaloTemplateId);
        return program;
    }

    /// <param name="zaloTemplateId">Mẫu ZBS – bắt buộc với kênh Zalo_Template (tin mẫu qua số điện thoại, tính phí – 2026-11-23); kênh khác bỏ qua.</param>
    public void Update(string name, CareProgramTrigger trigger, Guid? segmentRuleId, CareProgramChannel channel, string? subject, string template, int offsetDays,
        int? intervalDays, Guid? zaloTemplateId = null)
    {
        Guard.Against(trigger == CareProgramTrigger.Segment_Periodic && (segmentRuleId is null || intervalDays is null or < 1 or > 366), CareErrors.PeriodicNeedsSegment);
        Guard.Against(offsetDays is < 0 or > 60, CareErrors.OffsetInvalid);
        Guard.Against(channel is CareProgramChannel.Email or CareProgramChannel.Care_Task && string.IsNullOrWhiteSpace(subject), CareErrors.SubjectRequired);
        Guard.Against(channel == CareProgramChannel.Zalo_Template && zaloTemplateId is null, CareErrors.ZaloTemplateRequired);
        Name = Guard.Required(name, "name", 200);
        Trigger = trigger;
        // Định kỳ: nhóm là đối tượng. Sinh nhật / sau đóng hồ sơ: nhóm (nếu có) là bộ lọc – chỉ thành viên hiện tại của nhóm.
        CustomerSegmentRuleId = segmentRuleId;
        Channel = channel;
        ZaloTemplateId = channel == CareProgramChannel.Zalo_Template ? zaloTemplateId : null;
        Subject = Guard.Optional(subject, "subject", 300);
        MessageTemplate = Guard.Required(template, "messageTemplate", 2000);
        OffsetDays = offsetDays;
        IntervalDays = trigger == CareProgramTrigger.Segment_Periodic ? intervalDays : null;
        if (Status != CareProgramStatus.Draft) Status = Transitions.Move(Status, CareProgramStatus.Draft);
    }

    public bool IsActive => Status == CareProgramStatus.Active;

    public void Submit() => Status = Transitions.Move(Status, CareProgramStatus.Pending_Approval);

    public void Approve() => Status = Transitions.Move(Status, CareProgramStatus.Active);

    public void ReturnToDraft() => Status = Transitions.Move(Status, CareProgramStatus.Draft);

    public void Pause() => Status = Transitions.Move(Status, CareProgramStatus.Paused);

    public void Resume() => Status = Transitions.Move(Status, CareProgramStatus.Active);
}

/// <summary>Một lần chạy chương trình cho một người liên hệ; khóa (chương trình, người liên hệ, khóa lần chạy) duy nhất – không gửi trùng.</summary>
public sealed partial class CareProgramRun
{
    public static CareProgramRun Create(Guid companyId, Guid programId, Guid contactId, string key, DateOnly dueOn) =>
        new()
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            CareProgramId = Guard.Required(programId, "programId"),
            ContactId = Guard.Required(contactId, "contactId"),
            Key = Guard.Required(key, "key", 100),
            DueOn = dueOn,
            Outcome = CareProgramRunOutcome.Scheduled,
        };

    public void Complete(CareProgramRunOutcome outcome, string? detail)
    {
        Outcome = outcome;
        Detail = detail is { Length: > 500 } ? detail[..500] : detail;
    }
}

public static class CareErrors
{
    public static readonly Error SegmentInvalid = Error.Validation("noInteractionDays", "Số ngày chưa tương tác từ 1 đến 3650.");
    public static readonly Error SegmentEmpty = Error.Validation("definition", "Nhóm cần ít nhất một điều kiện.");
    public static readonly Error PeriodicNeedsSegment = Error.Validation("intervalDays", "Chương trình định kỳ cần chọn nhóm khách hàng và chu kỳ 1–366 ngày.");
    public static readonly Error OffsetInvalid = Error.Validation("offsetDays", "Số ngày trước/sau từ 0 đến 60.");
    public static readonly Error SubjectRequired = Error.Validation("subject", "Email và việc chăm sóc cần tiêu đề.");

    public static readonly Error ZaloTemplateRequired = Error.Validation("zaloTemplateId", "Kênh Zalo mẫu (ZBS) cần chọn mẫu tin đã được Zalo duyệt.");

    public static readonly Error ZaloTemplateNotUsable = Error.BusinessRule("CRM_ZALO_TEMPLATE_NOT_USABLE",
        "Mẫu ZBS chưa dùng được (chưa được Zalo duyệt, đã gỡ hoặc chưa đặt cách điền tham số).");

    public static readonly Error ZaloUserLinkedElsewhere = Error.Conflict("CRM_ZALO_USER_LINKED",
        "Zalo user id này đang gắn với người liên hệ khác – bỏ gắn ở người đó trước.");
    public static readonly Error ProgramNotDraft = Error.Conflict("CRM_PROGRAM_NOT_DRAFT", "Chỉ trình chương trình nháp.");
    public static readonly Error SurveyAnswered = Error.Conflict("CRM_SURVEY_ANSWERED", "Khảo sát này đã được trả lời. Cảm ơn anh/chị!");
    public static readonly Error SurveyExpired = Error.Conflict("CRM_SURVEY_EXPIRED", "Khảo sát đã hết hạn trả lời.");
    public static readonly Error SurveyScore = Error.Validation("score", "Điểm hài lòng từ 1 đến 5.");
}

/// <summary>
/// Lời mời khảo sát hài lòng qua đường dẫn công khai (chốt 2026-11-14): mã ngẫu nhiên chỉ có trong đường dẫn, lưu SHA-256; trả lời một lần, trước hạn.
/// </summary>
public sealed partial class SurveyInvitation
{
    public static SurveyInvitation Create(Guid companyId, Guid customerId, Guid contactId, Guid? runId, string tokenHash, DateTimeOffset expiresAt) =>
        new()
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            CustomerId = Guard.Required(customerId, "customerId"),
            ContactId = Guard.Required(contactId, "contactId"),
            CareProgramRunId = runId,
            TokenHash = Guard.Required(tokenHash, "tokenHash", 64),
            ExpiresAt = expiresAt,
            Status = SurveyInvitationStatus.Sent,
        };

    public bool IsOpen(DateTimeOffset now) => Status == SurveyInvitationStatus.Sent && now < ExpiresAt;

    public void Answer(int score, string? comment, DateTimeOffset now)
    {
        Guard.Against(Status == SurveyInvitationStatus.Answered, CareErrors.SurveyAnswered);
        Guard.Against(now >= ExpiresAt, CareErrors.SurveyExpired);
        Guard.Against(score is < 1 or > 5, CareErrors.SurveyScore);
        Score = score;
        Comment = Guard.Optional(comment, "comment", 2000);
        AnsweredAt = now;
        Status = SurveyInvitationStatus.Answered;
    }

    public void LinkInteraction(Guid interactionId) => InteractionId = interactionId;
}
