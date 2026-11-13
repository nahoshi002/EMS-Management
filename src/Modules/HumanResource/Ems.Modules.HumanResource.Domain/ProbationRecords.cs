using Ems.SharedKernel.Domain;
using Ems.SharedKernel.Results;

namespace Ems.Modules.HumanResource.Domain;

/// <summary>
/// Đợt thử việc (FR-HR-002, UAT-017 – chốt 2026-11-13, bảng mở rộng).
/// <code>
/// Ongoing ─ghi kết luận (đánh giá + quyết định chính thức đã duyệt)→ (chờ ngày hiệu lực) ─Worker→ Passed
/// Ongoing ─ghi kết luận (quyết định nghỉ việc đã duyệt)→ (chờ ngày hiệu lực) ─Worker→ Failed
/// Ongoing (chưa ghi kết luận) ─hủy (lý do)→ Cancelled
/// </code>
/// Gia hạn = đổi ngày dự kiến kết thúc, lý do ghi Audit_Log. Đã ghi kết luận thì không sửa/hủy.
/// </summary>
public sealed partial class EmployeeProbation
{
    private static readonly StateMachine<EmployeeProbationStatus> Transitions = new StateMachine<EmployeeProbationStatus>("HR_PROBATION")
        .Allow(EmployeeProbationStatus.Ongoing, EmployeeProbationStatus.Passed, EmployeeProbationStatus.Failed, EmployeeProbationStatus.Cancelled);

    public static EmployeeProbation Create(Guid companyId, Guid employeeId, Guid mentorUserId, DateOnly startDate, DateOnly plannedEndDate)
    {
        var probation = new EmployeeProbation
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            EmployeeId = Guard.Required(employeeId, "employeeId"),
            Status = EmployeeProbationStatus.Ongoing,
        };
        probation.StartDate = startDate;
        probation.Set(mentorUserId, plannedEndDate);
        return probation;
    }

    public bool IsOngoing => Status == EmployeeProbationStatus.Ongoing;

    /// <summary>Đã ghi kết luận (gắn quyết định) – chờ hoặc đã tới ngày hiệu lực.</summary>
    public bool IsConcluded => EmployeeDecisionId is not null;

    public void Set(Guid mentorUserId, DateOnly plannedEndDate)
    {
        Guard.Against(!IsOngoing || IsConcluded, ProbationErrors.Locked);
        Guard.Against(plannedEndDate < StartDate, ProbationErrors.EndBeforeStart);
        MentorUserId = Guard.Required(mentorUserId, "mentorUserId");
        PlannedEndDate = plannedEndDate;
    }

    /// <summary>Ghi kết luận: đạt cần đánh giá; không đạt chỉ cần quyết định nghỉ việc. Trạng thái đổi khi tới ngày hiệu lực (Worker).</summary>
    public void Conclude(Guid decisionId, Guid? evaluationId)
    {
        Guard.Against(!IsOngoing || IsConcluded, ProbationErrors.Locked);
        EmployeeDecisionId = Guard.Required(decisionId, "decisionId");
        EmployeeEvaluationId = evaluationId;
    }

    public void Pass()
    {
        Guard.Against(EmployeeDecisionId is null || EmployeeEvaluationId is null, ProbationErrors.ConclusionMissing);
        Status = Transitions.Move(Status, EmployeeProbationStatus.Passed);
    }

    public void Fail()
    {
        Guard.Against(EmployeeDecisionId is null, ProbationErrors.ConclusionMissing);
        Status = Transitions.Move(Status, EmployeeProbationStatus.Failed);
    }

    public void Cancel()
    {
        Guard.Against(IsConcluded, ProbationErrors.Locked);
        Status = Transitions.Move(Status, EmployeeProbationStatus.Cancelled);
    }
}

/// <summary>Việc tiếp nhận/thử việc (FR-HR-002 – chốt 2026-11-13): tạo từ mẫu cấu hình; Done cần bằng chứng DOC; Waived cần lý do (Audit_Log).</summary>
public sealed partial class OnboardingTask
{
    public static OnboardingTask Create(Guid companyId, Guid probationId, Guid ownerUserId, string type, DateOnly? dueDate) =>
        new()
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            EmployeeProbationId = Guard.Required(probationId, "probationId"),
            OwnerUserId = Guard.Required(ownerUserId, "ownerUserId"),
            Type = Guard.Required(type, "type", 50),
            DueDate = dueDate,
            Status = OnboardingTaskStatus.Open,
        };

    public bool IsOpen => Status == OnboardingTaskStatus.Open;

    public void Complete(Guid evidenceDocumentId)
    {
        Guard.Against(!IsOpen, ProbationErrors.TaskNotOpen);
        EvidenceDocumentId = Guard.Required(evidenceDocumentId, "evidenceDocumentId");
        Status = OnboardingTaskStatus.Done;
    }

    public void Waive()
    {
        Guard.Against(!IsOpen, ProbationErrors.TaskNotOpen);
        Status = OnboardingTaskStatus.Waived;
    }
}

public static class ProbationErrors
{
    public static readonly Error Locked = Error.Conflict("HR_PROBATION_LOCKED",
        "Đợt thử việc đã kết thúc hoặc đã ghi kết luận: không sửa/hủy (FR-HR-002).");

    public static readonly Error EndBeforeStart = Error.Validation("plannedEndDate", "Ngày dự kiến kết thúc không được trước ngày bắt đầu.");

    public static readonly Error ConclusionMissing = Error.BusinessRule("HR_PROBATION_CONCLUSION_MISSING", "Chưa ghi đủ căn cứ kết luận thử việc.");

    public static readonly Error AlreadyOngoing = Error.Conflict("HR_PROBATION_ONGOING", "Nhân viên đang có đợt thử việc chưa kết thúc.");

    public static readonly Error EmployeeInactive = Error.BusinessRule("HR_PROBATION_EMPLOYEE_INACTIVE", "Nhân viên đã ngừng: không mở thử việc.");

    public static readonly Error MentorIsEmployee = Error.Validation("mentorEmployeeId", "Người hướng dẫn không được là chính nhân viên thử việc.");

    public static readonly Error ExtensionReasonRequired = Error.Validation("reason", "Đổi ngày kết thúc (gia hạn) cần lý do.");

    public static readonly Error DecisionInvalid = Error.BusinessRule("HR_PROBATION_DECISION_INVALID",
        "Kết luận cần quyết định đã duyệt của chính nhân viên: đạt → loại chuyển chính thức (Confirmation); không đạt → loại nghỉ việc (UAT-017).");

    public static readonly Error EvaluationRequired = Error.BusinessRule("HR_PROBATION_EVALUATION_REQUIRED",
        "Kết luận đạt cần đánh giá thử việc đã duyệt của chính nhân viên (chốt 2026-11-13).");

    public static readonly Error DecisionUsed = Error.Conflict("HR_PROBATION_DECISION_USED", "Quyết định đã được dùng cho đợt thử việc khác.");

    public static readonly Error TaskNotOpen = Error.Conflict("HR_ONBOARDING_TASK_NOT_OPEN", "Việc đã xong hoặc đã miễn.");

    public static readonly Error NotTaskOwner = Error.Forbidden("HR_NOT_TASK_OWNER", "Chỉ người phụ trách việc hoặc nhân sự có quyền mới cập nhật.");
}
