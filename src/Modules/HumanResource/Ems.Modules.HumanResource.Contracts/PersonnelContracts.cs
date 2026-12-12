using Ems.SharedKernel.Contracts;

namespace Ems.Modules.HumanResource.Contracts;

// ---- CER cho TRN (FR-TRN-005, SQ09) ----

public sealed record CredentialTypeInfo(Guid Id, string Code, string Name, bool ExpiryRequired, bool IsActive);

/// <summary>Hồ sơ chứng chỉ ghi nhận từ kết quả khóa học: lập ở trạng thái chờ xác minh, không bao giờ tự Verified (BR-CER-01).</summary>
public sealed record TrainingCredentialInput(Guid EmployeeId, Guid CredentialTypeId, string Number, string Issuer, DateOnly ValidFrom, DateOnly? ValidTo,
    bool NoExpiry, Guid? DocumentId);

/// <summary>Cổng CER (cùng phân hệ mã nguồn HR, schema Human_Resource) cho TRN.</summary>
public interface ICredentialModuleApi
{
    Task<CredentialTypeInfo?> GetCredentialTypeAsync(Guid credentialTypeId, CancellationToken cancellationToken = default);

    /// <summary>
    /// B3: lưu trong giao dịch dùng chung của bên gọi (IModuleTransaction) để hồ sơ CER và liên kết ghi danh cùng thành công hoặc cùng hoàn tác. Lặp lại cùng nhân viên + loại + số giấy còn hiệu lực
    /// (chưa bị từ chối) trả lại hồ sơ cũ, không tạo bản trùng.
    /// </summary>
    Task<Ems.SharedKernel.Results.Result<Guid>> RecordTrainingCredentialAsync(TrainingCredentialInput input, CancellationToken cancellationToken = default);

    /// <summary>Trạng thái xác minh (Draft/Pending/Verified/Rejected) của hồ sơ chứng chỉ; null nếu không có (C16: ghi lại khi bị từ chối).</summary>
    Task<string?> GetCredentialVerificationStatusAsync(Guid credentialId, CancellationToken cancellationToken = default);
}

// ---- Hợp đồng (FR-HR-003, API-HR-07) ----

/// <summary><paramref name="ParentContractId"/>: phụ lục/gia hạn của hợp đồng chính đang hiệu lực. <paramref name="DocumentId"/>: văn bản đã ký (bắt buộc khi trình).</summary>
public sealed record CreateContractRequest(Guid EmployeeId, Guid? ParentContractId, string Number, string Type, DateOnly EffectiveFrom, DateOnly? EffectiveTo,
    Guid? DocumentId);

public sealed record UpdateContractRequest(string Number, string Type, DateOnly EffectiveFrom, DateOnly? EffectiveTo, Guid? DocumentId);

public sealed record PersonnelReasonRequest(string Reason);

// ---- Quyết định (FR-HR-002/006, SQ02) ----

public sealed record CreateDecisionRequest(Guid EmployeeId, string Type, string Number, DateOnly EffectiveDate, Guid? DocumentId);

public sealed record UpdateDecisionRequest(string Type, string Number, DateOnly EffectiveDate, Guid? DocumentId);

/// <summary><paramref name="Restricted"/>: khen thưởng/kỷ luật – chỉ quyền riêng và chính nhân viên xem; <paramref name="Termination"/>: quyết định nghỉ việc.</summary>
public sealed record EmployeeDecisionViewDto(EmployeeDecisionDto Decision, bool Restricted, bool Termination, IReadOnlyList<OffboardingTaskDto> Tasks)
    : IVersionedDto
{
    public string RowVersion => Decision.RowVersion;
}

// ---- Đánh giá (FR-HR-005) ----

/// <summary>Người đánh giá chọn theo nhân viên; máy chủ lấy tài khoản đang hoạt động của nhân viên đó (chốt 2026-11-13).</summary>
public sealed record OpenEvaluationRequest(Guid EmployeeId, string Period, Guid EvaluatorEmployeeId);

public sealed record RecordEvaluationRequest(string Goals, string Result);

/// <summary><paramref name="EvaluatorName"/>: "mã – tên" nhân viên của người đánh giá (không cần IAM.User.Read).</summary>
public sealed record EmployeeEvaluationViewDto(EmployeeEvaluationDto Evaluation, string? Goals, string? Result, string? EvaluatorName) : IVersionedDto
{
    public string RowVersion => Evaluation.RowVersion;
}

// ---- Bàn giao (FR-HR-007, SQ02) ----

/// <summary>Người phụ trách chọn theo nhân viên (máy chủ lấy tài khoản đang hoạt động).</summary>
public sealed record CreateOffboardingTaskRequest(Guid EmployeeId, string Type, Guid OwnerEmployeeId, DateOnly? DueDate);

public sealed record CompleteOffboardingTaskRequest(Guid EvidenceDocumentId);

/// <summary>C3: đóng hồ sơ nghỉ việc (ghi chú không bắt buộc).</summary>
public sealed record CloseOffboardingRequest(string? Note);

