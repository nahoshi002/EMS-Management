using Ems.SharedKernel.Results;

namespace Ems.BuildingBlocks.Application.Workflow;

/// <summary>
/// Ảnh chụp hồ sơ nguồn lúc trình duyệt (BR-WF-01: bước duyệt gắn phiên bản hồ sơ).
/// <paramref name="Version"/> đổi mỗi khi hồ sơ đổi nội dung; <paramref name="PreparedByUserId"/> là người lập (FR-SYS-004);
/// <paramref name="Amount"/> là số tiền dùng cho điều kiện mức tiền của bước (FR-SYS-002), null nếu hồ sơ không có số tiền.
/// <paramref name="Category"/> là loại hồ sơ (vd mã loại văn bản) cho điều kiện bước "chỉ áp dụng cho loại" (chốt 2026-11-28), null nếu không phân loại.
/// </summary>
public sealed record WorkflowResourceSnapshot(string Version, Guid? PreparedByUserId, decimal? Amount, string? Category = null);

/// <summary>
/// Phân hệ sở hữu một loại hồ sơ cho phép đưa hồ sơ đó vào quy trình duyệt dùng chung (SYS).
/// SYS không tham chiếu phân hệ nguồn; mỗi phân hệ đăng ký bản cài đặt cho loại hồ sơ của mình (vd DOC → "Document").
/// </summary>
public interface IWorkflowResourceProvider
{
    /// <summary>Tên loại hồ sơ = tên thực thể trong sổ 06 (Workflow_Instance_Resource_Type).</summary>
    string ResourceType { get; }

    /// <summary>Hồ sơ có được trình không và phiên bản hiện tại. Lỗi trả về được chuyển nguyên cho người gọi.</summary>
    Task<Result<WorkflowResourceSnapshot>> GetSnapshotAsync(Guid resourceId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Cho phép trình qua API chung của SYS (API-SYS-02/05). Mặc định false: phân hệ có lệnh trình riêng (kiểm quyền Submit theo phạm vi, giữ ngân sách…)
    /// – đường chung sẽ bỏ qua các kiểm tra đó. Chỉ bật cho loại hồ sơ không có lệnh trình riêng.
    /// </summary>
    bool AllowsDirectSubmit => false;
}

/// <summary>Kết quả cuối của một quy trình (Workflow_Instance_Status kết thúc).</summary>
public enum WorkflowOutcome
{
    Approved,
    Rejected,
    Returned,
    Cancelled,
}

/// <summary>Quy trình đã kết thúc – Worker chuyển cho phân hệ sở hữu hồ sơ qua Outbox (SQ00).</summary>
public sealed record WorkflowCompletion(
    Guid InstanceId, string ResourceType, Guid ResourceId, string ResourceVersion, WorkflowOutcome Outcome);

/// <summary>
/// Phân hệ sở hữu hồ sơ áp kết quả duyệt vào hồ sơ của mình (vd DOC: Approved → Document Reviewed).
/// Chạy trong Worker với ngữ cảnh công ty của sự kiện; phải idempotent vì Outbox có thể giao lại.
/// </summary>
public interface IWorkflowOutcomeHandler
{
    string ResourceType { get; }

    Task ApplyAsync(WorkflowCompletion completion, CancellationToken cancellationToken = default);
}
