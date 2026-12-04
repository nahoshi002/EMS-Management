using Ems.SharedKernel.Domain;
using Ems.SharedKernel.Results;

namespace Ems.Modules.Platform.Domain;

/// <summary>
/// [Platform].[Workflow_Policy] – chế độ trình duyệt của một loại hồ sơ (chốt 2026-11-28, ADR-0010): theo quy trình (có thể giới hạn 1–3 cấp)
/// hoặc tắt duyệt (trình = duyệt ngay). Chỉ áp dụng cho hồ sơ trình SAU khi đổi; quy trình đang chạy giữ nguyên.
/// </summary>
public sealed partial class WorkflowPolicy
{
    public const int MaxLevelLimit = 3;

    public static WorkflowPolicy Create(Guid companyId, string resourceType, WorkflowPolicyMode mode, int? maxLevels)
    {
        var policy = new WorkflowPolicy
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            ResourceType = Guard.Required(resourceType, "resourceType", 100),
        };
        policy.Change(mode, maxLevels);
        return policy;
    }

    public void Change(WorkflowPolicyMode mode, int? maxLevels)
    {
        Guard.Against(maxLevels is < 1 or > MaxLevelLimit, Error.Validation("maxLevels", Texts.F("Số cấp tối đa từ 1 đến {0}, hoặc để trống.", MaxLevelLimit)));
        Mode = mode;
        MaxLevels = mode == WorkflowPolicyMode.Off ? null : maxLevels;
    }
}
