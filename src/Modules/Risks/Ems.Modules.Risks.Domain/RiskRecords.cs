using Ems.SharedKernel.Domain;
using Ems.SharedKernel.Results;

namespace Ems.Modules.Risks.Domain;

/// <summary>
/// Rủi ro (FR-RSK-001..003, AC15, BR-RSK-01 – chốt 2026-11-12).
/// <code>
/// Identified ─đánh giá→ Assessed ─trình quyết định (API-RSK-05, SYS)→ Pending_Decision
/// Pending_Decision ─duyệt Accept→ Monitoring ; ─duyệt Treat→ Treating ; ─từ chối/trả→ Assessed (hoặc Treating nếu đang có hành động)
/// Treating ─trình thêm hành động→ Pending_Decision ; Treating ─đánh giá còn lại + lịch theo dõi→ Monitoring
/// Monitoring ─đánh giá lại→ Assessed (chu kỳ mới) ; Identified/Assessed/Monitoring ─đóng (lý do)→ Closed
/// </code>
/// </summary>
public sealed partial class Risk
{
    private static readonly StateMachine<RiskStatus> Transitions = new StateMachine<RiskStatus>("RSK")
        .Allow(RiskStatus.Identified, RiskStatus.Assessed, RiskStatus.Closed)
        .Allow(RiskStatus.Assessed, RiskStatus.Pending_Decision, RiskStatus.Closed)
        .Allow(RiskStatus.Pending_Decision, RiskStatus.Monitoring, RiskStatus.Treating, RiskStatus.Assessed)
        .Allow(RiskStatus.Treating, RiskStatus.Pending_Decision, RiskStatus.Monitoring)
        .Allow(RiskStatus.Monitoring, RiskStatus.Assessed, RiskStatus.Closed);

    public static Risk Create(Guid companyId, string code, string name, Guid ownerUserId, RiskContent content)
    {
        var risk = new Risk
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            Code = Guard.Required(code, "code", 30),
            Status = RiskStatus.Identified,
        };
        risk.Set(name, ownerUserId, content);
        return risk;
    }

    public void Update(string name, Guid ownerUserId, RiskContent content)
    {
        Guard.Against(Status is RiskStatus.Closed or RiskStatus.Pending_Decision, RiskErrors.RiskLocked);
        Set(name, ownerUserId, content);
    }

    private void Set(string name, Guid ownerUserId, RiskContent content)
    {
        Name = Guard.Required(name, "name", 300);
        OwnerUserId = Guard.Required(ownerUserId, "ownerUserId");
        Context = content.ToJson();
    }

    public RiskContent Content => RiskContent.Parse(Context);

    public bool IsClosed => Status == RiskStatus.Closed;

    /// <summary>Ghi nhận một lần đánh giá: lần đầu hoặc đánh giá lại khi đang theo dõi mở chu kỳ mới; đang xử lý giữ nguyên.</summary>
    public void Assessed()
    {
        Guard.Against(Status is RiskStatus.Closed or RiskStatus.Pending_Decision, RiskErrors.RiskLocked);
        if (Status is RiskStatus.Identified or RiskStatus.Monitoring) Status = Transitions.Move(Status, RiskStatus.Assessed);
    }

    public void SubmitDecision(RiskReviewDecision decision)
    {
        // Chấp nhận chỉ từ Assessed; đang xử lý chỉ trình bổ sung hành động (Treat).
        Guard.Against(Status == RiskStatus.Identified, RiskErrors.NotAssessed);
        Guard.Against(decision == RiskReviewDecision.Accept && Status != RiskStatus.Assessed, RiskErrors.WrongStatus);
        Guard.Against(decision == RiskReviewDecision.Treat && Status is not (RiskStatus.Assessed or RiskStatus.Treating), RiskErrors.WrongStatus);
        Status = Transitions.Move(Status, RiskStatus.Pending_Decision);
    }

    public void DecisionApproved(RiskReviewDecision decision) =>
        Status = Transitions.Move(Status, decision == RiskReviewDecision.Accept ? RiskStatus.Monitoring : RiskStatus.Treating);

    public void DecisionReturned(bool hasActiveActions) =>
        Status = Transitions.Move(Status, hasActiveActions ? RiskStatus.Treating : RiskStatus.Assessed);

    public void FollowUp()
    {
        Guard.Against(Status != RiskStatus.Treating, RiskErrors.WrongStatus);
        Status = Transitions.Move(Status, RiskStatus.Monitoring);
    }

    /// <summary>
    /// Đóng rủi ro. C12 (chốt 2026-12-12, AC15 hình thoi "Vượt ngưỡng chấp nhận"): lần đánh giá gần nhất vượt ngưỡng → chỉ đóng khi đã có quyết định
    /// được duyệt cho chu kỳ hiện tại, tức đang theo dõi (Monitoring chỉ tới được qua quyết định Accept/Treat đã duyệt). Từ Identified/Assessed bị chặn.
    /// </summary>
    public void Close(bool aboveThreshold, bool hasApprovedDecision)
    {
        Guard.Against(!Transitions.CanMove(Status, RiskStatus.Closed), RiskErrors.WrongStatus);
        Guard.Against(aboveThreshold && (Status != RiskStatus.Monitoring || !hasApprovedDecision), RiskErrors.ApprovedDecisionRequired);
        Status = RiskStatus.Closed;
    }
}

