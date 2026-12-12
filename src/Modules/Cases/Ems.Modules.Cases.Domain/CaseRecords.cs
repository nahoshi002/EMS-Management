using Ems.SharedKernel.Domain;
using Ems.SharedKernel.Results;

namespace Ems.Modules.Cases.Domain;

/// <summary>
/// Hồ sơ yêu cầu/khiếu nại (FR-CASE-001..006, SQ10, AC07 – chốt 2026-11-12).
/// <code>
/// Draft ─gửi/tiếp nhận→ Received ─giao chủ trì→ In_Progress ⇄ Waiting_Info
/// In_Progress ─trình kết quả (SYS)→ Pending_Approval ─duyệt→ Resolved ─đóng→ Closed
/// Pending_Approval ─từ chối/trả/hủy→ In_Progress ; Resolved/Closed ─mở lại (lý do)→ In_Progress
/// </code>
/// Mở lại giữ nguyên hồ sơ và lịch sử (FR-CASE-006).
/// </summary>
public sealed partial class Case
{
    private static readonly StateMachine<CaseStatus> Transitions = new StateMachine<CaseStatus>("CASE")
        .Allow(CaseStatus.Draft, CaseStatus.Received)
        .Allow(CaseStatus.Received, CaseStatus.In_Progress)
        .Allow(CaseStatus.In_Progress, CaseStatus.Waiting_Info, CaseStatus.Pending_Approval)
        .Allow(CaseStatus.Waiting_Info, CaseStatus.In_Progress)
        .Allow(CaseStatus.Pending_Approval, CaseStatus.Resolved, CaseStatus.In_Progress)
        .Allow(CaseStatus.Resolved, CaseStatus.Closed, CaseStatus.In_Progress)
        .Allow(CaseStatus.Closed, CaseStatus.In_Progress);

    public static Case Create(Guid companyId, Guid? customerId, Guid? employeeId, string number, string type, string priority,
        CaseClassification classification)
    {
        Guard.Against(customerId is null == employeeId is null, CaseErrors.RequesterInvalid);
        var item = new Case
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            CustomerId = customerId,
            EmployeeId = employeeId,
            Number = Guard.Required(number, "number", 50),
            Status = CaseStatus.Draft,
        };
        item.Classify(type, priority, classification);
        return item;
    }

    public bool IsDraft => Status == CaseStatus.Draft;

    public bool IsOpen => Status is not (CaseStatus.Draft or CaseStatus.Closed);

    /// <summary>Đang xử lý (đã tiếp nhận, chưa có kết quả được duyệt).</summary>
    public bool IsWorking => Status is CaseStatus.Received or CaseStatus.In_Progress or CaseStatus.Waiting_Info or CaseStatus.Pending_Approval;

    public bool IsRestricted => Classification == CaseClassification.Restricted;

    public void Classify(string type, string priority, CaseClassification classification)
    {
        Guard.Against(Status == CaseStatus.Closed, CaseErrors.CaseClosed);
        Type = Guard.Required(type, "type", 50);
        Priority = Guard.Required(priority, "priority", 30);
        Classification = classification;
    }

    /// <summary>Gửi/tiếp nhận: bắt đầu tính SLA theo chính sách đã chọn (có thể không có chính sách).</summary>
    public void Receive(Guid? policyId)
    {
        Status = Transitions.Move(Status, CaseStatus.Received);
        SLAPolicyId = policyId;
    }

    public void ChangePolicy(Guid? policyId) => SLAPolicyId = policyId;

    /// <summary>Giao chủ trì (đổi chủ trì lưu lý do ở use case – FR-CASE-003). Hồ sơ mới tiếp nhận chuyển sang xử lý.</summary>
    public void Assign(Guid ownerUserId)
    {
        Guard.Against(!IsWorking, CaseErrors.CaseNotWorking);
        OwnerUserId = Guard.Required(ownerUserId, "ownerUserId");
        if (Status == CaseStatus.Received) Status = Transitions.Move(Status, CaseStatus.In_Progress);
    }

    public void RequestInfo() => Status = Transitions.Move(Status, CaseStatus.Waiting_Info);

    public void ContinueWork() => Status = Transitions.Move(Status, CaseStatus.In_Progress);

    public void SubmitResolution()
    {
        Guard.Against(OwnerUserId is null, CaseErrors.OwnerRequired);
        Status = Transitions.Move(Status, CaseStatus.Pending_Approval);
    }

    public void Resolve() => Status = Transitions.Move(Status, CaseStatus.Resolved);

    /// <summary>B4 (rà soát 2026-12-11, SQ00): hồ sơ của khách hàng phát sự kiện Outbox cùng giao dịch đóng – Worker gọi chương trình chăm sóc CRM.</summary>
    public void Close()
    {
        Status = Transitions.Move(Status, CaseStatus.Closed);
        if (CustomerId is { } customer) Raise(new CaseClosedForCustomer(Id, customer));
    }

    public void Reopen()
    {
        Guard.Against(Status is not (CaseStatus.Resolved or CaseStatus.Closed), CaseErrors.CaseNotResolved);
        Status = Transitions.Move(Status, CaseStatus.In_Progress);
    }
}

