using System.Text.Json;
using Ems.BuildingBlocks.Application.Errors;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Persistence;
using Ems.BuildingBlocks.Application.Security;
using Ems.BuildingBlocks.Application.Workflow;
using Ems.Modules.Communication.Contracts;
using Ems.Modules.Communication.Domain;
using Ems.Modules.Documents.Contracts;
using Ems.Modules.Platform.Contracts;
using Ems.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Ems.Modules.Communication.Application.Campaigns;

// API-EML-05, 07, 08, 09, 10 · FR-EML-006 (xem trước, gửi thử), FR-EML-007 (duyệt; đổi sau duyệt phải duyệt lại), FR-EML-008 (gửi ngay/hẹn giờ,
// hủy trước khi bắt đầu không gửi), BR-EML-02 (hash nội dung + người nhận + tệp), BR-EML-04 (Outbox cùng giao dịch). Luồng chốt 2026-11-11:
// Approve (API-EML-08) = chốt ảnh chụp; Submit (API-EML-05) = trình SYS; SYS duyệt xong ghi Approved_Content_Hash; Schedule kiểm hash.

/// <summary>API-EML-07: xem trước theo từng người (tối đa 50 người đầu nếu không chỉ định người nhận).</summary>
[RequirePermission(CommunicationPermissions.CampaignRead)]
public sealed record PreviewEmailCampaignCommand(Guid CampaignId, Guid? RecipientId) : ICommand<IReadOnlyList<EmailPreviewDto>>;

/// <summary>API-EML-08: chốt ảnh chụp nội dung, người nhận, tệp; chặn khi thiếu biến hoặc tệp ngoài quyền.</summary>
[RequirePermission(CommunicationPermissions.CampaignApprove)]
public sealed record FreezeEmailCampaignCommand(Guid CampaignId, byte[] RowVersion) : ICommand<EmailCampaignDto>;

[RequirePermission(CommunicationPermissions.CampaignSubmit)]
public sealed record SubmitEmailCampaignCommand(Guid CampaignId) : ICommand<WorkflowInstanceDto>;

/// <summary>API-EML-09: tạo thư riêng từng người và việc Outbox (cùng giao dịch); <paramref name="ScheduledAt"/> null = gửi ngay.</summary>
[RequirePermission(CommunicationPermissions.CampaignSchedule)]
public sealed record ScheduleEmailCampaignCommand(Guid CampaignId, byte[] RowVersion, DateTimeOffset? ScheduledAt) : ICommand<EmailCampaignDto>;

/// <summary>API-EML-10: hủy thư chưa bắt đầu gửi; thư đang/đã gửi giữ nguyên (200 kèm số liệu).</summary>
[RequirePermission(CommunicationPermissions.CampaignCancel)]
public sealed record CancelEmailCampaignCommand(Guid CampaignId, byte[] RowVersion) : ICommand<CancelCampaignResultDto>;

/// <summary>FR-EML-006: gửi thử nội dung đã cá nhân hóa của một người nhận tới địa chỉ thử; có đánh dấu, không thuộc đợt chính.</summary>
[RequirePermission(CommunicationPermissions.CampaignTestSend)]
public sealed record TestSendEmailCampaignCommand(Guid CampaignId, Guid RecipientId, string Address) : ICommand<EmailMessageDto>;

