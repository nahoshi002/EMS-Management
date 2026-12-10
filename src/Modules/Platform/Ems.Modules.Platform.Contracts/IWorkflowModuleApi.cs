using System.Text.Json;
using Ems.SharedKernel.Contracts;
using Ems.SharedKernel.Results;

namespace Ems.Modules.Platform.Contracts;

/// <summary>
/// Cổng công khai của SYS cho phân hệ sở hữu hồ sơ (vd DOC API-DOC-05 Submit). Phân hệ gọi tự kiểm tra quyền "trình"
/// của mình; SYS kiểm tra hồ sơ qua <c>IWorkflowResourceProvider</c>, chọn phiên bản quy trình và xác định người duyệt.
/// </summary>
public interface IWorkflowModuleApi
{
    /// <summary>Tạo và trình quy trình cho hồ sơ. Kết quả In_Review, hoặc Submitted nếu đang chờ xác định người duyệt.</summary>
    Task<Result<WorkflowInstanceDto>> SubmitAsync(string resourceType, Guid resourceId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Như trên, kèm ghi đè chế độ duyệt của hồ sơ cụ thể (TN-12 – chế độ duyệt theo loại văn bản): null = theo cấu hình của loại hồ sơ,
    /// true = luôn duyệt theo quy trình, false = duyệt ngay (Auto_Approve). Công tắc chung "Tắt" vẫn thắng.
    /// </summary>
    Task<Result<WorkflowInstanceDto>> SubmitAsync(string resourceType, Guid resourceId, bool? approvalOverride, CancellationToken cancellationToken = default);

    /// <summary>
    /// Hồ sơ đang chờ duyệt (quy trình Đã trình hoặc Đang duyệt) trong <paramref name="resourceIds"/>; null = mọi hồ sơ loại này đang chờ duyệt.
    /// Hồ sơ nguồn giữ trạng thái Nháp trong lúc duyệt (sổ 06) – phân hệ dùng để hiện "Chờ duyệt" và lọc (ui-gaps).
    /// </summary>
    Task<IReadOnlySet<Guid>> GetPendingResourceIdsAsync(string resourceType, IReadOnlyCollection<Guid>? resourceIds,
        CancellationToken cancellationToken = default);

    /// <summary>Chế độ trình duyệt đang áp dụng cho loại hồ sơ (chốt 2026-11-28, ADR-0010): công tắc chung + chế độ của loại.</summary>
    Task<WorkflowPolicyInfo> GetPolicyAsync(string resourceType, CancellationToken cancellationToken = default);
}

/// <param name="ApprovalEnabled">false = tắt duyệt: trình là duyệt ngay (ghi nhật ký Auto_Approve).</param>
/// <param name="MaxLevels">Số nhóm bước tối đa áp dụng; null = mọi bước.</param>
/// <param name="GlobalOff">Tắt do công tắc chung (Workflow:GlobalMode = Off).</param>
public sealed record WorkflowPolicyInfo(bool ApprovalEnabled, int? MaxLevels, bool GlobalOff);

/// <summary>Khóa cấu hình chung của trình duyệt / trình ký (Cấu hình hệ thống → Trình duyệt &amp; trình ký).</summary>
public static class WorkflowSettingKeys
{
    public const string GlobalMode = "Workflow:GlobalMode";
    public const string DocumentSigningMode = "Document:SigningMode";

