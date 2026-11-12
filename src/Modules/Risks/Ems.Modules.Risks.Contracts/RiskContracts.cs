using Ems.SharedKernel.Contracts;

namespace Ems.Modules.Risks.Contracts;

// ---- API cho phân hệ khác (CASE hiển thị sự cố/hành động của hồ sơ, PRJ hiển thị rủi ro của dự án) ----

/// <summary>Hành động khắc phục rút gọn. <paramref name="Overdue"/>: Open/In_Progress quá hạn (giờ Việt Nam).</summary>
public sealed record CorrectiveActionSummary(Guid Id, string Title, string Status, DateOnly DueDate, Guid OwnerUserId, bool Overdue, Guid? RiskId,
    Guid? IncidentId, Guid? ProjectTaskId);

public sealed record CaseIncidentSummary(Guid IncidentId, string Status, DateTimeOffset OccurredAt, IReadOnlyList<CorrectiveActionSummary> Actions);

/// <summary><paramref name="Level"/>: mức của lần đánh giá gần nhất (null = chưa đánh giá).</summary>
public sealed record RiskSummary(Guid Id, string Code, string Name, string Status, string? Level);

/// <summary>FR-PRJ-006, WF10: rủi ro gắn dự án (Risk_Link) và hành động giao thành công việc của dự án.</summary>
public sealed record ProjectRiskSummary(IReadOnlyList<RiskSummary> Risks, IReadOnlyList<CorrectiveActionSummary> Actions);

/// <summary>
/// Cổng RSK cho phân hệ khác. Không theo phạm vi quyền RSK của người gọi – phân hệ gọi đã kiểm tra quyền xem hồ sơ của mình
/// (CASE: người xem hồ sơ không phải người gửi; PRJ: quyền xem dự án).
/// </summary>
public interface IRiskModuleApi
{
    Task<IReadOnlyList<CaseIncidentSummary>> GetCaseIncidentsAsync(Guid caseId, CancellationToken cancellationToken = default);

    Task<ProjectRiskSummary> GetProjectRisksAsync(Guid projectId, IReadOnlyCollection<Guid> projectTaskIds, CancellationToken cancellationToken = default);
}

public static class RiskSources
{
    public const string Risk = "Risk";
    public const string Incident = "Incident";
    public const string CorrectiveAction = "Corrective_Action";
}

// ---- Rủi ro (FR-RSK-001..003, API-RSK-01..06) ----

/// <summary>API-RSK-02: mã duy nhất trong công ty, chủ sở hữu, bối cảnh – nguyên nhân – hậu quả (FR-RSK-001).</summary>
public sealed record CreateRiskRequest(string Code, string Name, Guid OwnerUserId, string Context, string Cause, string Consequence);

/// <summary>API-RSK-04 (If-Match).</summary>
public sealed record UpdateRiskRequest(string Name, Guid OwnerUserId, string Context, string Cause, string Consequence);

/// <summary>FR-RSK-002: khả năng, ảnh hưởng theo thang của phiên bản tiêu chí hiện hành.</summary>
public sealed record AssessRiskRequest(int Likelihood, int Impact);

/// <summary>
/// API-RSK-05: <paramref name="Decision"/> Accept (bắt buộc <paramref name="NextReviewDate"/>) hoặc Treat (kèm mọi hành động nháp của rủi ro).
/// </summary>
public sealed record SubmitRiskDecisionRequest(string Decision, string? Note, DateOnly? NextReviewDate);

/// <summary>AC15: kết luận theo dõi sau khi hành động đạt hiệu quả – dựa trên lần đánh giá còn lại, kèm lịch xem lại.</summary>
public sealed record RiskFollowUpRequest(string? Note, DateOnly NextReviewDate);

public sealed record RiskReasonRequest(string Reason);

/// <summary>FR-RSK-001: <paramref name="SourceType"/> Equipment, Project, Department hoặc Workflow_Definition.</summary>
public sealed record AddRiskLinkRequest(string SourceType, Guid SourceId);

public sealed record LinkIncidentRequest(Guid IncidentId);

public sealed record RiskContentDto(string Context, string Cause, string Consequence);

/// <summary>Đánh giá kèm điểm (K×A) và việc mức có trong ngưỡng chấp nhận của phiên bản tiêu chí đã dùng.</summary>
public sealed record RiskAssessmentViewDto(RiskAssessmentDto Assessment, int Score, bool? Acceptable);