internal sealed class PublishingHandlers(
    ICommunicationDbContext db,
    ICurrentUser currentUser,
    IPermissionService permissions,
    CampaignAccess access,
    CampaignRenderer renderer,
    IDocumentsModuleApi documents,
    IWorkflowModuleApi workflow,
    TimeProvider clock) :
    ICommandHandler<PreviewEmailCampaignCommand, IReadOnlyList<EmailPreviewDto>>,
    ICommandHandler<FreezeEmailCampaignCommand, EmailCampaignDto>,
    ICommandHandler<SubmitEmailCampaignCommand, WorkflowInstanceDto>,
    ICommandHandler<ScheduleEmailCampaignCommand, EmailCampaignDto>,
    ICommandHandler<CancelEmailCampaignCommand, CancelCampaignResultDto>,
    ICommandHandler<TestSendEmailCampaignCommand, EmailMessageDto>
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<Result<IReadOnlyList<EmailPreviewDto>>> Handle(PreviewEmailCampaignCommand command, CancellationToken cancellationToken)
    {
        var campaign = await access.FindAsync(CommunicationPermissions.CampaignRead, command.CampaignId, cancellationToken);
        if (campaign is null) return CommonErrors.NotFound(nameof(EmailCampaign));

        var recipients = (await renderer.IncludedAsync(campaign.Id, cancellationToken))
            .Where(r => command.RecipientId is null || r.Id == command.RecipientId).Take(50).ToList();
        if (command.RecipientId is not null && recipients.Count == 0) return CommunicationErrors.RecipientNotIncluded;

        var files = await documents.GetVersionsAsync(recipients.SelectMany(r => r.Snapshot.Attachments).Distinct().ToList(), cancellationToken);
        return Result.Success<IReadOnlyList<EmailPreviewDto>>(recipients.Select(r =>
        {
            var rendered = CampaignRenderer.Render(campaign, r);
            return new EmailPreviewDto(r.Id, r.Address, rendered.Subject, rendered.Body, rendered.Missing,
                rendered.Attachments.Select(a => files.TryGetValue(a, out var f) ? $"{f.FileName} (v{f.VersionNumber})" : $"{a} (không tồn tại)").ToList());
        }).ToList());
    }

    public async Task<Result<EmailCampaignDto>> Handle(FreezeEmailCampaignCommand command, CancellationToken cancellationToken)
    {
        var campaign = await access.FindAsync(CommunicationPermissions.CampaignApprove, command.CampaignId, cancellationToken);
        if (campaign is null) return CommonErrors.NotFound(nameof(EmailCampaign));
        var version = db.CheckAndTrackVersion(campaign, command.RowVersion);
        if (version.IsFailure) return version.Error;
        if (campaign.Status != EmailCampaignStatus.Draft) return CommunicationErrors.CampaignNotEditable;

        var disallowed = await renderer.DisallowedVariablesAsync(campaign, cancellationToken);
        if (disallowed.Count > 0) return CommunicationErrors.VariablesNotAllowed(disallowed);
        var included = await renderer.IncludedAsync(campaign.Id, cancellationToken);
        if (included.Count == 0) return CommunicationErrors.CampaignNoRecipients;

        // UAT-X-009: chỉ rõ người và biến thiếu.
        var missing = included.Select(r => CampaignRenderer.Render(campaign, r)).Where(r => r.Missing.Count > 0)
            .ToDictionary(r => r.Recipient.Address, r => r.Missing.ToArray());
        if (missing.Count > 0) return CommunicationErrors.MissingVariables(missing);

        // FR-EML-005: đúng phiên bản tệp, trong quyền tải của người chốt; tệp gửi ra ngoài cần quyền chia sẻ.
        var denied = new Dictionary<string, string[]>();
        foreach (var file in included.SelectMany(r => r.Snapshot.Attachments).Distinct())
            if (!await documents.CanDownloadVersionAsync(file, cancellationToken)) denied[file.ToString()] = ["Ngoài quyền tải hoặc không tồn tại."];
        if (denied.Count > 0) return CommunicationErrors.AttachmentNotAllowed(denied);
        if (included.Any(r => r.EmployeeId is null && r.Snapshot.Attachments.Count > 0)
            && !await permissions.HasPermissionAsync(CommunicationPermissions.CampaignShareExternal, cancellationToken))
            return CommunicationErrors.ExternalSharingNotAllowed;

        campaign.Freeze();
        db.RecordAccess("Email_Campaign", campaign.Id, "Freeze", new { recipients = included.Count, hash = CampaignRenderer.Hash(campaign, included) });
        await db.SaveChangesAsync(cancellationToken);
        return campaign.ToDto();
    }

    public async Task<Result<WorkflowInstanceDto>> Handle(SubmitEmailCampaignCommand command, CancellationToken cancellationToken) =>
        await access.FindAsync(CommunicationPermissions.CampaignSubmit, command.CampaignId, cancellationToken) is null
            ? CommonErrors.NotFound(nameof(EmailCampaign))
            : await workflow.SubmitAsync(CampaignWorkflowResource.Type, command.CampaignId, cancellationToken);

    public async Task<Result<EmailCampaignDto>> Handle(ScheduleEmailCampaignCommand command, CancellationToken cancellationToken)
    {
        var campaign = await access.FindAsync(CommunicationPermissions.CampaignSchedule, command.CampaignId, cancellationToken);
        if (campaign is null) return CommonErrors.NotFound(nameof(EmailCampaign));
        var version = db.CheckAndTrackVersion(campaign, command.RowVersion);
        if (version.IsFailure) return version.Error;

        var now = clock.GetUtcNow();
        var at = command.ScheduledAt ?? now;
        if (at < now.AddMinutes(-1)) return CommunicationErrors.ScheduleInPast;
        if (at < now) at = now;

        var included = await renderer.IncludedAsync(campaign.Id, cancellationToken);
        campaign.Schedule(CampaignRenderer.Hash(campaign, included), at);

        var files = await documents.GetVersionsAsync(included.SelectMany(r => r.Snapshot.Attachments).Distinct().ToList(), cancellationToken);
        foreach (var rendered in included.Select(r => CampaignRenderer.Render(campaign, r)))
            db.EmailMessages.Add(EmailMessage.Create(currentUser.CompanyId, campaign.Id, rendered.Recipient.Id, rendered.Subject, rendered.Body,
                AttachmentSnapshot(rendered.Attachments, files), at));
        await db.SaveChangesAsync(cancellationToken);
        return campaign.ToDto();
    }

    public async Task<Result<CancelCampaignResultDto>> Handle(CancelEmailCampaignCommand command, CancellationToken cancellationToken)
    {
        var campaign = await access.FindAsync(CommunicationPermissions.CampaignCancel, command.CampaignId, cancellationToken);
        if (campaign is null) return CommonErrors.NotFound(nameof(EmailCampaign));
        var version = db.CheckAndTrackVersion(campaign, command.RowVersion);
        if (version.IsFailure) return version.Error;

        campaign.Cancel();
        var messages = await db.EmailMessages.Where(m => m.EmailCampaignId == campaign.Id && m.Status != EmailMessageStatus.Cancelled)
            .ToListAsync(cancellationToken);
        var cancelled = 0;
        foreach (var message in messages.Where(m => m.Status is EmailMessageStatus.Queued or EmailMessageStatus.Retry_Scheduled))
        {
            message.Cancel();
            cancelled++;
        }
        await db.SaveChangesAsync(cancellationToken);
        return new CancelCampaignResultDto(campaign.ToDto(), cancelled, messages.Count(m => m.Status == EmailMessageStatus.Sending));
    }

    public async Task<Result<EmailMessageDto>> Handle(TestSendEmailCampaignCommand command, CancellationToken cancellationToken)
    {
        var campaign = await access.FindAsync(CommunicationPermissions.CampaignTestSend, command.CampaignId, cancellationToken);
        if (campaign is null) return CommonErrors.NotFound(nameof(EmailCampaign));
        if (campaign.Status is EmailCampaignStatus.Cancelled or EmailCampaignStatus.Completed) return CommunicationErrors.CampaignNotEditable;
        if (!EmailRecipient.IsValidAddress(command.Address)) return CommunicationErrors.RecipientAddressInvalid;
        var source = await db.EmailRecipients.AsNoTracking()
            .FirstOrDefaultAsync(r => r.Id == command.RecipientId && r.EmailCampaignId == campaign.Id && r.Status == EmailRecipientStatus.Included,
                cancellationToken);
        if (source is null) return CommunicationErrors.RecipientNotIncluded;

        var rendered = CampaignRenderer.Render(campaign, source);
        if (rendered.Missing.Count > 0)
            return CommunicationErrors.MissingVariables(new Dictionary<string, string[]> { [source.Address] = rendered.Missing.ToArray() });
        foreach (var file in rendered.Attachments)
            if (!await documents.CanDownloadVersionAsync(file, cancellationToken))
                return CommunicationErrors.AttachmentNotAllowed(new Dictionary<string, string[]> { [file.ToString()] = ["Ngoài quyền tải."] });
        // Địa chỉ gửi thử là địa chỉ ngoài (không gắn nhân viên): cùng điều kiện tệp đính kèm như khi chốt (FR-EML-005).
        if (rendered.Attachments.Count > 0 && !await permissions.HasPermissionAsync(CommunicationPermissions.CampaignShareExternal, cancellationToken))
            return CommunicationErrors.ExternalSharingNotAllowed;

        // Người nhận Test không thuộc ảnh chụp đã duyệt và không tính khi hoàn tất đợt chính.
        var tester = EmailRecipient.Create(currentUser.CompanyId, campaign.Id, null, command.Address.Trim(), source.Snapshot, EmailRecipientStatus.Test);
        db.EmailRecipients.Add(tester);
        var files = await documents.GetVersionsAsync(rendered.Attachments, cancellationToken);
        // Mã người nhận có ngay sau Add (khóa Guid sinh phía ứng dụng – ADR-0003).
        var message = EmailMessage.Create(currentUser.CompanyId, campaign.Id, tester.Id,
            TemplateText.TestSubject(rendered.Subject), rendered.Body, AttachmentSnapshot(rendered.Attachments, files), clock.GetUtcNow());
        db.EmailMessages.Add(message);
        await db.SaveChangesAsync(cancellationToken);
        return message.ToDto();
    }

    /// <summary>BR-EML-01: danh sách phiên bản tệp thực tế của thư (mã, tên, checksum).</summary>
    private static string? AttachmentSnapshot(IReadOnlyList<Guid> attachments, IReadOnlyDictionary<Guid, DocumentVersionInfo> files) =>
        attachments.Count == 0 ? null
            : JsonSerializer.Serialize(attachments.Select(a => files.TryGetValue(a, out var f)
                ? new { documentVersionId = a, f.FileName, f.Checksum } : new { documentVersionId = a, FileName = "", Checksum = "" }), Json);
}