/// <summary>Đánh giá theo phiên bản tiêu chí (FR-RSK-002) – bảng chỉ thêm. Mức (theo thang tại lúc đánh giá) lưu lại, không tính lại khi sửa thang.</summary>
public sealed partial class RiskAssessment
{
    public static RiskAssessment Create(Guid companyId, Guid riskId, string criteriaVersion, int likelihood, int impact, string level,
        DateTimeOffset assessedAt) =>
        new()
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            RiskId = Guard.Required(riskId, "riskId"),
            CriteriaVersion = Guard.Required(criteriaVersion, "criteriaVersion", 50),
            Likelihood = likelihood,
            Impact = impact,
            ResidualLevel = Guard.Required(level, "level", 50),
            AssessedAt = assessedAt,
        };
}

/// <summary>Quyết định chấp nhận/xử lý (SYS) hoặc kết luận theo dõi sau xử lý (bảng mở rộng, FR-RSK-003, AC15).</summary>
public sealed partial class RiskReview
{
    public static RiskReview Create(Guid companyId, Guid riskId, Guid assessmentId, RiskReviewDecision decision, string? note, DateOnly? nextReviewDate)
    {
        Guard.Against(decision != RiskReviewDecision.Treat && nextReviewDate is null, RiskErrors.NextReviewRequired);
        return new RiskReview
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            RiskId = Guard.Required(riskId, "riskId"),
            RiskAssessmentId = Guard.Required(assessmentId, "assessmentId"),
            Decision = decision,
            Note = Guard.Optional(note, "note", 2000),
            NextReviewDate = nextReviewDate,
            Status = decision == RiskReviewDecision.Follow_Up ? RiskReviewStatus.Recorded : RiskReviewStatus.Submitted,
        };
    }

    public bool IsPending => Status == RiskReviewStatus.Submitted;

    public void Approve(DateTimeOffset at)
    {
        Guard.Against(!IsPending, RiskErrors.WrongStatus);
        Status = RiskReviewStatus.Approved;
        DecidedAt = at;
    }

    public void Reject(DateTimeOffset at)
    {
        Guard.Against(!IsPending, RiskErrors.WrongStatus);
        Status = RiskReviewStatus.Rejected;
        DecidedAt = at;
    }

    public void Recorded(DateTimeOffset at) => DecidedAt = at;
}

/// <summary>Liên kết quy trình/thiết bị/dự án/đơn vị (bảng mở rộng, FR-RSK-001). Gỡ = Removed.</summary>
public sealed partial class RiskLink
{
    public static RiskLink Create(Guid companyId, Guid riskId, string sourceType, Guid sourceId) =>
        new()
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            RiskId = Guard.Required(riskId, "riskId"),
            SourceType = Guard.Required(sourceType, "sourceType", 80),
            SourceId = Guard.Required(sourceId, "sourceId"),
            Status = RiskLinkStatus.Active,
        };

    public void Remove()
    {
        Guard.Against(Status != RiskLinkStatus.Active, RiskErrors.LinkRemoved);
        Status = RiskLinkStatus.Removed;
    }
}

