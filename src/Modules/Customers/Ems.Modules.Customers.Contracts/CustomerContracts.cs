using Ems.SharedKernel.Contracts;
using Ems.SharedKernel.Results;

namespace Ems.Modules.Customers.Contracts;

// ---- API cho phân hệ khác (EML chọn người nhận – FR-CRM-006; CASE sau này) ----

/// <summary>Người liên hệ làm người nhận email: tên, email, khách hàng (tên đối tác).</summary>
public sealed record ContactRecipient(Guid ContactId, Guid CustomerId, string ContactName, string? Email, string CustomerName);

public interface ICustomerModuleApi
{
    /// <summary>
    /// Người liên hệ đang dùng của khách hàng đang hoạt động trong phạm vi xem CRM của người gọi: theo mã người liên hệ, theo khách hàng (mọi người liên hệ
    /// có email) hoặc theo nhóm khách hàng. Mã nêu rõ mà không thấy/không dùng được → lỗi tham chiếu.
    /// </summary>
    Task<Result<IReadOnlyList<ContactRecipient>>> GetContactRecipientsAsync(IReadOnlyCollection<Guid> contactIds, IReadOnlyCollection<Guid> customerIds,
        string? segment, CancellationToken cancellationToken = default);

    /// <summary>Kiểm tra tham chiếu Customer_ID (không theo phạm vi quyền CRM của người gọi) – vd hồ sơ CASE của khách hàng.</summary>
    Task<CustomerInfo?> GetCustomerAsync(Guid customerId, CancellationToken cancellationToken = default);

    /// <summary>Như <see cref="GetCustomerAsync"/> theo lô – để phân hệ khác hiển thị tên khách hàng (vd danh sách hồ sơ CASE).</summary>
    Task<IReadOnlyDictionary<Guid, CustomerInfo>> GetCustomersAsync(IReadOnlyCollection<Guid> customerIds, CancellationToken cancellationToken = default);

    /// <summary>Khách hàng có mã/tên đối tác chứa <paramref name="search"/> (không theo phạm vi CRM – danh sách gọi tự giới hạn phạm vi), tối đa <paramref name="take"/>.</summary>
    Task<IReadOnlyList<Guid>> FindCustomerIdsAsync(string search, int take = 500, CancellationToken cancellationToken = default);

    /// <summary>
    /// Cổng EXT (chốt 2026-11-14): người liên hệ và khách hàng của tài khoản – chỉ khi liên kết đang dùng, người liên hệ đang dùng và khách hàng Active;
    /// ngược lại null (không được dùng cổng).
    /// </summary>
    Task<PortalIdentity?> GetPortalIdentityAsync(Guid userId, CancellationToken cancellationToken = default);

    /// <summary>Tên người liên hệ của các tài khoản cổng (kể cả liên kết đã thu hồi) – hiển thị người gửi trao đổi/tệp.</summary>
    Task<IReadOnlyDictionary<Guid, string>> GetPortalContactNamesAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken = default);

    /// <summary>Chương trình chăm sóc "hỏi thăm sau khi đóng hồ sơ" (chốt 2026-11-14): CASE báo khi đóng hồ sơ của khách hàng; CRM lên lịch các lần chạy.</summary>
    Task CaseClosedAsync(Guid customerId, Guid caseId, CancellationToken cancellationToken = default);
}

/// <summary>Tài khoản cổng EXT: người liên hệ được xác thực và khách hàng (tên đối tác) của họ.</summary>
/// <param name="CustomerOwnerUserId">Người phụ trách hồ sơ khách hàng – nhận thông báo hồ sơ mới từ cổng (chốt 2026-11-14).</param>
public sealed record PortalIdentity(Guid UserId, Guid ContactId, string ContactName, Guid CustomerId, string CustomerName, string? ContactEmail,
    Guid CustomerOwnerUserId);

// ---- Cổng EXT (chốt 2026-11-14) ----

/// <summary>Cấp tài khoản cổng: tài khoản loại Partner đang hoạt động (IAM tạo trước) theo tên đăng nhập.</summary>
public sealed record GrantPortalAccountRequest(Guid ContactId, string LoginName);

public sealed record PortalAccountViewDto(ContactPortalAccountDto Account, string ContactName, string? ContactEmail, string LoginName, bool UserActive)
    : IVersionedDto
{
    public string RowVersion => Account.RowVersion;
}

public sealed record PortalContactDto(Guid Id, string Name, string? Email, string? Phone, bool IsMe);

/// <summary>Thông tin tổ chức trên cổng (chỉ đọc): đối tác và người liên hệ đang dùng; không có cơ hội, công nợ, người phụ trách nội bộ.</summary>
public sealed record PortalProfileDto(Guid CustomerId, string PartnerCode, string PartnerName, string? TaxNumber, string? Email, Guid ContactId,
    string ContactName, IReadOnlyList<PortalContactDto> Contacts);