/// <summary>C2: đánh dấu xong việc tiếp nhận (bằng chứng không bắt buộc).</summary>
public sealed record CompleteHiringTaskRequest(Guid? EvidenceDocumentId);

public sealed record OutstandingEquipmentDto(Guid EquipmentId, string Code, string Name, DateTimeOffset StartAt);

public sealed record OutstandingAdvanceDto(string CurrencyCode, decimal Balance);

/// <summary>
/// FR-HR-007: checklist và các khoản còn treo đọc trực tiếp từ nguồn (AST thiết bị đang giữ, FIN tạm ứng chưa quyết toán, IAM tài khoản còn hoạt động).
/// Khoản nguồn hết treo không tự đánh dấu việc xong. <paramref name="ChecklistComplete"/> = mọi việc Done/Waived. <paramref name="People"/>: tên người phụ trách.
/// </summary>
/// <remarks>C3 (chốt 2026-12-12): <paramref name="Closure"/> = hồ sơ đã đóng; <paramref name="CanClose"/> = có quyết định nghỉ việc đã duyệt chưa đóng, mọi việc
/// Done/Waived, không còn thiết bị chưa thu và tạm ứng chưa quyết toán.</remarks>
public sealed record OffboardingViewDto(Guid EmployeeId, IReadOnlyList<OffboardingTaskDto> Tasks, IReadOnlyList<OffboardingTaskDto> OpenTasks,
    IReadOnlyList<OutstandingEquipmentDto> Equipment, IReadOnlyList<OutstandingAdvanceDto> Advances, bool AccountActive, bool ChecklistComplete,
    DateTimeOffset AsOf, IReadOnlyDictionary<Guid, string> People, OffboardingClosureDto? Closure = null, bool CanClose = false);

/// <summary>C2: việc tiếp nhận nhân viên mới kèm tên nhân viên và người phụ trách.</summary>
public sealed record EmployeeHiringTaskViewDto(EmployeeHiringTaskDto Task, string EmployeeName, string? OwnerName) : IVersionedDto
{
    public string RowVersion => Task.RowVersion;
}

// ---- Thử việc và tiếp nhận (FR-HR-002, UAT-017 – chốt 2026-11-13) ----

/// <summary>Người hướng dẫn chọn theo nhân viên (máy chủ lấy tài khoản đang hoạt động – chốt 2026-11-13).</summary>
public sealed record OpenProbationRequest(Guid EmployeeId, Guid MentorEmployeeId, DateOnly StartDate, DateOnly PlannedEndDate);

/// <summary>Đổi người hướng dẫn/ngày dự kiến kết thúc; đổi ngày (gia hạn) cần <paramref name="Reason"/> (Audit_Log).</summary>
public sealed record UpdateProbationRequest(Guid MentorEmployeeId, DateOnly PlannedEndDate, string? Reason);

/// <summary>
/// Ghi kết luận: <paramref name="DecisionId"/> = quyết định đã duyệt của nhân viên (loại Confirmation → đạt, loại Termination → không đạt);
/// đạt cần thêm <paramref name="EvaluationId"/> (đánh giá đã duyệt). Trạng thái đổi khi tới ngày hiệu lực quyết định.
/// </summary>
public sealed record ConcludeProbationRequest(Guid DecisionId, Guid? EvaluationId);

/// <summary>
/// Đợt thử việc kèm tên nhân viên, kết luận dự kiến (<paramref name="Outcome"/> Passed/Failed khi đã gắn quyết định) và ngày hiệu lực,
/// checklist tiếp nhận, số ngày còn lại tới ngày dự kiến kết thúc (âm = quá hạn). <paramref name="People"/>: tên hiển thị người hướng dẫn/người phụ trách theo tài khoản.
/// </summary>
public sealed record EmployeeProbationViewDto(EmployeeProbationDto Probation, string EmployeeCode, string EmployeeName, string? Outcome,
    DateOnly? EffectiveDate, IReadOnlyList<OnboardingTaskDto> Tasks, int OpenTasks, int DaysLeft, IReadOnlyDictionary<Guid, string> People, Guid? MentorEmployeeId) : IVersionedDto
{
    public string RowVersion => Probation.RowVersion;
}

/// <summary>Kết quả ghi kết luận: <paramref name="Warnings"/> = việc tiếp nhận còn mở (chỉ cảnh báo, không chặn – chốt 2026-11-13).</summary>
public sealed record ProbationConclusionDto(EmployeeProbationViewDto Probation, IReadOnlyList<string> Warnings) : IVersionedDto
{
    public string RowVersion => Probation.RowVersion;
}

// ---- Tự phục vụ (FR-HR-008, UAT-024 – chốt 2026-11-13) ----

/// <summary>
/// <paramref name="Changes"/>: tên trường → giá trị mới (Name, BirthDate yyyy-MM-dd, Email, Phone, IdentityNumber; chuỗi rỗng = xóa).
/// Trường trùng giá trị hiện tại bị bỏ qua.
/// </summary>
public sealed record SaveChangeRequestRequest(IReadOnlyDictionary<string, string?> Changes, string Reason);

