namespace Ems.Modules.Asset.Contracts;

// ---- API cho phân hệ khác (HR bàn giao nghỉ việc – FR-HR-007, SQ02) ----

/// <summary>Thiết bị nhân viên đang giữ (giao cá nhân còn hiệu lực hoặc chờ nhận).</summary>
public sealed record HeldEquipmentInfo(Guid AssignmentId, Guid EquipmentId, string Code, string Name, DateTimeOffset StartAt, string Status);

public interface IAssetModuleApi
{
    /// <summary>Thiết bị đang giao cho nhân viên (không theo phạm vi quyền AST – HR hiển thị khoản còn treo khi bàn giao).</summary>
    Task<IReadOnlyList<HeldEquipmentInfo>> GetHeldEquipmentAsync(Guid employeeId, CancellationToken cancellationToken = default);

    /// <summary>C8: nhóm thiết bị đang dùng trong <paramref name="equipmentTypeIds"/> (PUR kiểm tra dòng nhận hàng là thiết bị).</summary>
    Task<IReadOnlySet<Guid>> GetActiveEquipmentTypeIdsAsync(IReadOnlyCollection<Guid> equipmentTypeIds, CancellationToken cancellationToken = default);
}

// ---- Đánh giá điều kiện sử dụng (API-EQC-07, API-AST-07/08, FR-EQC-009/010) ----

/// <summary>Một lý do không đáp ứng: mã ổn định, loại giấy, yêu cầu/giấy liên quan và khoảng thời gian không đáp ứng.</summary>
public sealed record EligibilityReasonDto(
    string Code, string Message, string? Kind, Guid? RequirementId, Guid? CertificateId, DateTimeOffset? From, DateTimeOffset? To);

/// <summary>
/// Kết quả đánh giá đã ghi Equipment_Eligibility_Log (<paramref name="LogId"/>). Chỉ <c>Eligible</c> cho phép giao dịch;
/// <c>Undetermined</c> (thiếu cấu hình yêu cầu) cũng chặn.
/// </summary>
public sealed record EligibilityResultDto(
    Guid LogId, Guid EquipmentId, Guid? BookingId, DateTimeOffset EvaluatedAt, DateTimeOffset UseFrom, DateTimeOffset UseTo,
    string Result, IReadOnlyList<EligibilityReasonDto> Reasons)
{
    public bool IsEligible => Result == "Eligible";
}

/// <summary>Đặt lịch/bắt đầu: <paramref name="Booking"/> null khi bị chặn (chưa lưu lịch – SQ06).</summary>
public sealed record BookingDecisionDto(EquipmentBookingDto? Booking, EligibilityResultDto Eligibility);

/// <summary>Giấy kèm phạm vi và tệp bằng chứng (API-EQC-03).</summary>
public sealed record EquipmentCertificateDetailDto(
    EquipmentCertificateDto Certificate, IReadOnlyList<EquipmentCertificateScopeDto> Scopes, IReadOnlyList<EquipmentCertificateDocumentDto> Documents)
    : Ems.SharedKernel.Contracts.IVersionedDto
{
    public string RowVersion => Certificate.RowVersion;
}

// ---- Báo cáo API-AST-06 (thiết kế NAH M05: theo phòng ban và trạng thái; sắp đến hạn; chi phí sửa chữa) ----

/// <summary>Số thiết bị theo đơn vị đang giữ (bàn giao đã nhận tại thời điểm báo cáo) và trạng thái. DepartmentId null = chưa bàn giao.</summary>
public sealed record EquipmentStatusRowDto(Guid? DepartmentId, string? DepartmentCode, string? DepartmentName,
    string LifecycleStatus, string TechnicalStatus, int Count);

/// <summary>Bảo trì phòng ngừa chưa xong có ngày đến hạn trước <c>DueBefore</c>; <paramref name="Overdue"/> = đã quá hạn.</summary>
public sealed record MaintenanceDueRowDto(Guid RequestId, Guid EquipmentId, string EquipmentCode, string EquipmentName,
    DateOnly DueDate, string Status, bool Overdue);

/// <summary>Chi phí bảo trì/sửa chữa đã hoàn thành trong kỳ (FR-AST-007 – phần có dữ liệu: sổ 06 chưa có chi phí mua, kiểm định).</summary>
public sealed record MaintenanceCostRowDto(Guid EquipmentId, string EquipmentCode, string EquipmentName, int Requests,
    decimal PreventiveCost, decimal BreakdownCost, decimal TotalCost);

public sealed record EquipmentReportDto(DateOnly From, DateOnly To, DateOnly DueBefore, int TotalEquipment,
    IReadOnlyList<EquipmentStatusRowDto> Statuses, IReadOnlyList<MaintenanceDueRowDto> MaintenanceDue,
    IReadOnlyList<MaintenanceCostRowDto> Costs);

// ---- Báo cáo API-EQC-06 ----

public sealed record CertificateStatusRowDto(string Kind, string LifecycleStatus, string VerificationStatus, string AcceptanceResult, int Count);

