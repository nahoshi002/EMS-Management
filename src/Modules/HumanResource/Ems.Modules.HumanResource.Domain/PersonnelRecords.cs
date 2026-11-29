using System.Text.Json;
using Ems.SharedKernel.Domain;
using Ems.SharedKernel.Results;

namespace Ems.Modules.HumanResource.Domain;

/// <summary>
/// Hợp đồng lao động và phụ lục (FR-HR-003, SQ01 – chốt 2026-11-12).
/// <code>
/// Draft ─trình SYS (cần văn bản ký)→ Pending_Approval ─duyệt→ Active ─chấm dứt (lý do)→ Terminated ; Active ─hết hạn→ Expired
/// Pending_Approval ─từ chối/trả/hủy→ Draft
/// </code>
/// Bản đã hiệu lực không sửa (bản ký giữ nguyên); phụ lục/gia hạn là bản mới có Parent_Contract_ID.
/// </summary>
public sealed partial class EmployeeContract
{
    private static readonly StateMachine<EmployeeContractStatus> Transitions = new StateMachine<EmployeeContractStatus>("HR_CONTRACT")
        .Allow(EmployeeContractStatus.Draft, EmployeeContractStatus.Pending_Approval)
        .Allow(EmployeeContractStatus.Pending_Approval, EmployeeContractStatus.Active, EmployeeContractStatus.Draft)
        .Allow(EmployeeContractStatus.Active, EmployeeContractStatus.Terminated, EmployeeContractStatus.Expired);

    public static EmployeeContract Create(Guid companyId, Guid employeeId, Guid? parentContractId, string number, string type, DateOnly from, DateOnly? to,
        Guid? documentId)
    {
        var contract = new EmployeeContract
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            EmployeeId = Guard.Required(employeeId, "employeeId"),
            ParentContractId = parentContractId,
            Status = EmployeeContractStatus.Draft,
        };
        contract.Set(number, type, from, to, documentId);
        return contract;
    }

    public bool IsDraft => Status == EmployeeContractStatus.Draft;

    public bool IsMain => ParentContractId is null;

    /// <summary>Đang hoặc sắp có hiệu lực (tính chồng thời gian hợp đồng chính).</summary>
    public bool Counts => Status is EmployeeContractStatus.Pending_Approval or EmployeeContractStatus.Active;

    public bool Overlaps(DateOnly from, DateOnly? to) => EffectiveFrom <= (to ?? DateOnly.MaxValue) && from <= (EffectiveTo ?? DateOnly.MaxValue);

    public void Set(string number, string type, DateOnly from, DateOnly? to, Guid? documentId)
    {
        Guard.Against(!IsDraft, PersonnelErrors.ContractLocked);
        Guard.Against(to is { } end && end < from, PersonnelErrors.PeriodInvalid);
        Number = Guard.Required(number, "number", 80);
        Type = Guard.Required(type, "type", 50);
        EffectiveFrom = from;
        EffectiveTo = to;
        DocumentId = documentId;
    }

    public void Submit()
    {
        Guard.Against(DocumentId is null, PersonnelErrors.SignedDocumentRequired);
        Status = Transitions.Move(Status, EmployeeContractStatus.Pending_Approval);
    }

    public void Approve() => Status = Transitions.Move(Status, EmployeeContractStatus.Active);

    public void ReturnToDraft() => Status = Transitions.Move(Status, EmployeeContractStatus.Draft);

    public void Terminate() => Status = Transitions.Move(Status, EmployeeContractStatus.Terminated);

    public void Expire() => Status = Transitions.Move(Status, EmployeeContractStatus.Expired);
}

/// <summary>Quyết định nhân sự (FR-HR-002/006, SQ02 – chốt 2026-11-12): Draft → SYS → Approved, không sửa; hủy nháp có lý do.</summary>
public sealed partial class EmployeeDecision
{
    private static readonly StateMachine<EmployeeDecisionStatus> Transitions = new StateMachine<EmployeeDecisionStatus>("HR_DECISION")
        .Allow(EmployeeDecisionStatus.Draft, EmployeeDecisionStatus.Pending_Approval, EmployeeDecisionStatus.Cancelled)
        .Allow(EmployeeDecisionStatus.Pending_Approval, EmployeeDecisionStatus.Approved, EmployeeDecisionStatus.Draft);