/// <summary>Liên kết nhiều–nhiều rủi ro – sự cố (bảng mở rộng, NV-07, FR-RSK-004). Gỡ = Removed.</summary>
public sealed partial class RiskIncident
{
    public static RiskIncident Create(Guid companyId, Guid riskId, Guid incidentId) =>
        new()
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            RiskId = Guard.Required(riskId, "riskId"),
            IncidentId = Guard.Required(incidentId, "incidentId"),
            Status = RiskIncidentStatus.Active,
        };

    public void Remove()
    {
        Guard.Against(Status != RiskIncidentStatus.Active, RiskErrors.LinkRemoved);
        Status = RiskIncidentStatus.Removed;
    }
}

/// <summary>
/// Sự cố đã xảy ra (FR-RSK-004/005, BR-RSK-01 – chốt 2026-11-12).
/// <code>
/// Reported ─điều tra→ Investigating ─trình phân tích→ Pending_Confirmation ─xác nhận (người khác)→ Resolved ─đóng→ Closed
/// Pending_Confirmation ─trả lại (lý do)→ Investigating ; Reported ─hủy (lý do)→ Cancelled
/// </code>
/// </summary>
public sealed partial class Incident
{
    private static readonly StateMachine<IncidentStatus> Transitions = new StateMachine<IncidentStatus>("RSK_INCIDENT")
        .Allow(IncidentStatus.Reported, IncidentStatus.Investigating, IncidentStatus.Pending_Confirmation, IncidentStatus.Cancelled)
        .Allow(IncidentStatus.Investigating, IncidentStatus.Pending_Confirmation)
        .Allow(IncidentStatus.Pending_Confirmation, IncidentStatus.Resolved, IncidentStatus.Investigating)
        .Allow(IncidentStatus.Resolved, IncidentStatus.Closed);

    public static Incident Create(Guid companyId, Guid? equipmentId, Guid? caseId, DateTimeOffset occurredAt, IncidentContent content)
    {
        var incident = new Incident
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            EquipmentId = equipmentId,
            CaseId = caseId,
            Status = IncidentStatus.Reported,
        };
        incident.Describe(occurredAt, content);
        return incident;
    }

    public bool IsOpenForAnalysis => Status is IncidentStatus.Reported or IncidentStatus.Investigating;

    public void Describe(DateTimeOffset occurredAt, IncidentContent content)
    {
        Guard.Against(!IsOpenForAnalysis, RiskErrors.IncidentLocked);
        OccurredAt = occurredAt;
        Description = content.ToJson();
    }

    public IncidentContent Content => IncidentContent.Parse(Description);

    public IncidentAnalysis? Analysis => RootCause is null ? null : IncidentAnalysis.Parse(RootCause);

    public void Investigate() => Status = Transitions.Move(Status, IncidentStatus.Investigating);

    public void SubmitAnalysis(IncidentAnalysis analysis)
    {
        Guard.Against(!IsOpenForAnalysis, RiskErrors.IncidentLocked);
        RootCause = analysis.ToJson();
        Status = Transitions.Move(Status, IncidentStatus.Pending_Confirmation);
    }

    public void Confirm() => Status = Transitions.Move(Status, IncidentStatus.Resolved);

    public void ReturnAnalysis() => Status = Transitions.Move(Status, IncidentStatus.Investigating);

    public void Close() => Status = Transitions.Move(Status, IncidentStatus.Closed);

    public void Cancel() => Status = Transitions.Move(Status, IncidentStatus.Cancelled);
}

/// <summary>
/// Hành động khắc phục/phòng ngừa (FR-RSK-003/006, BR-RSK-01, AC15 – chốt 2026-11-12).
/// <code>
/// Draft ─trình (quyết định xử lý rủi ro hoặc SYS riêng)→ Pending_Approval ─duyệt→ Open ─bắt đầu→ In_Progress ─hoàn thành (bằng chứng)→ Completed
/// Completed ─kiểm tra hiệu quả: đạt→ Closed ; chưa đạt (hạn mới)→ In_Progress ; Pending_Approval ─từ chối/trả→ Draft
/// Draft/Open/In_Progress ─hủy (lý do)→ Cancelled
/// </code>
/// Hoàn thành công việc dự án liên kết không tự đóng hành động (AC15).
/// </summary>
public sealed partial class CorrectiveAction
{
    private static readonly StateMachine<CorrectiveActionStatus> Transitions = new StateMachine<CorrectiveActionStatus>("RSK_ACTION")
        .Allow(CorrectiveActionStatus.Draft, CorrectiveActionStatus.Pending_Approval, CorrectiveActionStatus.Cancelled)
        .Allow(CorrectiveActionStatus.Pending_Approval, CorrectiveActionStatus.Open, CorrectiveActionStatus.Draft)
        .Allow(CorrectiveActionStatus.Open, CorrectiveActionStatus.In_Progress, CorrectiveActionStatus.Completed, CorrectiveActionStatus.Cancelled)
        .Allow(CorrectiveActionStatus.In_Progress, CorrectiveActionStatus.Completed, CorrectiveActionStatus.Cancelled)
        .Allow(CorrectiveActionStatus.Completed, CorrectiveActionStatus.Closed, CorrectiveActionStatus.In_Progress);