    /// <summary>Chế độ trình ký văn bản: Optional (mặc định) / Required / Off.</summary>
    public static string SigningMode(string? configured) => configured is "Required" or "Off" ? configured : "Optional";
}

/// <summary>Quy trình kèm các bước đã giao (API-SYS-03).</summary>
/// <summary>Dòng danh sách phiên duyệt: như <see cref="WorkflowInstanceDto"/> + người trình (Created_By_User_ID) – tìm và hiện người trình (ui-gaps 2026-11-22).</summary>
public sealed record WorkflowInstanceListItemDto(Guid Id, Guid WorkflowVersionId, string ResourceType, Guid ResourceId, string ResourceVersion, string Status,
    DateTimeOffset CreatedAt, DateTimeOffset? UpdatedAt, string RowVersion, Guid? SubmittedByUserId) : IVersionedDto
{
    public static WorkflowInstanceListItemDto From(WorkflowInstanceDto d, Guid? submittedBy) =>
        new(d.Id, d.WorkflowVersionId, d.ResourceType, d.ResourceId, d.ResourceVersion, d.Status, d.CreatedAt, d.UpdatedAt, d.RowVersion, submittedBy);
}

public sealed record WorkflowInstanceDetailDto(WorkflowInstanceDto Instance, IReadOnlyList<WorkflowTaskDto> Tasks) : IVersionedDto
{
    public string RowVersion => Instance.RowVersion;
}

/// <summary>Một việc trong hàng đợi duyệt; <paramref name="ViaDelegationId"/> khác null khi việc đến từ ủy quyền (FR-IAM-006).</summary>
public sealed record WorkflowTaskQueueItemDto(WorkflowTaskDto Task, string ResourceType, Guid ResourceId, Guid? ViaDelegationId);

// ---- API-SYS-06 báo cáo quy trình (FR-SYS-008) ----

public sealed record WorkflowStatusCountDto(string ResourceType, string Status, int Count);

/// <summary>Thời gian xử lý trung bình (giờ) từ lúc tạo tới lúc kết thúc của quy trình đã kết thúc trong kỳ.</summary>
public sealed record WorkflowDurationDto(string ResourceType, int Completed, double AverageHours);

/// <summary>
/// Theo đơn vị công tác chính của người trình tại ngày trình (Workflow_Instance không có trường đơn vị).
/// DepartmentId null = không xác định được (người trình không gắn nhân viên hoặc không có phân công chính).
/// </summary>
public sealed record WorkflowUnitRowDto(Guid? DepartmentId, string? DepartmentCode, string? DepartmentName,
    int Total, int Running, int Approved, int RejectedOrReturned, int Cancelled);

/// <summary>Việc đang chờ quyết định theo bước và người được giao; <paramref name="OldestPendingDays"/> = số ngày chờ lâu nhất.</summary>
public sealed record WorkflowQueueRowDto(string ResourceType, string StepCode, Guid AssignedUserId, int Pending, int OldestPendingDays);

/// <summary>
/// API-SYS-06. Kỳ [From, To) theo ngày tạo quy trình (giờ Việt Nam); hàng chờ và quy trình giữ chờ là tình trạng hiện tại.
/// Chỉ gồm quy trình trong phạm vi SYS.WorkflowInstance.Read; xem chi tiết qua API-SYS-01 với cùng bộ lọc (Created_From/Created_To).
/// </summary>
public sealed record WorkflowReportDto(DateOnly From, DateOnly To, int Total,
    IReadOnlyList<WorkflowStatusCountDto> Statuses, IReadOnlyList<WorkflowDurationDto> Durations,
    IReadOnlyList<WorkflowUnitRowDto> Units, IReadOnlyList<WorkflowQueueRowDto> Queue, IReadOnlyList<Guid> HeldForApprovers);

// Thân yêu cầu HTTP.

public sealed record CreateWorkflowDefinitionRequest(string Code, string Name, string ResourceType);

/// <summary><paramref name="Definition"/> là đối tượng JSON theo cấu trúc WorkflowPlan (steps, order, approver, minAmount…).</summary>
public sealed record SaveWorkflowVersionRequest(JsonElement Definition, DateTimeOffset EffectiveFrom);

public sealed record CreateWorkflowInstanceRequest(string ResourceType, Guid ResourceId);

public sealed record WorkflowReasonRequest(string Reason);

/// <summary><paramref name="Decision"/>: Approved, Rejected hoặc Returned (trả bổ sung).</summary>
public sealed record DecideWorkflowTaskRequest(string Decision, string? Reason);

/// <summary>
/// Nguồn "người duyệt vắng" (chốt 2026-11-28: giao trưởng, phó chỉ nhận khi trưởng vắng). Phân hệ có dữ liệu vắng mặt (TIME – đơn nghỉ đã
/// duyệt) cài đặt; SYS không phụ thuộc trực tiếp TIME. Không có cài đặt nào → coi như không ai vắng.
/// </summary>
public interface IApproverAbsenceProvider
{
    /// <summary>Các nhân viên trong <paramref name="employeeIds"/> vắng (nghỉ đã duyệt) trong ngày <paramref name="day"/> (giờ Việt Nam).</summary>
    Task<IReadOnlySet<Guid>> GetAbsentEmployeeIdsAsync(IReadOnlyCollection<Guid> employeeIds, DateOnly day, CancellationToken cancellationToken = default);
}