/// <summary>
/// Giấy đang hiệu lực hết hạn trong kỳ [From, To). <paramref name="SuccessorId"/> = giấy kỳ sau đã có (liên kết Previous_Certificate_ID);
/// <paramref name="GapAfterExpiry"/> = sau thời điểm hết hạn chưa có giấy hiệu lực nào cùng loại phủ tiếp (sẽ chặn sử dụng – BR-EQC-05).
/// </summary>
public sealed record ExpiringCertificateRowDto(Guid CertificateId, Guid EquipmentId, string EquipmentCode, string Kind, string Number,
    DateTimeOffset ValidUntilAt, Guid? SuccessorId, string? SuccessorStatus, bool GapAfterExpiry);

/// <summary>Thiết bị đang dùng mà không có yêu cầu giấy nào áp dụng hôm nay (đánh giá sẽ ra Undetermined – FR-EQC-001).</summary>
public sealed record UnconfiguredEquipmentRowDto(Guid EquipmentId, string EquipmentCode, string EquipmentName, Guid TypeId);

public sealed record CertificateReportDto(DateOnly From, DateOnly To, IReadOnlyList<CertificateStatusRowDto> Statuses,
    IReadOnlyList<ExpiringCertificateRowDto> Expiring, IReadOnlyList<UnconfiguredEquipmentRowDto> Unconfigured);

// ---- Thân yêu cầu HTTP (giá trị trạng thái/loại gửi dạng chuỗi tên enum) ----

public sealed record SaveEquipmentTypeRequest(string Code, string Name);

public sealed record ChangeStatusRequest(string Status);

public sealed record SaveEquipmentRequest(Guid TypeId, string Code, string Name, string? Model, string? SerialNumber, Guid? ItemId);

public sealed record CreateEquipmentAssignmentRequest(Guid? EmployeeId, Guid DepartmentId, DateTimeOffset StartAt, DateTimeOffset? EndAt);

public sealed record ReturnEquipmentAssignmentRequest(DateTimeOffset? EndAt);

public sealed record CreateMaintenanceRequestRequest(string Type, DateOnly? DueDate);

/// <summary><paramref name="Restored"/> = người xác nhận khẳng định thiết bị đã khôi phục (FR-AST-005).</summary>
public sealed record CompleteMaintenanceRequestRequest(string Result, decimal? Cost, bool Restored);

public sealed record CreateEquipmentBookingRequest(Guid EquipmentId, DateTimeOffset StartAt, DateTimeOffset EndAt);

public sealed record EvaluateEligibilityRequest(DateTimeOffset UseFrom, DateTimeOffset UseTo);

public sealed record CreateEquipmentRequirementRequest(
    Guid? EquipmentTypeId, Guid? EquipmentId, string Kind, string Scope, bool IsRequired, bool ExpiryRequired,
    DateOnly EffectiveFrom, DateOnly? EffectiveTo, string Basis);

public sealed record EndEquipmentRequirementRequest(DateOnly EffectiveTo);

/// <summary>
/// <paramref name="TimeBasis"/> = Date_Only: nhập <paramref name="ValidFrom"/>/<paramref name="ValidTo"/> (ngày trên giấy);
/// Exact_Time: nhập <paramref name="ValidFromAt"/>/<paramref name="ValidUntilAt"/> (thời điểm, cuối loại trừ). D16.
/// </summary>
public sealed record SaveEquipmentCertificateRequest(
    Guid EquipmentId, Guid? PreviousCertificateId, string Kind, string Number, string Issuer, DateOnly PerformedDate, DateOnly IssuedDate,
    string TimeBasis, DateOnly? ValidFrom, DateOnly? ValidTo, DateTimeOffset? ValidFromAt, DateTimeOffset? ValidUntilAt, bool NoExpiry);

public sealed record SaveCertificateScopeRequest(string Parameter, string? Range, string? Unit, string Assessment);

public sealed record AddCertificateDocumentRequest(Guid DocumentVersionId);

public sealed record VerifyEquipmentCertificateRequest(string VerificationStatus, string AcceptanceResult, string? Note);

public sealed record RevokeEquipmentCertificateRequest(string Reason);

public sealed record CancelEquipmentCertificateRequest(string? Reason);

/// <summary>Phiếu bảo trì trong danh sách chung kèm mã/tên thiết bị; <paramref name="Overdue"/> = đang mở và quá ngày đến hạn.</summary>
public sealed record MaintenanceRequestListItemDto(MaintenanceRequestDto Request, string EquipmentCode, string EquipmentName, bool Overdue)
    : Ems.SharedKernel.Contracts.IVersionedDto
{
    public string RowVersion => Request.RowVersion;
}

/// <summary>Lịch đặt thiết bị của tôi (app di động) kèm mã/tên thiết bị.</summary>
public sealed record MyEquipmentBookingDto(EquipmentBookingDto Booking, string EquipmentCode, string EquipmentName) : Ems.SharedKernel.Contracts.IVersionedDto
{
    public string RowVersion => Booking.RowVersion;
}
