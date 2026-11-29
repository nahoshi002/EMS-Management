using Ems.SharedKernel.Domain;

namespace Ems.Modules.Platform.Domain;

/// <summary>
/// Quy trình đang chạy gắn hồ sơ nguồn (CL09 <c>Workflow_Instance_Submit()</c>). Vòng đời (tài liệu 04 mục 2, thiết kế NAH):
/// <code>
/// Draft ─Submit→ Submitted ─(đủ người duyệt)→ In_Review ─→ Approved | Rejected | Needs_Revision
///   └──────────┴───────────────────────────────┴─Withdraw/Cancel→ Cancelled
/// </code>
/// Submitted kéo dài khi chưa xác định đủ người duyệt (FR-SYS-004 "giữ chờ và báo quản trị").
/// Kết thúc nào cũng phát <see cref="WorkflowInstanceCompleted"/> qua Outbox cho phân hệ sở hữu hồ sơ.
/// Trả bổ sung kết thúc vòng duyệt này; trình lại tạo vòng mới có lịch sử (tài liệu 04).
/// </summary>
public sealed partial class WorkflowInstance
{
    private static readonly StateMachine<WorkflowInstanceStatus> Transitions = new StateMachine<WorkflowInstanceStatus>("WORKFLOW_INSTANCE")
        .Allow(WorkflowInstanceStatus.Draft, WorkflowInstanceStatus.Submitted, WorkflowInstanceStatus.Cancelled)
        .Allow(WorkflowInstanceStatus.Submitted, WorkflowInstanceStatus.In_Review, WorkflowInstanceStatus.Cancelled)
        .Allow(WorkflowInstanceStatus.In_Review, WorkflowInstanceStatus.Approved, WorkflowInstanceStatus.Rejected,
            WorkflowInstanceStatus.Needs_Revision, WorkflowInstanceStatus.Cancelled);

    public static readonly IReadOnlySet<WorkflowInstanceStatus> Running = new HashSet<WorkflowInstanceStatus>
    {
        WorkflowInstanceStatus.Draft, WorkflowInstanceStatus.Submitted, WorkflowInstanceStatus.In_Review,
    };

    public static WorkflowInstance CreateDraft(Guid companyId, Guid versionId, string resourceType, Guid resourceId, string resourceVersion) => new()
    {
        CompanyId = Guard.Required(companyId, "companyId"),
        WorkflowVersionId = Guard.Required(versionId, "workflowVersionId"),
        ResourceType = Guard.Required(resourceType, "resourceType", 100),
        ResourceId = Guard.Required(resourceId, "resourceId"),
        ResourceVersion = Guard.Required(resourceVersion, "resourceVersion", 100),
        Status = WorkflowInstanceStatus.Draft,
    };

    public bool IsRunning => Running.Contains(Status);

    /// <summary>BR-WF-01: chụp phiên bản quy trình (FR-SYS-002) và phiên bản hồ sơ tại lúc trình.</summary>
    public void Submit(Guid versionId, string resourceVersion)
    {
        Status = Transitions.Move(Status, WorkflowInstanceStatus.Submitted);
        WorkflowVersionId = Guard.Required(versionId, "workflowVersionId");
        ResourceVersion = Guard.Required(resourceVersion, "resourceVersion", 100);
    }

    /// <summary>FR-SYS-004: không xác định được người duyệt cho các bước → giữ chờ, báo quản trị nghiệp vụ qua Outbox.</summary>
    public void HoldForApprovers(IReadOnlyList<string> stepCodes)
    {
        Guard.Against(Status != WorkflowInstanceStatus.Submitted, PlatformErrors.InstanceNotSubmitted);
        Raise(new WorkflowApproverMissing(ResourceType, ResourceId, stepCodes.ToArray()));
    }

    public void StartReview() => Status = Transitions.Move(Status, WorkflowInstanceStatus.In_Review);

    public void Complete(WorkflowInstanceStatus outcome)
    {
        Guard.Against(outcome is not (WorkflowInstanceStatus.Approved or WorkflowInstanceStatus.Rejected or WorkflowInstanceStatus.Needs_Revision),
            PlatformErrors.InvalidOutcome);
        Status = Transitions.Move(Status, outcome);
        Raise(new WorkflowInstanceCompleted(ResourceType, ResourceId, ResourceVersion, outcome switch
        {
            WorkflowInstanceStatus.Approved => "Approved",
            WorkflowInstanceStatus.Rejected => "Rejected",
            _ => "Returned",
        }));
    }