/// <summary>
/// Sự kiện Outbox khi đóng hồ sơ của khách hàng (B4; chốt 2026-11-14 "hỏi thăm sau khi đóng hồ sơ"): Worker gọi CRM ngoài giao dịch đóng.
/// CRM tự chống trùng theo hồ sơ (khóa CASE:{caseId}), nên đóng lại sau khi mở lại không tạo việc chăm sóc thứ hai.
/// </summary>
public sealed record CaseClosedForCustomer(Guid CaseId, Guid CustomerId) : DomainEvent;

/// <summary>Trao đổi và kết quả xử lý (FR-CASE-005) – bảng chỉ thêm. Ghi chú nội bộ (Internal) không trả cho người gửi.</summary>
public sealed partial class CaseActivity
{
    public static CaseActivity Create(Guid companyId, Guid caseId, CaseActivityType type, CaseActivityVisibility visibility, string content,
        DateTimeOffset occurredAt) =>
        new()
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            CaseId = Guard.Required(caseId, "caseId"),
            Type = type,
            Visibility = visibility,
            Content = Guard.Required(content, "content", int.MaxValue),
            OccurredAt = occurredAt,
        };
}

/// <summary>Người phối hợp (bảng mở rộng, FR-CASE-003). Gỡ = Removed.</summary>
public sealed partial class CaseParticipant
{
    public static CaseParticipant Create(Guid companyId, Guid caseId, Guid userId) =>
        new()
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            CaseId = Guard.Required(caseId, "caseId"),
            UserId = Guard.Required(userId, "userId"),
            Role = CaseParticipantRole.Coordinator,
            Status = CaseParticipantStatus.Active,
        };

    public bool IsActive => Status == CaseParticipantStatus.Active;

    public void Remove()
    {
        Guard.Against(!IsActive, CaseErrors.ParticipantRemoved);
        Status = CaseParticipantStatus.Removed;
    }
}

/// <summary>Liên kết hồ sơ nguồn ở phân hệ gốc (bảng mở rộng, FR-CASE-007). Gỡ = Removed.</summary>
public sealed partial class CaseLink
{
    public static CaseLink Create(Guid companyId, Guid caseId, string sourceType, Guid sourceId, CaseLinkRole role) =>
        new()
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            CaseId = Guard.Required(caseId, "caseId"),
            SourceType = Guard.Required(sourceType, "sourceType", 80),
            SourceId = Guard.Required(sourceId, "sourceId"),
            Role = role,
            Status = CaseLinkStatus.Active,
        };

    public bool IsActive => Status == CaseLinkStatus.Active;

    public void Remove()
    {
        Guard.Against(!IsActive, CaseErrors.LinkRemoved);
        Status = CaseLinkStatus.Removed;
    }
}