    public static EmployeeDecision Create(Guid companyId, Guid employeeId, string type, string number, DateOnly effectiveDate, Guid? documentId)
    {
        var decision = new EmployeeDecision
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            EmployeeId = Guard.Required(employeeId, "employeeId"),
            Status = EmployeeDecisionStatus.Draft,
        };
        decision.Set(type, number, effectiveDate, documentId);
        return decision;
    }

    public bool IsDraft => Status == EmployeeDecisionStatus.Draft;

    public void Set(string type, string number, DateOnly effectiveDate, Guid? documentId)
    {
        Guard.Against(!IsDraft, PersonnelErrors.DecisionLocked);
        Type = Guard.Required(type, "type", 50);
        Number = Guard.Required(number, "number", 80);
        EffectiveDate = effectiveDate;
        DocumentId = documentId;
    }

    public void Submit() => Status = Transitions.Move(Status, EmployeeDecisionStatus.Pending_Approval);

    public void Approve() => Status = Transitions.Move(Status, EmployeeDecisionStatus.Approved);

    public void ReturnToDraft() => Status = Transitions.Move(Status, EmployeeDecisionStatus.Draft);

    public void Cancel() => Status = Transitions.Move(Status, EmployeeDecisionStatus.Cancelled);
}

/// <summary>Nội dung đánh giá (FR-HR-005): mục tiêu và kết quả – lưu JSON trong Employee_Evaluation_Result (sổ 06 chỉ có một trường).</summary>
public sealed record EvaluationContent(string Goals, string Result)
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);

    public string ToJson() => JsonSerializer.Serialize(this, Options);

    public static EvaluationContent? Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            return json.TrimStart().StartsWith('{') ? JsonSerializer.Deserialize<EvaluationContent>(json, Options) : new EvaluationContent("", json);
        }
        catch (JsonException)
        {
            return new EvaluationContent("", json);
        }
    }
}

/// <summary>Đánh giá nhân viên (FR-HR-005 – chốt 2026-11-12): giao người đánh giá → người đó ghi → SYS → Approved khóa kết quả.</summary>
public sealed partial class EmployeeEvaluation
{
    private static readonly StateMachine<EmployeeEvaluationStatus> Transitions = new StateMachine<EmployeeEvaluationStatus>("HR_EVALUATION")
        .Allow(EmployeeEvaluationStatus.Assigned, EmployeeEvaluationStatus.Pending_Approval, EmployeeEvaluationStatus.Cancelled)
        .Allow(EmployeeEvaluationStatus.Pending_Approval, EmployeeEvaluationStatus.Approved, EmployeeEvaluationStatus.Assigned);

    public static EmployeeEvaluation Create(Guid companyId, Guid employeeId, string period, Guid evaluatorUserId) =>
        new()
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            EmployeeId = Guard.Required(employeeId, "employeeId"),
            Period = Guard.Required(period, "period", 50),
            EvaluatorUserId = Guard.Required(evaluatorUserId, "evaluatorUserId"),
            Status = EmployeeEvaluationStatus.Assigned,
        };

    public EvaluationContent? Content => EvaluationContent.Parse(Result);

    public void Record(EvaluationContent content)
    {
        Guard.Against(Status != EmployeeEvaluationStatus.Assigned, PersonnelErrors.EvaluationLocked);
        Guard.Against(string.IsNullOrWhiteSpace(content.Goals) || string.IsNullOrWhiteSpace(content.Result), PersonnelErrors.EvaluationContentRequired);
        Result = content.ToJson();
    }

    public void Submit()
    {
        Guard.Against(Content is not { } c || string.IsNullOrWhiteSpace(c.Result), PersonnelErrors.EvaluationContentRequired);
        Status = Transitions.Move(Status, EmployeeEvaluationStatus.Pending_Approval);
    }

    public void Approve() => Status = Transitions.Move(Status, EmployeeEvaluationStatus.Approved);

    public void ReturnToEvaluator() => Status = Transitions.Move(Status, EmployeeEvaluationStatus.Assigned);

    public void Cancel() => Status = Transitions.Move(Status, EmployeeEvaluationStatus.Cancelled);
}

