using Ems.SharedKernel.Contracts;

namespace Ems.Modules.Projects.Contracts;

// ---- API cho phân hệ khác (FIN ngân sách, PUR nhu cầu mua, INV giữ chỗ vật tư theo dự án) ----

/// <summary>Thông tin dự án trong công ty hiện hành. <paramref name="Status"/>: Draft, Active, Closed, Cancelled.</summary>
public sealed record ProjectInfo(Guid Id, string Code, string Name, string Status)
{
    /// <summary>Dự án đang thực hiện: nhận ngân sách, nhu cầu mua, xuất vật tư mới (FR-PRJ-001: chỉ thực hiện sau phê duyệt).</summary>
    public bool IsActive => Status == "Active";
}

/// <summary>Công việc dự án; <paramref name="Project"/> null nếu công việc không thuộc dự án. <paramref name="IsOpen"/>: chưa hoàn thành/hủy.</summary>
public sealed record ProjectTaskInfo(Guid Id, string Name, string Status, ProjectInfo? Project, bool IsOpen);

public interface IProjectModuleApi
{
    /// <summary>Kiểm tra tham chiếu Project_ID (không theo phạm vi quyền PRJ của người gọi).</summary>
    Task<ProjectInfo?> GetProjectAsync(Guid projectId, CancellationToken cancellationToken = default);

    /// <summary>Kiểm tra tham chiếu Project_Task_ID (RSK giao hành động khắc phục thành công việc dự án).</summary>
    Task<ProjectTaskInfo?> GetTaskAsync(Guid taskId, CancellationToken cancellationToken = default);
}

public static class ProjectSources
{
    /// <summary>Source_Type của giữ chỗ vật tư/khoản liên kết theo dự án (Source_ID = Project_ID).</summary>
    public const string Project = "Project";
}

// ---- Dự án và phiên bản kế hoạch (FR-PRJ-001, 005; API-PRJ-01..05) ----

/// <summary>Mốc trong kế hoạch: <paramref name="MilestoneId"/> trống = mốc mới; mốc đang có không nêu lại = bỏ (khi bản kế hoạch được duyệt).</summary>
public sealed record PlanMilestoneInput(Guid? MilestoneId, string Name, DateOnly DueDate);

/// <summary>Nội dung kế hoạch: mục tiêu, phạm vi, đầu ra, thời hạn, kinh phí dự kiến, mốc. <paramref name="ChangeReason"/> bắt buộc từ phiên bản 2.</summary>
public sealed record SavePlanRequest(string Objective, string Scope, string Deliverables, DateOnly StartDate, DateOnly? EndDate, decimal? BudgetAmount,
    string? CurrencyCode, string? ChangeReason, IReadOnlyList<PlanMilestoneInput> Milestones);

/// <summary>API-PRJ-02: đề xuất (Draft) kèm kế hoạch nháp phiên bản 1.</summary>
public sealed record CreateProjectRequest(string Code, string Name, Guid OwnerUserId, SavePlanRequest Plan);

/// <summary>API-PRJ-04: tên; chủ trì chỉ đổi khi còn là đề xuất.</summary>
public sealed record UpdateProjectRequest(string Name, Guid OwnerUserId);

public sealed record PlanMilestoneDto(Guid? MilestoneId, string Name, DateOnly DueDate);

public sealed record PlanTaskDto(Guid TaskId, string Name, DateTimeOffset? DueAt, Guid OwnerUserId, string Status);

/// <summary>Ảnh chụp kế hoạch: mốc đề xuất; công việc được chụp lúc trình (để so sánh hạn giữa các phiên bản duyệt).</summary>
public sealed record PlanSnapshotDto(IReadOnlyList<PlanMilestoneDto> Milestones, IReadOnlyList<PlanTaskDto> Tasks);

public sealed record BaselineViewDto(ProjectBaselineDto Baseline, PlanSnapshotDto Plan) : IVersionedDto
{
    public string RowVersion => Baseline.RowVersion;
}

public sealed record ProjectDetailDto(ProjectDto Project, BaselineViewDto? Current, BaselineViewDto? Pending, IReadOnlyList<ProjectMilestoneDto> Milestones)
    : IVersionedDto
{
    public string RowVersion => Project.RowVersion;
}

public sealed record FieldChangeDto(string Field, string? From, string? To);

/// <summary><paramref name="Change"/>: Added, Removed, Changed.</summary>
public sealed record MilestoneChangeDto(Guid? MilestoneId, string Name, string Change, DateOnly? FromDueDate, DateOnly? ToDueDate);

/// <summary><paramref name="Change"/>: Added, Removed, Changed (hạn hoặc trạng thái).</summary>
public sealed record TaskChangeDto(Guid TaskId, string Name, string Change, DateTimeOffset? FromDueAt, DateTimeOffset? ToDueAt);

/// <summary>FR-PRJ-005: so sánh hai phiên bản kế hoạch (kế hoạch gốc giữ nguyên).</summary>
public sealed record BaselineComparisonDto(Guid ProjectId, int FromVersion, int ToVersion, IReadOnlyList<FieldChangeDto> Fields,
    IReadOnlyList<MilestoneChangeDto> Milestones, IReadOnlyList<TaskChangeDto> Tasks);

// ---- Công việc, phụ thuộc, cập nhật (FR-PRJ-002, 003) ----

public sealed record CreateProjectTaskRequest(Guid ProjectId, Guid? ParentTaskId, string Name, Guid OwnerUserId, DateTimeOffset? DueAt);