    public static CorrectiveAction Create(Guid companyId, Guid? riskId, Guid? incidentId, Guid? projectTaskId, Guid ownerUserId, DateOnly dueDate)
    {
        Guard.Against(riskId is null && incidentId is null, RiskErrors.ActionSourceRequired);
        var action = new CorrectiveAction
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            RiskId = riskId,
            IncidentId = incidentId,
            Status = CorrectiveActionStatus.Draft,
        };
        action.Plan(projectTaskId, ownerUserId, dueDate);
        return action;
    }

    public bool IsDraft => Status == CorrectiveActionStatus.Draft;

    /// <summary>Đã duyệt, chưa kết thúc (đang thực hiện hoặc chờ kiểm tra hiệu quả).</summary>
    public bool IsActive => Status is CorrectiveActionStatus.Open or CorrectiveActionStatus.In_Progress or CorrectiveActionStatus.Completed;

    public bool IsFinished => Status is CorrectiveActionStatus.Closed or CorrectiveActionStatus.Cancelled;

    public bool IsOverdue(DateOnly today) => Status is CorrectiveActionStatus.Open or CorrectiveActionStatus.In_Progress && DueDate < today;

    public void Plan(Guid? projectTaskId, Guid ownerUserId, DateOnly dueDate)
    {
        Guard.Against(!IsDraft, RiskErrors.ActionNotDraft);
        ProjectTaskId = projectTaskId;
        OwnerUserId = Guard.Required(ownerUserId, "ownerUserId");
        DueDate = dueDate;
    }

    public void Submit() => Status = Transitions.Move(Status, CorrectiveActionStatus.Pending_Approval);

    public void Approve() => Status = Transitions.Move(Status, CorrectiveActionStatus.Open);

    public void ReturnToDraft() => Status = Transitions.Move(Status, CorrectiveActionStatus.Draft);

    public void Start() => Status = Transitions.Move(Status, CorrectiveActionStatus.In_Progress);

    public void Complete() => Status = Transitions.Move(Status, CorrectiveActionStatus.Completed);

    /// <summary>FR-RSK-006: đạt → Closed; chưa đạt → thực hiện lại với hạn mới. Kết quả lần kiểm tra gần nhất lưu ở Effectiveness_Result.</summary>
    public void Verify(bool effective, string result, DateOnly? newDueDate)
    {
        Guard.Against(Status != CorrectiveActionStatus.Completed, RiskErrors.ActionNotCompleted);
        EffectivenessResult = Guard.Required(result, "result", int.MaxValue);
        if (effective)
        {
            Status = Transitions.Move(Status, CorrectiveActionStatus.Closed);
            return;
        }
        Guard.Against(newDueDate is null, RiskErrors.NewDueRequired);
        DueDate = newDueDate!.Value;
        Status = Transitions.Move(Status, CorrectiveActionStatus.In_Progress);
    }

    public void Reschedule(DateOnly dueDate)
    {
        Guard.Against(Status is not (CorrectiveActionStatus.Open or CorrectiveActionStatus.In_Progress), RiskErrors.WrongStatus);
        DueDate = dueDate;
    }

    public void Cancel() => Status = Transitions.Move(Status, CorrectiveActionStatus.Cancelled);
}