/// <summary>Việc bàn giao nghỉ việc (FR-HR-007, SQ02, AC01 – chốt 2026-11-12): Done cần bằng chứng; Waived cần lý do (Audit_Log).</summary>
public sealed partial class OffboardingTask
{
    public static OffboardingTask Create(Guid companyId, Guid employeeId, Guid ownerUserId, string type, DateOnly? dueDate) =>
        new()
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            EmployeeId = Guard.Required(employeeId, "employeeId"),
            OwnerUserId = Guard.Required(ownerUserId, "ownerUserId"),
            Type = Guard.Required(type, "type", 50),
            DueDate = dueDate,
            Status = OffboardingTaskStatus.Open,
        };

    public bool IsOpen => Status == OffboardingTaskStatus.Open;

    public void Complete(Guid evidenceDocumentId)
    {
        Guard.Against(!IsOpen, PersonnelErrors.TaskNotOpen);
        EvidenceDocumentId = Guard.Required(evidenceDocumentId, "evidenceDocumentId");
        Status = OffboardingTaskStatus.Done;
    }

    public void Waive()
    {
        Guard.Against(!IsOpen, PersonnelErrors.TaskNotOpen);
        Status = OffboardingTaskStatus.Waived;
    }
}

/// <summary>Loại bằng cấp/chứng chỉ (FR-CER-001): phân biệt loại có hạn và không hạn.</summary>
public sealed partial class CredentialType
{
    public static CredentialType Create(Guid companyId, string code, string name, bool expiryRequired) =>
        new()
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            Code = Guard.Required(code, "code", 30),
            Name = Guard.Required(name, "name", 200),
            ExpiryRequired = expiryRequired,
            Status = CredentialTypeStatus.Active,
        };

    public bool IsActive => Status == CredentialTypeStatus.Active;

    public void Update(string name, bool expiryRequired)
    {
        Name = Guard.Required(name, "name", 200);
        ExpiryRequired = expiryRequired;
    }

    public void SetActive(bool active) => Status = active ? CredentialTypeStatus.Active : CredentialTypeStatus.Inactive;
}

/// <summary>
/// Hồ sơ bằng cấp/chứng chỉ cá nhân (FR-CER-002/003/005, BR-CER-01 – chốt 2026-11-12).
/// Draft ─nộp (API-CER-05)→ Pending ─xác minh→ Verified / Rejected; đổi kết luận được (có lịch sử). Chỉ Verified còn hiệu lực mới tính đáp ứng.
/// </summary>
public sealed partial class EmployeeCredential
{
    public static EmployeeCredential Create(Guid companyId, Guid employeeId, CredentialType type, string number, string issuer, DateOnly validFrom,
        DateOnly? validTo, bool noExpiry, Guid? documentId)
    {
        var credential = new EmployeeCredential
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            EmployeeId = Guard.Required(employeeId, "employeeId"),
            CredentialTypeId = type.Id,
            VerificationStatus = EmployeeCredentialVerificationStatus.Draft,
        };
        credential.Set(type, number, issuer, validFrom, validTo, noExpiry, documentId);
        return credential;
    }

    public bool IsDraft => VerificationStatus == EmployeeCredentialVerificationStatus.Draft;

    public void Set(CredentialType type, string number, string issuer, DateOnly validFrom, DateOnly? validTo, bool noExpiry, Guid? documentId)
    {
        Guard.Against(!IsDraft, PersonnelErrors.CredentialLocked);
        // FR-CER-001: loại có hạn bắt buộc ngày hết hạn; "không thời hạn" chỉ khi loại cho phép.
        Guard.Against(type.ExpiryRequired && (noExpiry || validTo is null), PersonnelErrors.CredentialExpiryRequired);
        Guard.Against(noExpiry && validTo is not null, PersonnelErrors.CredentialExpiryConflict);
        Guard.Against(!noExpiry && validTo is null, PersonnelErrors.CredentialExpiryRequired);
        Guard.Against(validTo is { } to && to < validFrom, PersonnelErrors.PeriodInvalid);
        Number = Guard.Required(number, "number", 150);
        Issuer = Guard.Required(issuer, "issuer", 300);
        ValidFrom = validFrom;
        ValidTo = validTo;
        NoExpiry = noExpiry;
        DocumentId = documentId;
    }

    public void Submit()
    {
        Guard.Against(!IsDraft, PersonnelErrors.CredentialLocked);
        VerificationStatus = EmployeeCredentialVerificationStatus.Pending;
    }

    public void Conclude(EmployeeCredentialVerificationConclusion conclusion)
    {
        Guard.Against(IsDraft, PersonnelErrors.CredentialNotSubmitted);
        VerificationStatus = conclusion == EmployeeCredentialVerificationConclusion.Verified
            ? EmployeeCredentialVerificationStatus.Verified
            : EmployeeCredentialVerificationStatus.Rejected;
    }

    /// <summary>Còn hiệu lực tại ngày (ngày hết hạn tính cả ngày cuối).</summary>
    public bool ValidOn(DateOnly on) => ValidFrom <= on && (NoExpiry || ValidTo is null || ValidTo >= on);

    /// <summary>BR-CER-01, FR-CER-002: chỉ hồ sơ đã xác minh và còn hiệu lực mới đáp ứng.</summary>
    public bool CountsOn(DateOnly on) => VerificationStatus == EmployeeCredentialVerificationStatus.Verified && ValidOn(on);
}

