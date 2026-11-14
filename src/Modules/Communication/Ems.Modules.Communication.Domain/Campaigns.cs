using System.Text.Json;
using Ems.SharedKernel.Domain;

namespace Ems.Modules.Communication.Domain;

/// <summary>
/// Đợt gửi (FR-EML-002, 007, 008, CL12 <c>Email_Campaign_Approve()</c>).
/// <code>
/// Draft ─Freeze (API-EML-08)→ Frozen ─(SYS duyệt, API-EML-05)→ Approved ─Schedule (API-EML-09)→ Scheduled ─(mọi thư kết thúc)→ Completed
///   ↑──────── sửa nội dung / người nhận / tệp ────────┘                        └──────────── Cancel (API-EML-10) ───────────→ Cancelled
/// </code>
/// Nội dung lấy từ mẫu là bản sao: sửa đợt không sửa mẫu gốc (FR-EML-002). Mọi thay đổi sau khi chốt/duyệt làm mất hiệu lực duyệt (BR-EML-02).
/// </summary>
public sealed partial class EmailCampaign
{
    private static readonly StateMachine<EmailCampaignStatus> Transitions = new StateMachine<EmailCampaignStatus>("EML_CAMPAIGN")
        .Allow(EmailCampaignStatus.Draft, EmailCampaignStatus.Frozen, EmailCampaignStatus.Cancelled)
        .Allow(EmailCampaignStatus.Frozen, EmailCampaignStatus.Approved, EmailCampaignStatus.Draft, EmailCampaignStatus.Cancelled)
        .Allow(EmailCampaignStatus.Approved, EmailCampaignStatus.Scheduled, EmailCampaignStatus.Draft, EmailCampaignStatus.Cancelled)
        .Allow(EmailCampaignStatus.Scheduled, EmailCampaignStatus.Completed, EmailCampaignStatus.Cancelled);

    public static EmailCampaign Create(Guid companyId, Guid? templateVersionId, string subject, string body)
    {
        var campaign = new EmailCampaign
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            EmailTemplateVersionId = templateVersionId,
            Status = EmailCampaignStatus.Draft,
        };
        campaign.SetContent(subject, body);
        return campaign;
    }

    /// <summary>Còn sửa được nội dung, người nhận, tệp (chưa xếp lịch, chưa kết thúc).</summary>
    public bool IsEditable => Status is EmailCampaignStatus.Draft or EmailCampaignStatus.Frozen or EmailCampaignStatus.Approved;

    public void UpdateContent(string subject, string body)
    {
        MarkChanged();
        SetContent(subject, body);
    }

    /// <summary>BR-EML-02: thay đổi sau khi chốt/duyệt đưa đợt về nháp, xóa hash đã duyệt – phải chốt và duyệt lại.</summary>
    public void MarkChanged()
    {
        Guard.Against(!IsEditable, CommunicationErrors.CampaignNotEditable);
        if (Status != EmailCampaignStatus.Draft) Status = Transitions.Move(Status, EmailCampaignStatus.Draft);
        ApprovedContentHash = null;
        ScheduledAt = null;
    }

    /// <summary>API-EML-08: chốt ảnh chụp (đã kiểm tra biến, tệp, người nhận ở tầng ứng dụng).</summary>
    public void Freeze() => Status = Transitions.Move(Status, EmailCampaignStatus.Frozen);

    /// <summary>SYS duyệt xong: ghi hash nội dung + người nhận + tệp đã duyệt (BR-EML-02).</summary>
    public void Approve(string contentHash)
    {
        Status = Transitions.Move(Status, EmailCampaignStatus.Approved);
        ApprovedContentHash = Guard.Required(contentHash, "contentHash", 64);
    }

    /// <summary>
    /// Thư hệ thống (ISystemEmailSender): chủ nghiệp vụ đã chốt loại thông báo tự động nên không qua SYS – chốt và ghi hash ngay (vẫn qua đủ trạng thái,
    /// tầng ứng dụng ghi Audit_Log "System_Send").
    /// </summary>
    public void ApproveAutomatically(string contentHash)
    {
        Freeze();
        Approve(contentHash);
    }

    /// <summary>API-EML-09: xếp hàng ngay hoặc theo lịch – chỉ khi hash hiện tại còn khớp bản đã duyệt.</summary>
    public void Schedule(string currentHash, DateTimeOffset scheduledAt)
    {
        Guard.Against(Status != EmailCampaignStatus.Approved, CommunicationErrors.CampaignNotApproved);
        Guard.Against(!string.Equals(currentHash, ApprovedContentHash, StringComparison.Ordinal), CommunicationErrors.CampaignChangedAfterApproval);
        Status = Transitions.Move(Status, EmailCampaignStatus.Scheduled);
        ScheduledAt = scheduledAt.ToUniversalTime();
    }

    public void Complete() => Status = Transitions.Move(Status, EmailCampaignStatus.Completed);

    /// <summary>API-EML-10: hủy phần chưa bắt đầu gửi (tầng ứng dụng hủy các thư còn chờ).</summary>
    public void Cancel() => Status = Transitions.Move(Status, EmailCampaignStatus.Cancelled);

    private void SetContent(string subject, string body)
    {
        Subject = Guard.Required(subject, "subject", 500);
        Body = Guard.Required(body, "body", int.MaxValue);
    }
}