/// <summary><paramref name="Reason"/> bắt buộc khi đổi thời hạn công việc của dự án đang thực hiện (FR-PRJ-002).</summary>
public sealed record UpdateProjectTaskRequest(Guid? ParentTaskId, string Name, Guid OwnerUserId, DateTimeOffset? DueAt, string? Reason);

public sealed record AddDependencyRequest(Guid PredecessorTaskId);

/// <summary>Lý do (ghi Audit_Log), vd hủy công việc.</summary>
public sealed record ProjectReasonRequest(string Reason);

/// <summary><paramref name="Kind"/>: Progress (kèm Progress %), Comment, Issue, Issue_Resolved (kèm RelatedUpdateId).</summary>
public sealed record AddTaskUpdateRequest(string Kind, decimal? Progress, string? Note, Guid? RelatedUpdateId);

public sealed record ProjectTaskDetailDto(ProjectTaskDto Task, IReadOnlyList<ProjectTaskUpdateDto> Updates,
    IReadOnlyList<ProjectTaskDependencyDto> Dependencies, IReadOnlyList<Guid> OpenIssueIds) : IVersionedDto
{
    public string RowVersion => Task.RowVersion;
}

// ---- Nghiệm thu (FR-PRJ-007) ----

/// <summary>Trình nghiệm thu mốc: tài liệu bằng chứng (DOC) và kết luận đề nghị.</summary>
public sealed record SubmitMilestoneRequest(Guid DocumentId, string Conclusion);

// ---- Thời gian (FR-PRJ-004) ----

public sealed record CreateTimesheetRequest(Guid ProjectTaskId, DateOnly WorkDate, int Minutes);

public sealed record UpdateTimesheetRequest(DateOnly WorkDate, int Minutes);

public sealed record ReturnTimesheetRequest(string Reason);

// ---- Đơn giá nhân công (FR-PRJ-006) ----

public sealed record CreateLaborRateRequest(Guid PositionId, decimal HourlyRate, string CurrencyCode, DateOnly EffectiveFrom);

public sealed record EndLaborRateRequest(DateOnly LastDay);

// ---- Chi phí (FR-PRJ-006) và báo cáo (FR-PRJ-008, API-PRJ-06) ----

public sealed record ProjectBudgetCostDto(Guid BudgetId, string Code, int VersionNumber, string Status, string CurrencyCode, decimal TotalAmount,
    decimal CommittedAmount, decimal ActualAmount);

public sealed record ProjectPurchaseRequestRefDto(Guid PurchaseRequestId, string Number, string Status);

/// <summary>Vật tư xuất cho dự án (đơn vị cơ sở) – INV chưa có phương pháp tính giá xuất nên chỉ có số lượng.</summary>
public sealed record ProjectMaterialDto(Guid ItemId, string ItemCode, string BaseUnit, decimal IssuedQuantity, decimal ReturnedQuantity, decimal NetQuantity);

public sealed record CurrencyAmountDto(string CurrencyCode, decimal Amount);

/// <summary>Phút đã duyệt không quy được tiền: không có phân công chính hoặc không có đơn giá tại ngày làm việc (không tính bằng 0).</summary>
public sealed record LaborGapDto(Guid EmployeeId, DateOnly WorkDate, int Minutes, string Reason);

/// <summary>Nhân công = phút timesheet đã duyệt × đơn giá chức danh tại ngày làm việc. <paramref name="Amounts"/> null khi người xem không có quyền xem chi phí.</summary>
public sealed record ProjectLaborCostDto(int ApprovedMinutes, IReadOnlyList<CurrencyAmountDto>? Amounts, int MinutesWithoutRate, IReadOnlyList<LaborGapDto> Gaps);

/// <summary>
/// FR-PRJ-006: chi phí truy về nguồn. <paramref name="Totals"/> = thực chi FIN của ngân sách gắn dự án + nhân công, theo từng tiền tệ (không quy đổi).
/// Cam kết FIN, nhu cầu mua PUR và vật tư INV trình bày riêng, không cộng vào tổng (tránh đếm trùng giao dịch đã phân bổ).
/// </summary>
public sealed record ProjectCostDto(Guid ProjectId, string ProjectCode, DateTimeOffset GeneratedAt, IReadOnlyList<ProjectBudgetCostDto> Budgets,
    IReadOnlyList<ProjectPurchaseRequestRefDto> PurchaseRequests, IReadOnlyList<ProjectMaterialDto> Materials, ProjectLaborCostDto Labor,
    IReadOnlyList<CurrencyAmountDto> Totals, string Basis);

public sealed record ProjectProgressRowDto(Guid ProjectId, string Code, string Name, string Status, int BaselineVersion, decimal ProgressPercent,
    int Tasks, int CompletedTasks, int OverdueTasks, int Milestones, int AcceptedMilestones, int OverdueMilestones, int OpenIssues,
    DateTimeOffset? LastUpdatedAt);

/// <summary>Tải nguồn lực: phút timesheet trong kỳ theo nhân viên (đã duyệt / đang trình).</summary>
public sealed record ResourceLoadRowDto(Guid EmployeeId, int ApprovedMinutes, int SubmittedMinutes, int Projects);

/// <summary>FR-PRJ-008: báo cáo ghi thời điểm lập, cơ sở tính phần trăm và thời điểm cập nhật cuối của từng dự án (UAT-100).</summary>
public sealed record ProjectProgressReportDto(DateTimeOffset GeneratedAt, DateOnly From, DateOnly To, string ProgressBasis,
    IReadOnlyList<ProjectProgressRowDto> Projects, IReadOnlyList<ResourceLoadRowDto> ResourceLoad);
