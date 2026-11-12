using Ems.SharedKernel.Domain;

namespace Ems.Modules.Platform.Domain;

/// <summary>Loại quy trình cho một loại hồ sơ (FR-SYS-001: ngừng dùng thay cho xóa).</summary>
public sealed partial class WorkflowDefinition
{
    private static readonly StateMachine<WorkflowDefinitionStatus> Transitions =
        new StateMachine<WorkflowDefinitionStatus>("WORKFLOW_DEFINITION")
            .Allow(WorkflowDefinitionStatus.Active, WorkflowDefinitionStatus.Inactive)
            .Allow(WorkflowDefinitionStatus.Inactive, WorkflowDefinitionStatus.Active);

    public static WorkflowDefinition Create(Guid companyId, string code, string name, string resourceType) => new()
    {
        CompanyId = Guard.Required(companyId, "companyId"),
        Code = Guard.Required(code, "code", 50),
        Name = Guard.Required(name, "name", 200),
        ResourceType = Guard.Required(resourceType, "resourceType", 100),
        Status = WorkflowDefinitionStatus.Active,
    };

    public void ChangeStatus(WorkflowDefinitionStatus status) => Status = Transitions.Move(Status, status);
}

/// <summary>
/// Phiên bản quy trình (FR-SYS-002): Draft sửa được; Active bất biến và áp dụng cho hồ sơ trình từ <see cref="EffectiveFrom"/>;
/// hồ sơ đang chạy giữ phiên bản đã gắn lúc trình.
/// </summary>
public sealed partial class WorkflowVersion
{
    private static readonly StateMachine<WorkflowVersionStatus> Transitions = new StateMachine<WorkflowVersionStatus>("WORKFLOW_VERSION")
        .Allow(WorkflowVersionStatus.Draft, WorkflowVersionStatus.Active)
        .Allow(WorkflowVersionStatus.Active, WorkflowVersionStatus.Retired);

    public static WorkflowVersion CreateDraft(Guid companyId, Guid definitionId, int versionNumber, string definition, DateTimeOffset effectiveFrom)
    {
        Guard.Against(versionNumber < 1, Ems.SharedKernel.Results.Error.Validation("versionNumber", "Số phiên bản phải từ 1."));
        WorkflowPlan.Parse(definition);
        return new WorkflowVersion
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            WorkflowDefinitionId = Guard.Required(definitionId, "workflowDefinitionId"),
            VersionNumber = versionNumber,
            Definition = definition,
            EffectiveFrom = effectiveFrom,
            Status = WorkflowVersionStatus.Draft,
        };
    }

    public void UpdateDraft(string definition, DateTimeOffset effectiveFrom)
    {
        Guard.Against(Status != WorkflowVersionStatus.Draft, PlatformErrors.VersionNotEditable);
        WorkflowPlan.Parse(definition);
        Definition = definition;
        EffectiveFrom = effectiveFrom;
    }

    public void Activate() => Status = Transitions.Move(Status, WorkflowVersionStatus.Active);

    public void Retire() => Status = Transitions.Move(Status, WorkflowVersionStatus.Retired);

    public WorkflowPlan GetPlan() => WorkflowPlan.Parse(Definition);
}