/// <summary>Lịch sử xác minh (bảng mở rộng chỉ thêm, FR-CER-003).</summary>
public sealed partial class EmployeeCredentialVerification
{
    public static EmployeeCredentialVerification Create(Guid companyId, Guid credentialId, Guid verifierUserId,
        EmployeeCredentialVerificationConclusion conclusion, string basis, DateTimeOffset at) =>
        new()
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            EmployeeCredentialId = Guard.Required(credentialId, "credentialId"),
            VerifierUserId = Guard.Required(verifierUserId, "verifierUserId"),
            Conclusion = conclusion,
            Basis = Guard.Required(basis, "basis", 1000),
            VerifiedAt = at,
        };
}

/// <summary>Gia hạn: hồ sơ mới liên kết kỳ trước (bảng mở rộng, FR-CER-005).</summary>
public sealed partial class EmployeeCredentialRenewal
{
    public static EmployeeCredentialRenewal Create(Guid companyId, Guid previousId, Guid renewedId) =>
        new()
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            PreviousCredentialId = Guard.Required(previousId, "previousId"),
            RenewedCredentialId = Guard.Required(renewedId, "renewedId"),
        };
}

/// <summary>Yêu cầu chứng chỉ theo vị trí, có phiên bản (FR-CER-004). Phiên bản mới kết thúc bản cũ (Effective_To), không sửa bản cũ.</summary>
public sealed partial class PositionRequirement
{
    public static PositionRequirement Create(Guid companyId, Guid positionId, Guid credentialTypeId, int versionNumber, DateOnly from) =>
        new()
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            PositionId = Guard.Required(positionId, "positionId"),
            CredentialTypeId = Guard.Required(credentialTypeId, "credentialTypeId"),
            VersionNumber = versionNumber,
            EffectiveFrom = from,
        };

    public bool AppliesOn(DateOnly on) => EffectiveFrom <= on && (EffectiveTo is null || EffectiveTo >= on);

    public void EndBefore(DateOnly nextFrom) => EffectiveTo = nextFrom.AddDays(-1);
}

public static class PersonnelErrors
{
    public static readonly Error PeriodInvalid = Error.Validation("effectiveTo", "Ngày kết thúc không được trước ngày bắt đầu.");

    public static readonly Error ContractLocked = Error.Conflict("HR_CONTRACT_LOCKED",
        "Hợp đồng đã trình hoặc đã hiệu lực: bản ký giữ nguyên, thay đổi bằng phụ lục (FR-HR-003).");

    public static readonly Error SignedDocumentRequired = Error.BusinessRule("HR_CONTRACT_DOCUMENT_REQUIRED",
        "Trình hợp đồng cần văn bản đã ký (DOC) (FR-HR-003).");

    public static readonly Error ContractOverlap = Error.Conflict("HR_CONTRACT_OVERLAP",
        "Nhân viên đã có hợp đồng chính đang hoặc sắp hiệu lực trùng thời gian.");