/// <summary>Giá trị biến đã chốt và tệp đính kèm (Document_Version) của một người nhận – lưu ở Personalization_Snapshot.</summary>
public sealed record PersonalizationSnapshot(IReadOnlyDictionary<string, string?> Variables, IReadOnlyList<Guid> Attachments)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.Create(System.Text.Unicode.UnicodeRanges.All),
    };

    public static readonly PersonalizationSnapshot Empty = new(new Dictionary<string, string?>(), []);

    public string ToJson() => JsonSerializer.Serialize(new
    {
        variables = Variables.OrderBy(v => v.Key, StringComparer.Ordinal).ToDictionary(v => v.Key, v => v.Value),
        attachments = Attachments.Distinct().Order().ToList(),
    }, Json);

    public static PersonalizationSnapshot FromJson(string json)
    {
        var raw = JsonSerializer.Deserialize<Raw>(json, Json);
        return new PersonalizationSnapshot(raw?.Variables ?? new Dictionary<string, string?>(), raw?.Attachments ?? []);
    }

    /// <summary>Thêm/ghi đè giá trị biến nhập tay.</summary>
    public PersonalizationSnapshot With(IReadOnlyDictionary<string, string?> values)
    {
        var merged = new Dictionary<string, string?>(Variables, StringComparer.Ordinal);
        foreach (var (key, value) in values) merged[key] = value;
        return this with { Variables = merged };
    }

    public PersonalizationSnapshot WithAttachment(Guid documentVersionId) =>
        Attachments.Contains(documentVersionId) ? this : this with { Attachments = [.. Attachments, documentVersionId] };

    private sealed record Raw(Dictionary<string, string?>? Variables, List<Guid>? Attachments);
}

/// <summary>
/// Người nhận đã chốt của đợt (FR-EML-004, BR-EML-02): địa chỉ và dữ liệu biến tại thời điểm chọn; nhóm/đơn vị được chốt thành danh sách cụ thể.
/// Loại khỏi danh sách = Removed (không xóa). Test = người nhận gửi thử, không thuộc danh sách duyệt (FR-EML-006).
/// </summary>
public sealed partial class EmailRecipient
{
    /// <param name="contactId">Người liên hệ CRM (FR-CRM-006) – thư được nhận thì CRM ghi tương tác vào hồ sơ khách hàng.</param>
    public static EmailRecipient Create(Guid companyId, Guid campaignId, Guid? employeeId, string address, PersonalizationSnapshot snapshot,
        EmailRecipientStatus status, Guid? contactId = null) =>
        new()
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            EmailCampaignId = Guard.Required(campaignId, "campaignId"),
            EmployeeId = employeeId,
            ContactId = contactId,
            Address = Guard.Required(address, "address", 320),
            PersonalizationSnapshot = snapshot.ToJson(),
            Status = status,
        };

    public PersonalizationSnapshot Snapshot => Domain.PersonalizationSnapshot.FromJson(PersonalizationSnapshot);

    public bool IsIncluded => Status == EmailRecipientStatus.Included;

    public void Remove() => Status = EmailRecipientStatus.Removed;

    public void ChangeSnapshot(PersonalizationSnapshot snapshot) => PersonalizationSnapshot = snapshot.ToJson();

    /// <summary>Kiểm tra cú pháp địa chỉ (FR-EML-004 "địa chỉ lỗi").</summary>
    public static bool IsValidAddress(string? address) =>
        !string.IsNullOrWhiteSpace(address) && address.Length <= 320
        && System.Net.Mail.MailAddress.TryCreate(address.Trim(), out var parsed) && parsed.Address == address.Trim();
}