/// <summary>Nguyên nhân và mức hài lòng (bảng mở rộng, FR-CASE-008). Ghi sau khi đóng; nhiều lần (mở lại rồi đóng lại) – báo cáo dùng bản mới nhất.</summary>
public sealed partial class CaseFeedback
{
    public static CaseFeedback Create(Guid companyId, Guid caseId, string? causeCategory, int? satisfaction, string? note)
    {
        Guard.Against(satisfaction is < 1 or > 5, CaseErrors.SatisfactionInvalid);
        Guard.Against(causeCategory is null && satisfaction is null && string.IsNullOrWhiteSpace(note), CaseErrors.FeedbackEmpty);
        return new CaseFeedback
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            CaseId = Guard.Required(caseId, "caseId"),
            CauseCategory = Guard.Optional(causeCategory, "causeCategory", 50),
            Satisfaction = satisfaction,
            Note = Guard.Optional(note, "note", 2000),
        };
    }
}

/// <summary>
/// Tệp của hồ sơ (bảng mở rộng – chốt 2026-11-14): văn bản DOC hệ thống tạo thay người tải lên. Tệp người gửi tải lên luôn công khai; tệp nội bộ
/// không trả cho người gửi (FR-CASE-005). Không xóa.
/// </summary>
public sealed partial class CaseAttachment
{
    public static CaseAttachment Create(Guid companyId, Guid caseId, Guid documentVersionId, string fileName, CaseAttachmentVisibility visibility,
        CaseAttachmentOrigin origin)
    {
        Guard.Against(origin == CaseAttachmentOrigin.Requester && visibility != CaseAttachmentVisibility.Public, CaseErrors.RequesterFileInternal);
        return new CaseAttachment
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            CaseId = Guard.Required(caseId, "caseId"),
            DocumentVersionId = Guard.Required(documentVersionId, "documentVersionId"),
            FileName = Guard.Required(fileName, "fileName", 260),
            Visibility = visibility,
            Origin = origin,
        };
    }

    public bool IsPublic => Visibility == CaseAttachmentVisibility.Public;
}

/// <summary>
/// Phiên bản chính sách SLA (NV-09 – chốt 2026-11-12): phút phản hồi/giải quyết theo phút làm việc, lịch (JSON), trạng thái được dừng (JSON).
/// Chỉ sửa khi phiên bản còn nháp (<see cref="SLAPolicyState"/>); sửa sau duyệt = phiên bản mới cùng mã.
/// </summary>
public sealed partial class SLAPolicy
{
    public static SLAPolicy Create(Guid companyId, string code, int versionNumber, int responseMinutes, int resolutionMinutes, string calendarJson,
        string pauseStatesJson)
    {
        var policy = new SLAPolicy
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            Code = Guard.Required(code, "code", 30),
            VersionNumber = versionNumber,
        };
        policy.Set(responseMinutes, resolutionMinutes, calendarJson, pauseStatesJson);
        return policy;
    }

    public void Set(int responseMinutes, int resolutionMinutes, string calendarJson, string pauseStatesJson)
    {
        Guard.Against(responseMinutes <= 0 || resolutionMinutes <= 0, CaseErrors.MinutesInvalid);
        Guard.Against(resolutionMinutes < responseMinutes, CaseErrors.MinutesInvalid);
        var calendar = SlaCalendar.Parse(calendarJson);
        if (calendar.IsFailure) throw new DomainException(calendar.Error);
        if (SlaPauseStates.Parse(pauseStatesJson).IsFailure) throw new DomainException(CaseErrors.PauseStatesInvalid);
        ResponseMinutes = responseMinutes;
        ResolutionMinutes = resolutionMinutes;
        CalendarDefinition = calendarJson.Trim();
        PauseStates = pauseStatesJson.Trim();
    }

    public SlaCalendar Calendar => SlaCalendar.Parse(CalendarDefinition).Value;

    public bool AllowsPause(CaseStatus status) => SlaPauseStates.Parse(PauseStates).Value.Contains(status);
}