/// <summary>Đợt gửi là hồ sơ nguồn quy trình duyệt (Resource_Type = "Email_Campaign"): trình được khi đã chốt (Frozen).</summary>
internal sealed class CampaignWorkflowResource(ICommunicationDbContext db) : IWorkflowResourceProvider
{
    public const string Type = "Email_Campaign";

    public string ResourceType => Type;

    public async Task<Result<WorkflowResourceSnapshot>> GetSnapshotAsync(Guid resourceId, CancellationToken cancellationToken = default)
    {
        var campaign = await db.EmailCampaigns.AsNoTracking().FirstOrDefaultAsync(c => c.Id == resourceId, cancellationToken);
        if (campaign is null) return CommonErrors.NotFound(nameof(EmailCampaign));
        if (campaign.Status != EmailCampaignStatus.Frozen) return CommunicationErrors.CampaignNotFrozen;
        return new WorkflowResourceSnapshot(VersionOf(campaign), campaign.CreatedByUserId, Amount: null);
    }

    public static string VersionOf(EmailCampaign c) => $"{Convert.ToBase64String(c.RowVersion)}|{(c.UpdatedAt ?? c.CreatedAt).UtcTicks}";
}

/// <summary>
/// Worker: Approved → ghi hash ảnh chụp đã duyệt (BR-EML-02) nếu đợt vẫn đúng phiên bản đã trình; từ chối/trả bổ sung → về nháp để sửa.
/// Idempotent.
/// </summary>
internal sealed class CampaignWorkflowOutcome(ICommunicationDbContext db, CampaignRenderer renderer, ILogger<CampaignWorkflowOutcome> logger)
    : IWorkflowOutcomeHandler
{
    public string ResourceType => CampaignWorkflowResource.Type;

    public async Task ApplyAsync(WorkflowCompletion completion, CancellationToken cancellationToken = default)
    {
        var campaign = await db.EmailCampaigns.FirstOrDefaultAsync(c => c.Id == completion.ResourceId, cancellationToken);
        if (campaign is null || campaign.Status != EmailCampaignStatus.Frozen) return;
        if (CampaignWorkflowResource.VersionOf(campaign) != completion.ResourceVersion)
        {
            logger.LogWarning("Đợt gửi {CampaignId} đã đổi sau khi trình (quy trình {InstanceId}); cần chốt và duyệt lại.", campaign.Id, completion.InstanceId);
            return;
        }

        if (completion.Outcome == WorkflowOutcome.Approved)
            campaign.Approve(CampaignRenderer.Hash(campaign, await renderer.IncludedAsync(campaign.Id, cancellationToken)));
        else if (completion.Outcome is WorkflowOutcome.Rejected or WorkflowOutcome.Returned)
            campaign.MarkChanged();
        else return;
        await db.SaveChangesAsync(cancellationToken);
    }
}

/// <summary>Đợt gửi làm nguồn liên kết đa loại (SYS Workflow_Instance, thông báo).</summary>
internal sealed class CampaignResourceAccess(ICommunicationDbContext db, IPermissionService permissions, CampaignAccess access) : IResourceAccessProvider
{
    public string ResourceType => CampaignWorkflowResource.Type;

    public Task<bool> ExistsAsync(Guid resourceId, CancellationToken cancellationToken = default) =>
        db.EmailCampaigns.AnyAsync(c => c.Id == resourceId, cancellationToken);

    public async Task<bool> CanReadAsync(Guid resourceId, CancellationToken cancellationToken = default) =>
        await permissions.HasPermissionAsync(CommunicationPermissions.CampaignRead, cancellationToken)
        && await access.FindAsync(CommunicationPermissions.CampaignRead, resourceId, cancellationToken) is not null;
}