/// <summary><paramref name="Status"/>: Draft, Active, Inactive, Merged; <paramref name="Name"/> = tên đối tác.</summary>
public sealed record CustomerInfo(Guid Id, string Name, string Status)
{
    public bool IsActive => Status == "Active";
}

// ---- Hồ sơ khách hàng (FR-CRM-001/002, API-CRM-01..05) ----

/// <summary>Đối tác mới khi lập hồ sơ khách hàng (thông tin tổ chức dùng chung với PUR – FR-CRM-002).</summary>
public sealed record NewPartnerRequest(string Code, string Name, string Type, string? TaxNumber, string? Email);

/// <summary>
/// API-CRM-02: chọn đúng một – <paramref name="PartnerId"/> (đối tác có sẵn, vd đang là nhà cung cấp) hoặc <paramref name="NewPartner"/>.
/// Có hồ sơ có thể trùng → 409 kèm danh sách; gửi lại với <paramref name="ConfirmDuplicate"/> = true để vẫn tạo (FR-CRM-001).
/// </summary>
public sealed record CreateCustomerRequest(Guid? PartnerId, NewPartnerRequest? NewPartner, Guid OwnerEmployeeId, string? Segment, bool ConfirmDuplicate = false);

public sealed record UpdateCustomerRequest(Guid OwnerEmployeeId, string? Segment);

public sealed record CustomerReasonRequest(string Reason);

/// <summary>FR-CRM-001: hợp nhất hồ sơ <paramref name="MergedCustomerId"/> vào hồ sơ đang mở (quyền riêng, lý do ở Audit_Log).</summary>
public sealed record MergeCustomerRequest(Guid MergedCustomerId, string Reason);

public sealed record PartnerSummaryDto(Guid Id, string Code, string Name, string Type, string? TaxNumber, string? Email, bool IsActive);

/// <summary>Hợp đồng = văn bản DOC liên kết hồ sơ khách hàng; gia hạn = phiên bản mới có ngày hiệu lực (FR-CRM-005).</summary>
public sealed record CustomerContractDto(Guid DocumentId, string Code, string Name, string Type, string Status, int? CurrentVersionNumber,
    DateOnly? CurrentEffectiveFrom, DateOnly? CurrentEffectiveTo, DateOnly? LatestEffectiveTo);

public sealed record ReceivableDto(Guid DebtId, string SourceType, Guid SourceId, decimal Amount, decimal SettledAmount, decimal Balance,
    string CurrencyCode, DateOnly DueDate, string Status);

/// <summary>
/// Chi tiết hồ sơ. <paramref name="Receivables"/> null khi người xem không có quyền xem công nợ FIN (FR-CRM-005, UAT-111);
/// <paramref name="Contracts"/> chỉ gồm văn bản người xem được xem theo quyền DOC.
/// </summary>
public sealed record CustomerDetailDto(CustomerDto Customer, PartnerSummaryDto Partner, IReadOnlyList<ContactDto> Contacts, int OpenOpportunities,
    int OpenCareTasks, IReadOnlyList<CustomerContractDto> Contracts, IReadOnlyList<ReceivableDto>? Receivables, string? OwnerName, Guid? OwnerEmployeeId)
    : IVersionedDto
{
    public string RowVersion => Customer.RowVersion;
}

/// <summary>Hồ sơ có thể trùng: <paramref name="Reason"/> = Tax_Number, Partner_Email, Contact_Email, Contact_Phone.</summary>
public sealed record DuplicateCandidateDto(Guid PartnerId, string PartnerCode, string PartnerName, Guid? CustomerId, string Reason);

// ---- Người liên hệ ----

public sealed record SaveContactRequest(string Name, string? Email, string? Phone, bool ConfirmDuplicate = false);

// ---- Cơ hội (FR-CRM-004) ----

public sealed record SaveOpportunityRequest(string Name, string Stage, decimal? ExpectedAmount, decimal? Probability, DateOnly? ExpectedCloseDate);

/// <summary><paramref name="Outcome"/>: Won, Lost, Cancelled; lý do bắt buộc.</summary>
public sealed record CloseOpportunityRequest(string Outcome, string Reason);

/// <summary>Dòng danh sách khách hàng (API-CRM-01) kèm mã/tên đối tác – người chỉ có quyền CRM vẫn nhận ra khách hàng.</summary>
public sealed record CustomerListItemDto(CustomerDto Customer, string PartnerCode, string PartnerName, string? OwnerName) : IVersionedDto
{
    public string RowVersion => Customer.RowVersion;
}

/// <summary>Cơ hội kèm lý do kết thúc (đọc từ Audit_Log).</summary>
public sealed record OpportunityViewDto(OpportunityDto Opportunity, string? CloseReason, DateTimeOffset? ClosedAt) : IVersionedDto
{
    public string RowVersion => Opportunity.RowVersion;
}