/// <summary>Trạng thái phiên bản chính sách (bảng mở rộng): Draft → SYS → Active; bản Active cũ của cùng mã → Retired.</summary>
public sealed partial class SLAPolicyState
{
    public static SLAPolicyState Create(Guid companyId, Guid policyId) =>
        new()
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            SLAPolicyId = Guard.Required(policyId, "policyId"),
            Status = SLAPolicyStateStatus.Draft,
        };

    public bool IsDraft => Status == SLAPolicyStateStatus.Draft;

    public void Activate(DateTimeOffset at)
    {
        Guard.Against(!IsDraft, CaseErrors.PolicyNotDraft);
        Status = SLAPolicyStateStatus.Active;
        ApprovedAt = at;
    }

    public void Retire()
    {
        Guard.Against(Status != SLAPolicyStateStatus.Active, CaseErrors.PolicyNotDraft);
        Status = SLAPolicyStateStatus.Retired;
    }
}

/// <summary>Sự kiện tính/dừng thời hạn (BR-CASE-01, NV-09) – bảng chỉ thêm, không sửa lịch sử.</summary>
public sealed partial class SLAEvent
{
    public static SLAEvent Create(Guid companyId, Guid caseId, Guid policyId, SLAEventType type, DateTimeOffset occurredAt, string? reason)
    {
        Guard.Against(type == SLAEventType.Paused && string.IsNullOrWhiteSpace(reason), CaseErrors.PauseReasonRequired);
        return new SLAEvent
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            CaseId = Guard.Required(caseId, "caseId"),
            SLAPolicyId = Guard.Required(policyId, "policyId"),
            Type = type,
            OccurredAt = occurredAt,
            Reason = Guard.Optional(reason, "reason", 1000),
        };
    }
}

public static class CaseErrors
{
    public static readonly Error RequesterInvalid = Error.Validation("requester",
        "Hồ sơ có đúng một người gửi: nhân viên (nội bộ) hoặc khách hàng (bên ngoài).");

    public static readonly Error CaseClosed = Error.Conflict("CASE_CLOSED", "Hồ sơ đã đóng: mở lại có lý do trước khi thay đổi (FR-CASE-006).");

    public static readonly Error CaseNotWorking = Error.Conflict("CASE_NOT_WORKING", "Hồ sơ không ở giai đoạn xử lý.");

    public static readonly Error CaseNotResolved = Error.Conflict("CASE_NOT_RESOLVED", "Chỉ đóng/mở lại hồ sơ có kết quả đã được duyệt hoặc đã đóng.");

    public static readonly Error CaseNotDraft = Error.Conflict("CASE_NOT_DRAFT", "Hồ sơ đã gửi: người gửi chỉ gửi bổ sung, không sửa nội dung đã gửi.");

    public static readonly Error OwnerRequired = Error.BusinessRule("CASE_OWNER_REQUIRED", "Hồ sơ chưa có chủ trì.");

    public static readonly Error ReasonRequired = Error.Validation("reason", "Đổi chủ trì, đổi mức ưu tiên/phân loại và mở lại phải ghi lý do (FR-CASE-003/004/006).");

    public static readonly Error RequesterCannotDecide = Error.Forbidden("CASE_REQUESTER_CANNOT_DECIDE",
        "Người gửi không tự thay kết luận xử lý hồ sơ của mình (FR-CASE-003).");

    public static readonly Error NotRequester = Error.Forbidden("CASE_NOT_REQUESTER", "Chỉ người gửi hồ sơ gửi bổ sung.");

    public static readonly Error ParticipantRemoved = Error.Conflict("CASE_PARTICIPANT_REMOVED", "Người phối hợp đã được gỡ.");

    public static readonly Error ParticipantExists = Error.Conflict("CASE_PARTICIPANT_EXISTS", "Người này đã tham gia hồ sơ.");

    public static readonly Error LinkRemoved = Error.Conflict("CASE_LINK_REMOVED", "Liên kết đã được gỡ.");

    public static readonly Error LinkExists = Error.Conflict("CASE_LINK_EXISTS", "Hồ sơ đã liên kết nguồn này.");

    public static Error SourceAlreadyOpen(string caseNumber) => Error.Conflict("CASE_SOURCE_ALREADY_OPEN",
        Texts.F("Yêu cầu nguồn đã là nguồn phát sinh của hồ sơ {0} chưa đóng: không lập hai hồ sơ tính SLA cho một yêu cầu (FR-CASE-007).", caseNumber));