    /// <summary>FR-SYS-003: rút (người trình) hoặc hủy (quản trị) – lý do ghi Audit_Log ở tầng ứng dụng.</summary>
    public void Cancel()
    {
        Status = Transitions.Move(Status, WorkflowInstanceStatus.Cancelled);
        Raise(new WorkflowInstanceCompleted(ResourceType, ResourceId, ResourceVersion, "Cancelled"));
    }
}

/// <summary>
/// Quy trình kết thúc. Mã quy trình lấy từ Outbox_Event_Source_ID (đúng cả khi quy trình vừa tạo trong cùng lần lưu).
/// <paramref name="Outcome"/>: Approved, Rejected, Returned, Cancelled.
/// </summary>
public sealed record WorkflowInstanceCompleted(string ResourceType, Guid ResourceId, string ResourceVersion, string Outcome) : DomainEvent;

/// <summary>FR-SYS-004: thiếu người duyệt cho các bước – báo quản trị nghiệp vụ (bộ xử lý gửi thông báo ở EML, GĐ 2).</summary>
public sealed record WorkflowApproverMissing(string ResourceType, Guid ResourceId, string[] StepCodes) : DomainEvent;

/// <summary>Một người được giao một bước (Assigned_User_ID). Quyết định chỉ một lần (FR-SYS-003).</summary>
public sealed partial class WorkflowTask
{
    private static readonly StateMachine<WorkflowTaskStatus> Transitions = new StateMachine<WorkflowTaskStatus>("WORKFLOW_TASK")
        .Allow(WorkflowTaskStatus.Waiting, WorkflowTaskStatus.Pending, WorkflowTaskStatus.Cancelled)
        .Allow(WorkflowTaskStatus.Pending, WorkflowTaskStatus.Completed, WorkflowTaskStatus.Cancelled);

    public static WorkflowTask Create(Guid companyId, Guid instanceId, Guid assignedUserId, string stepCode, bool pending) => new()
    {
        CompanyId = Guard.Required(companyId, "companyId"),
        WorkflowInstanceId = Guard.Required(instanceId, "workflowInstanceId"),
        AssignedUserId = Guard.Required(assignedUserId, "assignedUserId"),
        StepCode = Guard.Required(stepCode, "stepCode", 50),
        Status = pending ? WorkflowTaskStatus.Pending : WorkflowTaskStatus.Waiting,
    };

    public void Activate() => Status = Transitions.Move(Status, WorkflowTaskStatus.Pending);

    /// <summary>
    /// Ghi quyết định. <paramref name="delegationId"/> khác null khi người được ủy quyền quyết thay (FR-IAM-006:
    /// task giữ người được giao, Delegation_ID và Audit_Log ghi người thực hiện).
    /// </summary>
    public void Decide(WorkflowTaskDecision decision, string? reason, DateTimeOffset at, Guid? delegationId)
    {
        Guard.Against(Status != WorkflowTaskStatus.Pending, PlatformErrors.TaskNotPending);
        var text = Guard.Optional(reason, "reason", 1000);
        Guard.Against(decision != WorkflowTaskDecision.Approved && text is null, PlatformErrors.ReasonRequired);

        Status = Transitions.Move(Status, WorkflowTaskStatus.Completed);
        Decision = decision;
        Reason = text;
        DecidedAt = at;
        DelegationId = delegationId;
    }

    /// <summary>
    /// Giao lại bước chưa quyết cho người khác (công cụ gỡ kẹt mức 2 – chốt 2026-11-28): chỉ khi task đang chờ (Waiting/Pending).
    /// Ai được giao lại do tầng ứng dụng kiểm (đang hoạt động, không tự duyệt bước cuối).
    /// </summary>
    public void Reassign(Guid assignedUserId)
    {
        Guard.Against(Status is not (WorkflowTaskStatus.Waiting or WorkflowTaskStatus.Pending), PlatformErrors.TaskNotPending);
        AssignedUserId = Guard.Required(assignedUserId, "assignedUserId");
        DelegationId = null;
    }

    /// <summary>Đóng task không có quyết định: bước đã có người khác duyệt hoặc quy trình đã kết thúc.</summary>
    public void Close()
    {
        if (Status is WorkflowTaskStatus.Waiting or WorkflowTaskStatus.Pending) Status = Transitions.Move(Status, WorkflowTaskStatus.Cancelled);
    }
}