    public static readonly Error ParentContractInvalid = Error.BusinessRule("HR_PARENT_CONTRACT_INVALID",
        "Phụ lục/gia hạn phải gắn hợp đồng chính đang hiệu lực của cùng nhân viên và bắt đầu từ ngày hiệu lực của hợp đồng đó.");

    public static readonly Error DecisionLocked = Error.Conflict("HR_DECISION_LOCKED", "Quyết định đã trình hoặc đã duyệt: không sửa (FR-HR-006).");

    public static readonly Error EvaluationLocked = Error.Conflict("HR_EVALUATION_LOCKED", "Kết quả đánh giá đã trình hoặc đã khóa sau phê duyệt (FR-HR-005).");

    public static readonly Error EvaluationContentRequired = Error.Validation("result", "Ghi mục tiêu và kết quả đánh giá (FR-HR-005).");

    public static readonly Error EvaluationDuplicate = Error.Conflict("HR_EVALUATION_DUPLICATE", "Nhân viên đã có đánh giá cho kỳ này.");

    public static readonly Error EvaluatorIsEmployee = Error.Validation("evaluatorEmployeeId", "Người đánh giá không được là chính nhân viên.");

    public static readonly Error NotEvaluator = Error.Forbidden("HR_NOT_EVALUATOR", "Chỉ người được phân công đánh giá mới cập nhật (FR-HR-005).");

    public static readonly Error TaskNotOpen = Error.Conflict("HR_TASK_NOT_OPEN", "Việc bàn giao đã xong hoặc đã miễn.");

    public static readonly Error NotTaskOwner = Error.Forbidden("HR_NOT_TASK_OWNER", "Chỉ người phụ trách việc hoặc nhân sự có quyền mới cập nhật.");

    public static readonly Error EvidenceRequired = Error.BusinessRule("HR_EVIDENCE_REQUIRED", "Đánh dấu xong cần văn bản bằng chứng (DOC) (FR-HR-007).");

    public static readonly Error ReasonRequired = Error.Validation("reason", "Ghi lý do.");

    public static Error TypeNotConfigured(string field, string value) => Error.Validation(field, Texts.F("'{0}' không có trong danh mục cấu hình HumanResource.", value));

    public static readonly Error UserNotActive = Error.Validation("userId", "Người được giao phải là tài khoản đang hoạt động.");

    public static readonly Error CredentialLocked = Error.Conflict("CER_CREDENTIAL_LOCKED",
        "Hồ sơ đã nộp xác minh: không sửa; nếu sai, người xác minh từ chối và lập hồ sơ mới.");

    public static readonly Error CredentialNotSubmitted = Error.Conflict("CER_CREDENTIAL_NOT_SUBMITTED", "Hồ sơ chưa nộp xác minh.");

    public static readonly Error CredentialExpiryRequired = Error.Validation("validTo",
        "Loại chứng chỉ có thời hạn: bắt buộc ngày hết hạn; hồ sơ không thời hạn chỉ khi loại cho phép (FR-CER-001).");

    public static readonly Error CredentialExpiryConflict = Error.Validation("noExpiry", "Hồ sơ không thời hạn thì không ghi ngày hết hạn.");

    public static readonly Error CredentialTypeInactive = Error.BusinessRule("CER_TYPE_INACTIVE", "Loại chứng chỉ đã ngừng sử dụng.");

    public static readonly Error SelfVerify = Error.Forbidden("CER_SELF_VERIFY", "Không tự xác minh hồ sơ do mình lập hoặc hồ sơ của chính mình (FR-CER-003).");

    public static readonly Error AlreadyRenewed = Error.Conflict("CER_ALREADY_RENEWED", "Hồ sơ đã có bản gia hạn (FR-CER-005).");

    public static readonly Error RenewalSource = Error.BusinessRule("CER_RENEWAL_SOURCE", "Chỉ gia hạn hồ sơ đã xác minh.");

    public static readonly Error RequirementVersionDate = Error.Validation("effectiveFrom",
        "Phiên bản yêu cầu mới phải bắt đầu sau ngày bắt đầu của phiên bản trước (FR-CER-004).");

    public static readonly Error RequirementEmpty = Error.Validation("credentialTypeIds", "Phiên bản yêu cầu cần ít nhất một loại chứng chỉ.");
}