    public static Error SourceTypeNotSupported(string type) => Error.Validation("sourceType", Texts.F("Loại hồ sơ nguồn '{0}' chưa được hỗ trợ liên kết.", type));

    public static readonly Error SatisfactionInvalid = Error.Validation("satisfaction", "Mức hài lòng từ 1 đến 5.");

    public static readonly Error FeedbackEmpty = Error.Validation("feedback", "Ghi nhóm nguyên nhân, mức hài lòng hoặc nhận xét.");

    public static readonly Error MinutesInvalid = Error.Validation("minutes", "Thời hạn phản hồi/giải quyết phải dương, giải quyết không ngắn hơn phản hồi.");

    public static Error CalendarInvalid(string detail) => Error.Validation("calendarDefinition", Texts.F("Lịch làm việc không hợp lệ: {0}", detail));

    public static readonly Error PauseStatesInvalid = Error.Validation("pauseStates", "Trạng thái được dừng: mảng JSON tên trạng thái hồ sơ, vd [\"Waiting_Info\"].");

    public static readonly Error PauseReasonRequired = Error.Validation("reason", "Dừng SLA phải có lý do hợp lệ (FR-CASE-004).");

    public static readonly Error PolicyNotDraft = Error.Conflict("CASE_POLICY_NOT_DRAFT",
        "Chính sách SLA đã duyệt: không sửa, lập phiên bản mới (BR-CASE-01).");

    public static readonly Error PolicyPendingExists = Error.Conflict("CASE_POLICY_PENDING_EXISTS", "Mã chính sách đã có phiên bản nháp.");

    public static Error TypeNotConfigured(string value) => Error.Validation("type", Texts.F("Loại hồ sơ '{0}' không có trong danh mục cấu hình Case:Types.", value));

    public static Error PriorityNotConfigured(string value) => Error.Validation("priority",
        Texts.F("Mức ưu tiên '{0}' không có trong danh mục cấu hình Case:Priorities.", value));

    public static Error CauseNotConfigured(string value) => Error.Validation("causeCategory",
        Texts.F("Nhóm nguyên nhân '{0}' không có trong danh mục cấu hình Case:CauseCategories.", value));

    public static readonly Error CustomerNotActive = Error.BusinessRule("CASE_CUSTOMER_NOT_ACTIVE", "Khách hàng chưa được duyệt hoặc đã ngừng.");

    public static readonly Error NoLinkedEmployee = Error.BusinessRule("CASE_NO_LINKED_EMPLOYEE",
        "Tài khoản chưa gắn hồ sơ nhân viên: không gửi hồ sơ nội bộ được.");

    public static readonly Error UserNotActive = Error.Validation("userId", "Người được giao phải là tài khoản đang hoạt động.");

    public static readonly Error RequesterFileInternal = Error.Validation("visibility", "Tệp người gửi tải lên luôn công khai trong hồ sơ.");

    public static readonly Error PortalNotLinked = Error.Forbidden("CASE_PORTAL_NOT_LINKED",
        "Tài khoản chưa gắn người liên hệ của khách hàng đang hoạt động: liên hệ đơn vị để được cấp quyền cổng.");

    public static readonly Error PortalCaseNotOpen = Error.Conflict("CASE_PORTAL_NOT_OPEN", "Hồ sơ đã đóng: không gửi thêm trao đổi hoặc tệp.");

    public static readonly Error PortalPriorityMissing = Error.BusinessRule("CASE_PORTAL_PRIORITY_MISSING",
        "Chưa cấu hình mức ưu tiên (Case:Priorities) để nhận hồ sơ từ cổng.");

    public static readonly Error NotReceivable = Error.Forbidden("CASE_NOT_RECEIVABLE",
        "Chỉ người lập gửi hồ sơ nháp của mình; hồ sơ khách hàng gửi qua cổng do người có quyền ghi nhận hồ sơ bên ngoài tiếp nhận.");
}
