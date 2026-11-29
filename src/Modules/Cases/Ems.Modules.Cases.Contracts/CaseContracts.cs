using Ems.SharedKernel.Contracts;

namespace Ems.Modules.Cases.Contracts;

// ---- API cho phân hệ khác (RSK lập sự cố từ hồ sơ – SQ10) ----

/// <summary><paramref name="IsWorking"/>: đã tiếp nhận, chưa có kết quả được duyệt. <paramref name="IsRestricted"/>: hồ sơ hạn chế (FR-CASE-002).</summary>
public sealed record CaseInfo(Guid Id, string Number, string Status, bool IsWorking, bool IsRestricted);

public interface ICaseModuleApi
{
    /// <summary>Thông tin hồ sơ trong công ty hiện hành (không theo phạm vi quyền – quyền xem kiểm qua IResourceAccessProvider "Case").</summary>
    Task<CaseInfo?> GetCaseAsync(Guid caseId, CancellationToken cancellationToken = default);
}

// ---- Hồ sơ (FR-CASE-001..007, API-CASE-01..08) ----

/// <summary>
/// API-CASE-02. Nội bộ: bỏ trống <paramref name="CustomerId"/> – người gửi là nhân viên gắn tài khoản. Bên ngoài: nhân viên ghi nhận thay khách hàng
/// (<paramref name="CustomerId"/>). <paramref name="Classification"/>: Normal (mặc định) hoặc Restricted.
/// </summary>
public sealed record CreateCaseRequest(Guid? CustomerId, string Type, string Priority, string? Classification, string Content);

/// <summary>Sửa hồ sơ nháp (If-Match): loại, ưu tiên, nội dung (nội dung mới thêm thành bản gửi mới, không sửa bản cũ).</summary>
public sealed record UpdateCaseDraftRequest(string Type, string Priority, string? Classification, string? Content);

/// <summary>FR-CASE-002/004: phân loại lại sau tiếp nhận – lý do bắt buộc, đổi ưu tiên có lịch sử SLA.</summary>
public sealed record ClassifyCaseRequest(string Type, string Priority, string Classification, string? Reason);

/// <summary>FR-CASE-003: giao chủ trì; đổi chủ trì bắt buộc lý do.</summary>
public sealed record AssignCaseRequest(Guid OwnerEmployeeId, string? Reason);

/// <summary>Chủ trì/người phối hợp chọn theo nhân viên; máy chủ dùng tài khoản đang hoạt động của nhân viên đó (chốt 2026-11-13).</summary>
public sealed record AddParticipantRequest(Guid EmployeeId);

/// <summary><paramref name="Type"/>: Message (công khai) hoặc Note (ghi chú nội bộ).</summary>
public sealed record AddCaseActivityRequest(string Type, string Content);

public sealed record CaseTextRequest(string Content);

/// <summary>FR-CASE-007: <paramref name="Role"/> Origin (nguồn phát sinh) hoặc Related.</summary>
public sealed record AddCaseLinkRequest(string SourceType, Guid SourceId, string Role);

/// <summary>FR-CASE-008: nhóm nguyên nhân (danh mục cấu hình), mức hài lòng 1–5, nhận xét.</summary>
public sealed record CaseFeedbackRequest(string? CauseCategory, int? Satisfaction, string? Note);

public sealed record CaseSlaDto(Guid PolicyId, string PolicyCode, int PolicyVersion, int ResponseTargetMinutes, int ResolutionTargetMinutes,
    int ElapsedMinutes, int PausedMinutes, int? ResponseMinutes, int? ResolutionMinutes, bool Running, bool Paused, DateTimeOffset? ResponseDueAt,
    DateTimeOffset? ResolutionDueAt, bool ResponseBreached, bool ResolutionBreached, IReadOnlyList<SLAEventDto> Events);

/// <summary>
/// Chi tiết hồ sơ. <paramref name="RequesterView"/> = người gửi xem hồ sơ của mình: chỉ phần công khai. Ghi chú nội bộ chỉ cho người có quyền riêng
/// (FR-CASE-005). <paramref name="LeadDepartmentId"/> = đơn vị công tác chính của chủ trì (đơn vị chủ trì – chốt 2026-11-12).
/// <paramref name="Incidents"/>: sự cố lập từ hồ sơ và hành động khắc phục (RSK, AC07 – theo dõi riêng, kể cả sau khi đóng hồ sơ); người gửi không thấy.
/// <paramref name="People"/>: tên "mã – tên nhân viên" của chủ trì, người phối hợp, người phụ trách hành động (không cần IAM.User.Read).
/// <paramref name="Attachments"/>: tệp của hồ sơ (người gửi chỉ thấy tệp công khai). <paramref name="RequesterActivityIds"/>: trao đổi do người gửi
/// (nhân viên tự gửi hoặc người liên hệ qua cổng EXT) viết. <paramref name="PortalSubmitted"/>: khách hàng tự gửi qua cổng – bên xử lý tiếp nhận.
/// </summary>
public sealed record CaseDetailDto(CaseDto Case, bool RequesterView, Guid? LeadDepartmentId, IReadOnlyList<CaseActivityDto> Activities,
    IReadOnlyList<CaseParticipantDto> Participants, IReadOnlyList<CaseLinkDto> Links, CaseSlaDto? Sla, CaseFeedbackDto? LatestFeedback,
    IReadOnlyList<CaseIncidentView> Incidents, IReadOnlyDictionary<Guid, string> People, Guid? OwnerEmployeeId, string? CustomerName,
    IReadOnlyList<CaseAttachmentDto> Attachments, IReadOnlyList<Guid> RequesterActivityIds, bool PortalSubmitted, string? PortalContactName)
    : IVersionedDto
{
    public string RowVersion => Case.RowVersion;
}