// ---- Tương tác và chăm sóc (FR-CRM-003, 007) ----

/// <summary>Người phụ trách chọn theo nhân viên; máy chủ dùng tài khoản đang hoạt động của nhân viên đó (chốt 2026-11-13).</summary>
public sealed record NextActionRequest(string Title, Guid OwnerEmployeeId, DateTimeOffset DueAt);

/// <summary><paramref name="Type"/>: Call, Meeting, Email, Survey. <paramref name="NextAction"/> = việc tiếp theo nếu cần.</summary>
public sealed record RecordInteractionRequest(Guid? ContactId, string Type, DateTimeOffset OccurredAt, string? Result, NextActionRequest? NextAction);

/// <summary>Tương tác kèm chủ trì (<paramref name="HostUserId"/> = người ghi; null khi hệ thống ghi không gắn người – FR-CRM-003).</summary>
public sealed record InteractionViewDto(InteractionDto Interaction, Guid? HostUserId, string? HostName) : IVersionedDto
{
    public string RowVersion => Interaction.RowVersion;
}

public sealed record InteractionRecordedDto(InteractionDto Interaction, Guid? HostUserId, CustomerCareTaskDto? NextAction) : IVersionedDto
{
    public string RowVersion => Interaction.RowVersion;
}

public sealed record CreateCareTaskRequest(string Title, Guid OwnerEmployeeId, DateTimeOffset DueAt);

public sealed record UpdateCareTaskRequest(string Title, Guid OwnerEmployeeId, DateTimeOffset DueAt);

/// <summary>Lịch chăm sóc kèm tên người phụ trách "mã – tên nhân viên" và nhân viên gắn (để sửa theo nhân viên).</summary>
public sealed record CustomerCareTaskViewDto(CustomerCareTaskDto Task, string? OwnerName, Guid? OwnerEmployeeId) : IVersionedDto
{
    public string RowVersion => Task.RowVersion;
}

/// <summary>Hoàn thành việc chăm sóc bằng tương tác kết quả phản hồi (FR-CRM-007).</summary>
public sealed record CompleteCareTaskRequest(Guid? ContactId, string Type, DateTimeOffset OccurredAt, string Result, NextActionRequest? NextAction);

// ---- Báo cáo (FR-CRM-008, API-CRM-06) ----

public sealed record CurrencyAmountDto(string CurrencyCode, decimal Amount);

/// <summary>
/// FR-CRM-008 (UAT-114): chỉ số ghi rõ kỳ [From, To] và tập khách hàng được tính (<paramref name="CustomerBasis"/>).
/// Giá trị cơ hội là dự kiến, tách khỏi tiền đã thu FIN (<paramref name="CollectedFromFinance"/> null khi không có quyền xem công nợ).
/// </summary>
public sealed record CustomerReportDto(DateOnly From, DateOnly To, DateTimeOffset GeneratedAt, string CustomerBasis, int CustomersInBasis,
    int NewCustomers, int ActiveCustomers, int RetainedCustomers, int OpenOpportunities, decimal OpenExpectedAmount, decimal WeightedExpectedAmount,
    int WonOpportunities, decimal WonExpectedAmount, int LostOpportunities, IReadOnlyDictionary<string, int> OpportunitiesByStage,
    int Interactions, IReadOnlyDictionary<string, int> InteractionsByType, int CareTasksDue, int CareTasksDoneOnTime, int CareTasksOverdue,
    IReadOnlyList<CurrencyAmountDto>? CollectedFromFinance, string AmountNote, SurveyStatsDto Surveys);

/// <summary>Khảo sát hài lòng (chốt 2026-11-14): lời mời tạo trong kỳ, số đã trả lời, điểm trung bình, phân bố điểm 1–5.</summary>
public sealed record SurveyStatsDto(int Invited, int Answered, decimal? AverageScore, IReadOnlyDictionary<string, int> ByScore);

// ---- Chăm sóc khách hàng: kênh, đồng ý nhận tin (chốt 2026-11-14) ----

/// <summary><paramref name="Channel"/>: Email, Sms, Zalo; <paramref name="Granted"/>: đồng ý hay từ chối; <paramref name="Source"/>: căn cứ ghi nhận.</summary>
public sealed record RecordConsentRequest(string Channel, bool Granted, string Source);

public sealed record SaveContactDetailRequest(DateOnly? BirthDate, string? ZaloUserId);

public sealed record ConsentStateDto(string Channel, string Status, string Source, DateTimeOffset RecordedAt);

