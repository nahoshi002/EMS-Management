using Ems.SharedKernel.Contracts;

namespace Ems.Modules.Documents.Contracts;

// Hoàn thiện DOC (chốt 2026-11-14): danh mục loại, sổ văn bản đến/đi theo đơn vị + loại, giao xử lý, yêu cầu xác nhận đã đọc, tìm kiếm + hạn lưu.

/// <summary><paramref name="RetentionYears"/>: trống = lưu vĩnh viễn.</summary>
public sealed record SaveDocumentTypeRequest(string Code, string Name, string Symbol, int? RetentionYears);

/// <summary>
/// <paramref name="Direction"/>: Incoming / Outgoing / Internal; <paramref name="Urgency"/>: Normal / Urgent / Flash. Số nhập tay – không trùng trong sổ
/// (loại × hướng) và năm của ngày văn bản. Văn bản đến cần số, ngày văn bản và nơi gửi.
/// </summary>
public sealed record SaveDocumentDetailRequest(Guid DepartmentId, Guid DocumentTypeId, string Direction, string? Number, DateOnly? DocumentDate,
    DateOnly? ReceivedDate, string Urgency, string? Counterparty, string? Summary);

/// <summary>Một dòng của sổ văn bản: văn bản, thông tin đến/đi (null = văn bản cũ chưa phân loại), tên loại/đơn vị, tệp hiện tại, việc đang xử lý.</summary>
public sealed record RegistryEntryDto(DocumentDto Document, DocumentDetailDto? Detail, string? TypeName, string? TypeSymbol, string? DepartmentName,
    Guid? LatestVersionId, string? LatestFileName, int OpenAssignments, bool RetentionDue) : IVersionedDto
{
    public string RowVersion => Document.RowVersion;
}

public sealed record RegistryCountDto(Guid Id, string Name, int Count);

/// <summary>Số văn bản trong phạm vi theo đơn vị quản lý và theo loại (cho cây lọc); <paramref name="Unclassified"/>: văn bản chưa có thông tin đến/đi.</summary>
public sealed record RegistryCountsDto(IReadOnlyList<RegistryCountDto> ByDepartment, IReadOnlyList<RegistryCountDto> ByType, int Unclassified, int RetentionDue);

public sealed record CreateDocumentAssignmentRequest(Guid? EmployeeId, Guid? DepartmentId, string Instruction, DateOnly? DueDate);

public sealed record AssignmentResultRequest(string Result);

public sealed record DocumentReasonRequest(string Reason);

/// <summary>Việc giao xử lý kèm tên người/đơn vị được giao, văn bản và trạng thái quá hạn.</summary>
/// <summary>Việc được giao kèm tệp mới nhất của văn bản (app di động mở tệp; null = văn bản chưa có tệp).</summary>
public sealed record AssignmentViewDto(DocumentAssignmentDto Assignment, string TargetName, string DocumentCode, string DocumentName, bool Overdue,
    string? CompletedByName, Guid? LatestVersionId = null, string? LatestFileName = null, string? LatestMimeType = null, long? LatestSizeBytes = null);

public sealed record RequireReadRequest(IReadOnlyList<Guid>? EmployeeIds, IReadOnlyList<Guid>? DepartmentIds, DateOnly? DueDate);

public sealed record ReadPersonDto(Guid UserId, string Name, DateTimeOffset? ReadAt);

/// <summary>Yêu cầu đọc và tiến độ: người phải đọc (đơn vị = người có phân công chính hôm nay), ai đã xác nhận đúng phiên bản.</summary>
public sealed record ReadRequirementViewDto(DocumentReadRequirementDto Requirement, string TargetName, int VersionNumber, int Required, int Read,
    IReadOnlyList<ReadPersonDto> People);

/// <summary>Văn bản tôi phải xác nhận đã đọc (chưa xác nhận phiên bản được yêu cầu).</summary>
/// <summary>Văn bản tôi cần xác nhận đọc, kèm tên/kiểu/dung lượng tệp của phiên bản để app di động tải và mở.</summary>
public sealed record MyReadDto(Guid RequirementId, Guid DocumentId, string DocumentCode, string DocumentName, Guid DocumentVersionId, int VersionNumber,
    DateOnly? DueDate, string FileName, string MimeType, long SizeBytes);

// ---------- Báo cáo văn bản (API-DOC-06) ----------

public sealed record DocumentReportCountDto(string Name, int Count);

/// <summary>
/// Báo cáo văn bản trong kỳ (theo ngày văn bản) và phạm vi quyền báo cáo: tổng, chưa phân loại, theo đơn vị/loại/hướng/trạng thái/độ khẩn; giao xử lý (tổng, hoàn
/// thành, đúng hạn, đang quá hạn); yêu cầu đọc (số yêu cầu, số người phải đọc, đã đọc); đến hạn lưu chưa lưu trữ.
/// </summary>
public sealed record DocumentReportDto(DateOnly From, DateOnly To, DateTimeOffset GeneratedAt, string Basis, int Total, int Unclassified,
    IReadOnlyList<DocumentReportCountDto> ByDepartment, IReadOnlyList<DocumentReportCountDto> ByType, IReadOnlyList<DocumentReportCountDto> ByDirection,
    IReadOnlyList<DocumentReportCountDto> ByStatus, IReadOnlyList<DocumentReportCountDto> ByUrgency, int Assignments, int AssignmentsDone,
    int AssignmentsDoneOnTime, int AssignmentsOverdue, int ReadRequirements, int ReadersRequired, int ReadersConfirmed, int RetentionDue);