/// <summary>Tiếp nhận: hồ sơ khách hàng gửi qua cổng có thể được bên xử lý chỉnh loại, ưu tiên, bảo mật ngay khi tiếp nhận (trước khi tính SLA).</summary>
public sealed record ReceiveCaseRequest(string? Type, string? Priority, string? Classification);

// ---- Cổng EXT (chốt 2026-11-14): hồ sơ của chính tổ chức, chỉ phần công khai ----

public sealed record CreatePortalCaseRequest(string Type, string Content);

public sealed record PortalFeedbackRequest(int? Satisfaction, string? Note);

public sealed record PortalCaseOptionsDto(IReadOnlyList<string> Types);

/// <summary><paramref name="SubmittedByMe"/>: chính người liên hệ này gửi qua cổng.</summary>
public sealed record PortalCaseListItemDto(Guid Id, string Number, string Type, string Status, DateTimeOffset CreatedAt, bool SubmittedByMe,
    string RowVersion) : IVersionedDto;

/// <summary><paramref name="FromCustomer"/>: phía khách hàng viết; <paramref name="AuthorName"/> = tên người liên hệ (bên xử lý không hiện tên).</summary>
public sealed record PortalActivityDto(Guid Id, string Type, string Content, DateTimeOffset OccurredAt, bool FromCustomer, string? AuthorName);

public sealed record PortalAttachmentDto(Guid Id, string FileName, DateTimeOffset CreatedAt, bool FromCustomer, string? AuthorName);

public sealed record PortalFeedbackDto(int? Satisfaction, string? Note, DateTimeOffset CreatedAt);

/// <summary>
/// Chi tiết trên cổng: chỉ trao đổi và tệp công khai, không có ghi chú nội bộ, người xử lý, SLA, liên kết, sự cố. <paramref name="WaitingForInfo"/>: đơn vị đang
/// chờ bổ sung; <paramref name="CanAddInfo"/>: gửi trao đổi/tệp được (hồ sơ chưa đóng); <paramref name="CanFeedback"/>: đánh giá được (đã đóng).
/// </summary>
public sealed record PortalCaseDetailDto(Guid Id, string Number, string Type, string Status, DateTimeOffset CreatedAt, bool SubmittedByMe,
    IReadOnlyList<PortalActivityDto> Activities, IReadOnlyList<PortalAttachmentDto> Attachments, bool WaitingForInfo, bool CanAddInfo, bool CanFeedback,
    PortalFeedbackDto? LatestFeedback, string RowVersion) : IVersionedDto;

public sealed record CaseActionView(Guid Id, string Title, string Status, DateOnly DueDate, Guid OwnerUserId, bool Overdue);

/// <summary>Sự cố lập từ hồ sơ (RSK) kèm hành động khắc phục.</summary>
public sealed record CaseIncidentView(Guid IncidentId, string Status, DateTimeOffset OccurredAt, IReadOnlyList<CaseActionView> Actions);

/// <summary>Đóng hồ sơ: phản hồi công khai; khách hàng bên ngoài → đợt email nháp (EML) chờ chốt/duyệt/gửi.</summary>
public sealed record CloseCaseResultDto(CaseDetailDto Detail, Guid? ResponseEmailCampaignId, string? ResponseNote) : IVersionedDto
{
    public string RowVersion => Detail.RowVersion;
}

// ---- Chính sách SLA (NV-09, FR-CASE-004) ----

/// <summary>
/// <paramref name="CalendarDefinition"/>: JSON <c>{"days":{"Monday":[["07:30","11:30"],["13:00","17:00"]],…},"holidays":["2026-09-02"]}</c>;
/// <paramref name="PauseStates"/>: JSON <c>["Waiting_Info"]</c>. Mã đã có → phiên bản mới (nháp).
/// </summary>
public sealed record SaveSlaPolicyRequest(string Code, int ResponseMinutes, int ResolutionMinutes, string CalendarDefinition, string PauseStates);

public sealed record SlaPolicyViewDto(SLAPolicyDto Policy, string Status, DateTimeOffset? ApprovedAt) : IVersionedDto
{
    public string RowVersion => Policy.RowVersion;
}

// ---- Báo cáo (FR-CASE-008, API-CASE-06) ----

public sealed record CaseCountDto(string Key, int Count);

/// <summary>
/// FR-CASE-008 (UAT-122): thời gian, quá hạn, nguyên nhân, mức hài lòng; phân biệt thời gian chờ người gửi (SLA dừng hợp lệ) với quá hạn do đơn vị xử lý
/// (phút làm việc khi SLA chạy vượt thời hạn).
/// </summary>
public sealed record CaseReportDto(DateOnly From, DateOnly To, DateTimeOffset GeneratedAt, string Basis, int Received, int Closed, int Reopened,
    IReadOnlyList<CaseCountDto> ByType, IReadOnlyList<CaseCountDto> ByPriority, IReadOnlyList<CaseCountDto> ByStatus, double? AverageResponseMinutes,
    double? AverageResolutionMinutes, int ResponseBreached, int ResolutionBreachedByUnit, int WaitingForRequesterMinutes, int CasesWithWaiting,
    int OpenOverdueNow, IReadOnlyList<CaseCountDto> ByCause, double? AverageSatisfaction, IReadOnlyList<CaseCountDto> SatisfactionDistribution,
    int WithoutSlaPolicy);

/// <summary>Dòng danh sách hồ sơ kèm tên chủ trì "mã – tên nhân viên" (chốt 2026-11-13) và tên khách hàng (không cần CRM.Customer.Read).</summary>
public sealed record CaseListItemDto(CaseDto Case, string? OwnerName, string? CustomerName) : IVersionedDto
{
    public string RowVersion => Case.RowVersion;
}