/// <summary>Thông tin chăm sóc của người liên hệ: ngày sinh, Zalo, đồng ý hiện hành theo kênh và lịch sử ghi nhận.</summary>
public sealed record ContactCareDto(Guid ContactId, DateOnly? BirthDate, string? ZaloUserId, IReadOnlyList<ConsentStateDto> Current,
    IReadOnlyList<ConsentStateDto> History);

/// <summary>
/// <paramref name="Channel"/>: Sms, Zalo (tin Tư vấn) hoặc Zalo_Template (tin mẫu ZBS qua số điện thoại – tính phí, cần <paramref name="ZaloTemplateId"/>);
/// nội dung dùng được {{Contact_Name}}, {{Customer_Name}} (mẫu ZBS: nội dung điền vào {{Message}} nếu mẫu dùng).
/// </summary>
public sealed record SendCareMessageRequest(string Channel, IReadOnlyList<Guid> ContactIds, string? Body, Guid? ZaloTemplateId = null);

/// <summary><paramref name="Outcome"/>: Queued, No_Consent, No_Address, Channel_Disabled, Invalid_Address, Template_Unusable.</summary>
public sealed record CareMessageOutcomeDto(Guid ContactId, string Outcome, Guid? MessageId);

public sealed record CustomerMessageDto(Guid Id, string Channel, string Address, string Body, string Status, Guid? ContactId, string? ContactName,
    DateTimeOffset CreatedAt, DateTimeOffset? SentAt, string? LastError);

// ---- Phân nhóm động, chương trình chăm sóc tự động (chốt 2026-11-14) ----

/// <summary>Điều kiện (AND): nhóm khách hàng, chưa tương tác N ngày, sinh nhật trong tháng hiện tại, có việc chăm sóc đang mở.</summary>
public sealed record SaveSegmentRuleRequest(string Code, string Name, string? Segment, int? NoInteractionDays, bool? BirthdayThisMonth, bool? HasOpenCareTask);

public sealed record SegmentRuleViewDto(CustomerSegmentRuleDto Rule, string? Segment, int? NoInteractionDays, bool? BirthdayThisMonth, bool? HasOpenCareTask)
    : IVersionedDto
{
    public string RowVersion => Rule.RowVersion;
}

public sealed record SegmentMemberDto(Guid CustomerId, string CustomerName, Guid ContactId, string ContactName, string? Email, string? Phone);

/// <summary>
/// <paramref name="Trigger"/>: Birthday (trước <paramref name="OffsetDays"/> ngày), Segment_Periodic (nhóm + chu kỳ <paramref name="IntervalDays"/>), Case_Closed
/// (sau <paramref name="OffsetDays"/> ngày khi đóng hồ sơ khiếu nại). <paramref name="Channel"/>: Email, Sms, Zalo, Zalo_Template (mẫu ZBS – cần
/// <paramref name="ZaloTemplateId"/>), Care_Task. Mẫu dùng {{Contact_Name}}, {{Customer_Name}}.
/// </summary>
public sealed record SaveCareProgramRequest(string Code, string Name, string Trigger, Guid? SegmentRuleId, string Channel, string? Subject, string MessageTemplate,
    int OffsetDays, int? IntervalDays, Guid? ZaloTemplateId = null);

// ---- Người dùng Zalo quan tâm OA (2026-11-23) ----

/// <summary>Người dùng Zalo quan tâm / tương tác với OA và người liên hệ đã gắn (nếu có).</summary>
public sealed record ZaloFollowerDto(string UserId, string Status, string? Source, DateTimeOffset? FollowedAt, DateTimeOffset? UnfollowedAt,
    DateTimeOffset? LastInteractionAt, string? SharedName, string? SharedPhone, DateTimeOffset? SharedAt, Guid? ContactId, string? ContactName,
    Guid? CustomerId, string? CustomerName);

/// <summary><paramref name="ContactId"/> trống = bỏ gắn.</summary>
public sealed record LinkZaloFollowerRequest(Guid? ContactId);

public sealed record CareProgramRunViewDto(CareProgramRunDto Run, string ContactName, string CustomerName);

// ---- Khảo sát hài lòng qua đường dẫn công khai (chốt 2026-11-14) ----

/// <summary>Trang khảo sát công khai. <paramref name="State"/>: Open, Answered, Expired.</summary>
public sealed record SurveyPublicDto(string OrganisationName, string ContactName, string Question, string State, int? Score, DateTimeOffset ExpiresAt);

public sealed record AnswerSurveyRequest(int Score, string? Comment);

/// <summary>Kết quả khảo sát cho CRM. <paramref name="Status"/>: Open, Answered, Expired.</summary>
public sealed record SurveyResponseViewDto(Guid Id, Guid CustomerId, string CustomerName, Guid ContactId, string ContactName, string Status, int? Score,
    string? Comment, DateTimeOffset SentAt, DateTimeOffset ExpiresAt, DateTimeOffset? AnsweredAt, string? ProgramName);
