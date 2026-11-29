using Ems.SharedKernel.Contracts;

namespace Ems.Modules.Training.Contracts;

// ---- API cho phân hệ khác (CER: danh sách sắp hết hạn kèm khóa học – FR-CER-005) ----

public sealed record OpenCourseInfo(Guid Id, string Code, string Name, DateTimeOffset StartAt, string Status, Guid CredentialTypeId);

public interface ITrainingModuleApi
{
    /// <summary>Khóa học chưa kết thúc (Draft..In_Progress) cấp các loại chứng chỉ đã cho, trong công ty hiện hành.</summary>
    Task<IReadOnlyList<OpenCourseInfo>> GetOpenCoursesAsync(IReadOnlyCollection<Guid> credentialTypeIds, CancellationToken cancellationToken = default);
}

// ---- Nhu cầu (FR-TRN-001) ----

/// <summary>Đối tượng: đúng một trong <paramref name="EmployeeId"/> hoặc <paramref name="PositionId"/>.</summary>
public sealed record CreateTrainingNeedRequest(Guid? EmployeeId, Guid? PositionId, Guid? CredentialTypeId, string Objective, string Reason);

public sealed record PlanTrainingNeedRequest(Guid TrainingCourseId);

public sealed record TrainingReasonRequest(string Reason);

// ---- Khóa học (FR-TRN-002/003/006, API-TRN-01..05) ----

public sealed record SaveTrainingCourseRequest(string Code, string Name, DateTimeOffset StartAt, DateTimeOffset EndAt, decimal? BudgetAmount, string? CurrencyCode,
    string? Instructor, string? Location, Guid? CredentialTypeId);

public sealed record UpdateTrainingCourseRequest(string Name, DateTimeOffset StartAt, DateTimeOffset EndAt, decimal? BudgetAmount, string? CurrencyCode,
    string? Instructor, string? Location, Guid? CredentialTypeId);

public sealed record CompleteTrainingCourseRequest(decimal? ActualCost);

public sealed record TrainingEnrollmentViewDto(TrainingEnrollmentDto Enrollment, string State, string? WithdrawReason, IReadOnlyList<string> Warnings)
    : IVersionedDto
{
    public string RowVersion => Enrollment.RowVersion;
}

public sealed record TrainingCourseViewDto(TrainingCourseDto Course, TrainingCourseDetailDto Detail, IReadOnlyList<TrainingEnrollmentViewDto> Enrollments,
    IReadOnlyList<TrainingNeedDto> Needs) : IVersionedDto
{
    public string RowVersion => Course.RowVersion;
}

// ---- Ghi danh, kết quả (FR-TRN-003/004/005, API-TRN-07, BR-CER-01) ----

public sealed record EnrollRequest(Guid TrainingCourseId, Guid EmployeeId);

/// <summary>
/// <paramref name="Attendance"/>: Attended, Partial, Absent. <paramref name="Completion"/>: Completed, Not_Completed (cần đã tham gia).
/// <paramref name="Assessment"/>: Passed hoặc Failed (cần đã hoàn thành), <paramref name="AssessmentNote"/> điểm/nhận xét.
/// </summary>
public sealed record RecordResultRequest(string? Attendance, string? Completion, string? Assessment, string? AssessmentNote);

/// <summary>FR-TRN-005: hồ sơ chứng chỉ chờ xác minh cho học viên đạt.</summary>
public sealed record RecordCredentialRequest(string Number, string Issuer, DateOnly ValidFrom, DateOnly? ValidTo, bool NoExpiry, Guid? DocumentId);

// ---- Báo cáo (API-TRN-06) ----

public sealed record TrainingCountDto(string Key, int Count);

public sealed record TrainingCostDto(string CurrencyCode, decimal Budget, decimal Actual);

public sealed record TrainingReportDto(DateOnly From, DateOnly To, DateTimeOffset GeneratedAt, string Basis, IReadOnlyList<TrainingCountDto> CoursesByStatus,
    int Enrolled, int Attended, int Completed, int Passed, int CredentialsRecorded, IReadOnlyList<TrainingCostDto> Costs, int OpenNeeds);

// ---- Cam kết đào tạo, hoàn trả (FR-TRN-006, UAT-092 – chốt 2026-11-13) ----

/// <summary>Cam kết theo ghi danh đã duyệt: số tháng phục vụ sau khóa, số tiền cam kết (nhân sự nhập), ngày bắt đầu nghĩa vụ, văn bản đã ký (DOC).</summary>
public sealed record CreateTrainingCommitmentRequest(Guid TrainingEnrollmentId, int ServiceMonths, decimal Amount, string CurrencyCode, DateOnly StartDate,
    Guid? SignedDocumentId);

public sealed record UpdateTrainingCommitmentRequest(int ServiceMonths, decimal Amount, string CurrencyCode, DateOnly StartDate, Guid? SignedDocumentId);

/// <summary>
/// Gợi ý (không tự áp): <paramref name="SuggestedAmount"/> = chi phí thực tế khóa học ÷ số học viên có tham gia (null khi khóa chưa có chi phí thực tế
/// hoặc chưa ai tham gia); <paramref name="SuggestedStartDate"/> = ngày kết thúc khóa (giờ Việt Nam).
/// </summary>
public sealed record TrainingCommitmentSuggestionDto(Guid TrainingEnrollmentId, decimal? ActualCost, string? CurrencyCode, int Attendees, decimal? SuggestedAmount,
    DateOnly SuggestedStartDate);

public sealed record TrainingCommitmentViewDto(TrainingCommitmentDto Commitment, Guid EmployeeId, string EmployeeCode, string EmployeeName, Guid TrainingCourseId,
    string CourseCode, string CourseName, TrainingRepaymentDto? Repayment) : IVersionedDto
{
    public string RowVersion => Commitment.RowVersion;
}

/// <summary>Nhân sự điều chỉnh khoản hoàn trả nháp; khác số tính theo tỷ lệ thì bắt buộc <paramref name="Note"/>.</summary>
public sealed record AdjustTrainingRepaymentRequest(decimal Amount, string? Note);

/// <summary>Ghi nhận đã thu: ngày thu + chứng từ (DOC).</summary>
public sealed record CollectTrainingRepaymentRequest(DateOnly CollectedOn, Guid EvidenceDocumentId);