/// <summary>Chi tiết rủi ro. <paramref name="AboveThreshold"/>: lần đánh giá gần nhất vượt ngưỡng chấp nhận.</summary>
public sealed record RiskDetailDto(RiskDto Risk, RiskContentDto Content, RiskAssessmentViewDto? Latest, bool AboveThreshold,
    IReadOnlyList<RiskAssessmentViewDto> Assessments, IReadOnlyList<RiskReviewDto> Reviews, IReadOnlyList<RiskLinkDto> Links,
    IReadOnlyList<RiskIncidentDto> Incidents, IReadOnlyList<CorrectiveActionSummary> Actions, DateOnly? NextReviewDate) : IVersionedDto
{
    public string RowVersion => Risk.RowVersion;
}

// ---- Sự cố (FR-RSK-004/005) ----

/// <summary>FR-RSK-004: sự việc, ảnh hưởng, phản ứng ban đầu; thiết bị (AST) và hồ sơ khiếu nại đang xử lý (CASE, SQ10) không bắt buộc.</summary>
public sealed record CreateIncidentRequest(Guid? EquipmentId, Guid? CaseId, DateTimeOffset OccurredAt, string Description, string Impact,
    string InitialResponse);

public sealed record UpdateIncidentRequest(DateTimeOffset OccurredAt, string Description, string Impact, string InitialResponse);

/// <summary>FR-RSK-005: nguyên nhân gốc và kết luận; bằng chứng là văn bản DOC liên kết nguồn Incident.</summary>
public sealed record SubmitAnalysisRequest(string RootCause, string Conclusion);

public sealed record IncidentContentDto(string Description, string Impact, string InitialResponse);

public sealed record IncidentAnalysisDto(string RootCause, string Conclusion, Guid AnalystUserId);

public sealed record IncidentDetailDto(IncidentDto Incident, IncidentContentDto Content, IncidentAnalysisDto? Analysis, Guid? ReportedByUserId,
    IReadOnlyList<RiskIncidentDto> Risks, IReadOnlyList<CorrectiveActionSummary> Actions) : IVersionedDto
{
    public string RowVersion => Incident.RowVersion;
}

// ---- Hành động khắc phục (FR-RSK-003/006) ----

/// <summary>Gắn rủi ro và/hoặc sự cố; công việc dự án (PRJ) không bắt buộc. Chi phí kèm mã tiền tệ.</summary>
public sealed record CreateCorrectiveActionRequest(Guid? RiskId, Guid? IncidentId, Guid? ProjectTaskId, Guid OwnerUserId, DateOnly DueDate, string Title,
    string Description, decimal? EstimatedCost, string? CurrencyCode);

/// <summary>Sửa hành động nháp (If-Match).</summary>
public sealed record UpdateCorrectiveActionRequest(Guid? ProjectTaskId, Guid OwnerUserId, DateOnly DueDate, string Title, string Description,
    decimal? EstimatedCost, string? CurrencyCode);

/// <summary>Báo hoàn thành: nội dung đã làm, chi phí thực tế (cùng tiền tệ); bằng chứng là văn bản DOC liên kết nguồn Corrective_Action.</summary>
public sealed record CompleteCorrectiveActionRequest(string Note, decimal? ActualCost, string? CurrencyCode);

/// <summary>FR-RSK-006: <paramref name="Effective"/> = đạt; chưa đạt bắt buộc <paramref name="NewDueDate"/>.</summary>
public sealed record VerifyCorrectiveActionRequest(bool Effective, string Result, DateOnly? NewDueDate);

public sealed record RescheduleCorrectiveActionRequest(DateOnly DueDate, string Reason);

public sealed record CorrectiveActionDetailViewDto(CorrectiveActionDto Action, CorrectiveActionDetailDto Detail, bool Overdue) : IVersionedDto
{
    public string RowVersion => Action.RowVersion;
}

// ---- Báo cáo (API-RSK-06) ----

public sealed record RiskCountDto(string Key, int Count);

public sealed record RiskCostDto(string CurrencyCode, decimal Estimated, decimal Actual);

/// <summary>
/// API-RSK-06: sổ rủi ro theo trạng thái/mức, rủi ro vượt ngưỡng chưa có quyết định được duyệt (FR-RSK-003), đến hạn xem lại; sự cố xảy ra trong kỳ;
/// hành động đang mở, quá hạn, chờ kiểm tra hiệu quả, đã đóng; chi phí theo từng tiền tệ (không quy đổi).
/// </summary>
public sealed record RiskReportDto(DateOnly From, DateOnly To, DateTimeOffset GeneratedAt, string Basis, IReadOnlyList<RiskCountDto> RisksByStatus,
    IReadOnlyList<RiskCountDto> RisksByLevel, IReadOnlyList<RiskSummary> AboveThresholdWithoutDecision, IReadOnlyList<RiskSummary> ReviewsDue,
    int IncidentsInPeriod, IReadOnlyList<RiskCountDto> IncidentsByStatus, int ActionsOpen, int ActionsOverdue, int ActionsAwaitingVerification,
    int ActionsClosed, IReadOnlyList<RiskCostDto> Costs);