/// <summary>Nội dung, chi phí, báo cáo hoàn thành của hành động (bảng mở rộng 1–1, FR-RSK-003). Không liên thông FIN.</summary>
public sealed partial class CorrectiveActionDetail
{
    public static CorrectiveActionDetail Create(Guid companyId, Guid actionId, string title, string description, decimal? estimatedCost, string? currencyCode)
    {
        var detail = new CorrectiveActionDetail
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            CorrectiveActionId = Guard.Required(actionId, "actionId"),
        };
        detail.Set(title, description, estimatedCost, currencyCode);
        return detail;
    }

    public void Set(string title, string description, decimal? estimatedCost, string? currencyCode)
    {
        CheckCost(estimatedCost, currencyCode ?? CurrencyCode);
        Title = Guard.Required(title, "title", 300);
        Description = Guard.Required(description, "description", int.MaxValue);
        EstimatedCost = estimatedCost;
        CurrencyCode = NormalizeCurrency(currencyCode);
    }

    public void ApprovedBy(Guid reviewId) => RiskReviewId = reviewId;

    public void Completed(string note, decimal? actualCost, string? currencyCode)
    {
        var currency = NormalizeCurrency(currencyCode) ?? CurrencyCode;
        CheckCost(actualCost, currency);
        Guard.Against(actualCost is not null && CurrencyCode is not null && currency != CurrencyCode, RiskErrors.CurrencyMismatch);
        CompletionNote = Guard.Required(note, "note", 2000);
        ActualCost = actualCost;
        CurrencyCode = currency;
    }

    private static void CheckCost(decimal? cost, string? currency)
    {
        Guard.Against(cost is < 0, RiskErrors.CostInvalid);
        Guard.Against(cost is not null && string.IsNullOrWhiteSpace(currency), RiskErrors.CurrencyRequired);
    }

    private static string? NormalizeCurrency(string? code)
    {
        if (string.IsNullOrWhiteSpace(code)) return null;
        var value = code.Trim().ToUpperInvariant();
        Guard.Against(value.Length != 3 || !value.All(char.IsAsciiLetterUpper), RiskErrors.CurrencyRequired);
        return value;
    }
}

public static class RiskErrors
{
    public static readonly Error RiskLocked = Error.Conflict("RSK_RISK_LOCKED", "Rủi ro đã đóng hoặc đang chờ duyệt quyết định: không sửa, không đánh giá.");

    public static readonly Error WrongStatus = Error.Conflict("RSK_WRONG_STATUS", "Thao tác không phù hợp với trạng thái hiện tại.");

    public static readonly Error NotAssessed = Error.Conflict("RSK_NOT_ASSESSED", "Rủi ro chưa được đánh giá theo tiêu chí (AC15).");

    public static readonly Error NextReviewRequired = Error.Validation("nextReviewDate",
        "Chấp nhận rủi ro và kết luận theo dõi phải có ngày xem lại kế tiếp (AC15).");

    public static readonly Error NextReviewInPast = Error.Validation("nextReviewDate", "Ngày xem lại phải từ hôm nay trở đi.");

    public static readonly Error NoDraftActions = Error.BusinessRule("RSK_NO_DRAFT_ACTIONS",
        "Quyết định xử lý phải kèm ít nhất một hành động khắc phục nháp của rủi ro (FR-RSK-003).");

    public static readonly Error ActionsStillOpen = Error.Conflict("RSK_ACTIONS_STILL_OPEN",
        "Rủi ro còn hành động khắc phục chưa kết thúc (nháp, chờ duyệt, đang thực hiện hoặc chờ kiểm tra hiệu quả).");

    public static readonly Error ApprovedDecisionRequired = Error.BusinessRule("RSK_APPROVED_DECISION_REQUIRED",
        "Rủi ro vượt ngưỡng chấp nhận chỉ đóng được sau khi có quyết định đã duyệt (AC15, chốt 2026-12-12).");

    public static readonly Error NoEffectiveAction = Error.BusinessRule("RSK_NO_EFFECTIVE_ACTION",
        "Chưa có hành động nào được kiểm tra đạt hiệu quả (AC15).");

    public static readonly Error ResidualAssessmentRequired = Error.BusinessRule("RSK_RESIDUAL_ASSESSMENT_REQUIRED",
        "Đánh giá rủi ro còn lại sau khi hành động cuối cùng kết thúc trước khi chuyển theo dõi (AC15).");

    public static readonly Error CriteriaNotConfigured = Error.BusinessRule("RSK_CRITERIA_NOT_CONFIGURED",
        "Chưa cấu hình bộ tiêu chí đánh giá hiện hành (Risk:Criteria – FR-RSK-002).");

    public static Error ScoreOutOfScale(string field, int max) => Error.Validation(field, Texts.F("Điểm phải từ 1 đến {0} theo thang của phiên bản tiêu chí.", max));

    public static readonly Error LinkRemoved = Error.Conflict("RSK_LINK_REMOVED", "Liên kết đã được gỡ.");