/// <summary>Một trường đổi; số CCCD bị che khi người xem không phải chính nhân viên và không có HR.Employee.Identity.</summary>
public sealed record ChangeItemDto(string Field, string? OldValue, string? NewValue);

/// <summary>Đề nghị kèm tên nhân viên, các trường đổi, cần chứng từ hay không, tệp chứng từ (nếu có).</summary>
public sealed record EmployeeChangeRequestViewDto(EmployeeChangeRequestDto Request, string EmployeeCode, string EmployeeName,
    IReadOnlyList<ChangeItemDto> Items, bool NeedsEvidence, string? EvidenceFileName, bool IdentityCheck = false, bool BankAccount = false) : IVersionedDto
{
    public string RowVersion => Request.RowVersion;
}

/// <summary>
/// "Hồ sơ của tôi" (chốt 2026-11-13): theo tài khoản gắn nhân viên, không cần quyền HR. Hợp đồng/quyết định chỉ bản đã hiệu lực/đã duyệt.
/// </summary>
public sealed record MyProfileDto(EmployeeDto Employee, IReadOnlyList<EmployeeAssignmentDto> Assignments, IReadOnlyList<EmployeeContractDto> Contracts,
    IReadOnlyList<EmployeeDecisionDto> Decisions, IReadOnlyList<EmployeeCredentialDto> Credentials, IReadOnlyList<EmployeeProbationDto> Probations,
    IReadOnlyList<EmployeeChangeRequestViewDto> ChangeRequests);

// ---- CER (FR-CER-001..006, API-CER-01..06) ----

public sealed record SaveCredentialTypeRequest(string Code, string Name, bool ExpiryRequired, bool? Active);

/// <summary><paramref name="EmployeeId"/> trống = hồ sơ của chính mình (tài khoản gắn nhân viên).</summary>
public sealed record CreateCredentialRequest(Guid? EmployeeId, Guid CredentialTypeId, string Number, string Issuer, DateOnly ValidFrom, DateOnly? ValidTo,
    bool NoExpiry, Guid? DocumentId);

public sealed record UpdateCredentialRequest(string Number, string Issuer, DateOnly ValidFrom, DateOnly? ValidTo, bool NoExpiry, Guid? DocumentId);

/// <summary><paramref name="Conclusion"/>: Verified hoặc Rejected; <paramref name="Basis"/>: căn cứ kiểm tra.</summary>
public sealed record VerifyCredentialRequest(string Conclusion, string Basis);

public sealed record RenewCredentialRequest(string Number, string Issuer, DateOnly ValidFrom, DateOnly? ValidTo, bool NoExpiry, Guid? DocumentId);

public sealed record EmployeeCredentialViewDto(EmployeeCredentialDto Credential, string CredentialTypeCode, IReadOnlyList<EmployeeCredentialVerificationDto> History,
    Guid? PreviousCredentialId, Guid? RenewedCredentialId) : IVersionedDto
{
    public string RowVersion => Credential.RowVersion;
}

/// <summary>FR-CER-004: phiên bản yêu cầu mới của vị trí = bộ loại chứng chỉ, bắt đầu từ ngày.</summary>
public sealed record CreateRequirementVersionRequest(Guid PositionId, IReadOnlyList<Guid> CredentialTypeIds, DateOnly EffectiveFrom);

public sealed record RequirementVersionDto(Guid PositionId, int VersionNumber, DateOnly EffectiveFrom, DateOnly? EffectiveTo,
    IReadOnlyList<PositionRequirementDto> Items);

/// <summary><paramref name="Status"/>: Met, Not_Verified (chờ/nháp), Rejected, Expired, Missing.</summary>
public sealed record MatrixCellDto(Guid CredentialTypeId, string CredentialTypeCode, string Status, Guid? CredentialId, DateOnly? ValidTo);

/// <summary>Một dòng ma trận = một phân công (người kiêm nhiệm có nhiều dòng – FR-CER-006).</summary>
public sealed record MatrixRowDto(Guid EmployeeId, string EmployeeCode, string EmployeeName, Guid DepartmentId, Guid PositionId, bool IsPrimary,
    int? RequirementVersion, bool Qualified, IReadOnlyList<MatrixCellDto> Cells);

public sealed record CompetencyMatrixDto(DateOnly On, DateTimeOffset GeneratedAt, string Basis, IReadOnlyList<MatrixRowDto> Rows, int Qualified, int NotQualified);

public sealed record ExpiringCourseDto(Guid CourseId, string Code, string Name, DateTimeOffset StartAt, string Status);

/// <summary>FR-CER-005: hồ sơ sắp hết hạn kèm khóa học đang mở cùng loại chứng chỉ (TRN).</summary>
public sealed record ExpiringCredentialDto(Guid CredentialId, Guid EmployeeId, string EmployeeName, Guid CredentialTypeId, string CredentialTypeCode, DateOnly ValidTo,
    int DaysLeft, bool Renewed, IReadOnlyList<ExpiringCourseDto> Courses);

/// <summary>Tên hiển thị của một tài khoản (GET /Person_Name).</summary>
public sealed record PersonNameDto(Guid UserId, string Name);