    public static readonly Error LinkExists = Error.Conflict("RSK_LINK_EXISTS", "Đã có liên kết này.");

    public static Error SourceTypeNotSupported(string type) => Error.Validation("sourceType",
        Texts.F("Loại liên kết '{0}' không hỗ trợ: Equipment, Project, Department, Workflow_Definition (FR-RSK-001).", type));

    public static readonly Error ContentRequired = Error.Validation("content", "Ghi đủ bối cảnh, nguyên nhân và hậu quả của rủi ro (FR-RSK-001).");

    public static readonly Error IncidentContentRequired = Error.Validation("content",
        "Ghi đủ sự việc, ảnh hưởng và phản ứng ban đầu của sự cố (FR-RSK-004).");

    public static readonly Error AnalysisRequired = Error.Validation("analysis", "Ghi nguyên nhân gốc và kết luận phân tích (FR-RSK-005).");

    public static readonly Error OccurredInFuture = Error.Validation("occurredAt", "Thời điểm xảy ra không được ở tương lai (sự cố là việc đã xảy ra – BR-RSK-01).");

    public static readonly Error IncidentLocked = Error.Conflict("RSK_INCIDENT_LOCKED", "Sự cố đã trình phân tích hoặc đã kết thúc: không sửa nội dung.");

    public static readonly Error EvidenceRequired = Error.BusinessRule("RSK_EVIDENCE_REQUIRED",
        "Cần ít nhất một văn bản bằng chứng (DOC) liên kết trước khi trình/hoàn thành (FR-RSK-005/006, BR-RSK-01).");

    public static readonly Error SelfConfirm = Error.Forbidden("RSK_SELF_CONFIRM", "Người ghi phân tích không tự xác nhận phân tích của mình (FR-RSK-005).");

    public static readonly Error SelfVerify = Error.Forbidden("RSK_SELF_VERIFY", "Chủ trì hành động không tự kiểm tra hiệu quả (chốt 2026-11-12).");

    public static readonly Error ReasonRequired = Error.Validation("reason", "Ghi lý do.");

    public static readonly Error CaseNotWorking = Error.Conflict("RSK_CASE_NOT_WORKING",
        "Chỉ lập sự cố từ hồ sơ khiếu nại đang xử lý (SQ10).");

    public static readonly Error ActionSourceRequired = Error.Validation("source", "Hành động phải gắn với rủi ro hoặc sự cố (FR-RSK-003/006).");

    public static readonly Error ActionNotDraft = Error.Conflict("RSK_ACTION_NOT_DRAFT", "Hành động đã trình duyệt: không sửa kế hoạch.");

    public static readonly Error ActionViaRiskDecision = Error.Conflict("RSK_ACTION_VIA_RISK_DECISION",
        "Hành động gắn rủi ro được duyệt cùng quyết định xử lý của rủi ro (POST /Risk/{id}/Submit).");

    public static readonly Error ActionNotCompleted = Error.Conflict("RSK_ACTION_NOT_COMPLETED",
        "Chỉ kiểm tra hiệu quả hành động đã báo hoàn thành; không đóng trực tiếp (FR-RSK-006).");

    public static readonly Error NewDueRequired = Error.Validation("newDueDate", "Hành động chưa đạt phải có hạn thực hiện lại.");

    public static readonly Error DueInPast = Error.Validation("dueDate", "Hạn phải từ hôm nay trở đi.");

    public static readonly Error NotActionOwner = Error.Forbidden("RSK_NOT_ACTION_OWNER", "Chỉ chủ trì hành động bắt đầu/báo hoàn thành.");

    public static readonly Error CostInvalid = Error.Validation("cost", "Chi phí không âm.");

    public static readonly Error CurrencyRequired = Error.Validation("currencyCode", "Chi phí phải kèm mã tiền tệ 3 chữ cái.");

    public static readonly Error CurrencyMismatch = Error.Validation("currencyCode", "Chi phí thực tế cùng tiền tệ với chi phí dự kiến (không quy đổi – BR-FIN-02).");

    public static readonly Error UserNotActive = Error.Validation("ownerUserId", "Người được giao phải là tài khoản đang hoạt động.");

    public static readonly Error ProjectNotActive = Error.BusinessRule("RSK_PROJECT_NOT_ACTIVE",
        "Công việc thuộc dự án chưa thực hiện hoặc đã kết thúc, hoặc công việc đã đóng.");
}
