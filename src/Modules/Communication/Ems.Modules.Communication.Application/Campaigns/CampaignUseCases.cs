using Ems.BuildingBlocks.Application.Errors;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Paging;
using Ems.BuildingBlocks.Application.Persistence;
using Ems.BuildingBlocks.Application.Security;
using Ems.BuildingBlocks.Application.Validation;
using Ems.Modules.Communication.Contracts;
using Ems.Modules.Communication.Domain;
using Ems.Modules.Customers.Contracts;
using Ems.Modules.Documents.Contracts;
using Ems.Modules.HumanResource.Contracts;
using Ems.Modules.Organization.Contracts;
using Ems.SharedKernel.Results;
using Ems.SharedKernel.Time;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace Ems.Modules.Communication.Application.Campaigns;

// API-EML-01..04 · FR-EML-002 (tự soạn / sửa từ mẫu không sửa mẫu gốc), FR-EML-004 (người nhận chốt: số người, địa chỉ lỗi, trùng),
// FR-EML-005 (tệp DOC dùng chung hoặc riêng từng người). Mọi thay đổi đưa đợt về nháp – phải chốt và duyệt lại (BR-EML-02).

[RequirePermission(CommunicationPermissions.CampaignRead)]
public sealed record ListEmailCampaignsQuery(PageRequest Page, string? Search, EmailCampaignStatus? Status) : IQuery<PagedResult<EmailCampaignDto>>;

[RequirePermission(CommunicationPermissions.CampaignRead)]
public sealed record GetEmailCampaignQuery(Guid Id) : IQuery<EmailCampaignDetailDto>;

[RequirePermission(CommunicationPermissions.CampaignRead)]
public sealed record ListEmailRecipientsQuery(Guid CampaignId, EmailRecipientStatus? Status) : IQuery<IReadOnlyList<EmailRecipientDto>>;

/// <summary>API-EML-02. Từ mẫu: chỉ phiên bản đang phát hành; Subject/Body trống = lấy nguyên văn mẫu (bản sao).</summary>
[RequirePermission(CommunicationPermissions.CampaignCreate)]
public sealed record CreateEmailCampaignCommand(Guid? TemplateVersionId, string? Subject, string? Body) : ICommand<EmailCampaignDto>;

/// <summary>API-EML-04 (If-Match).</summary>
[RequirePermission(CommunicationPermissions.CampaignUpdate)]
public sealed record UpdateEmailCampaignCommand(Guid Id, byte[] RowVersion, string Subject, string Body) : ICommand<EmailCampaignDto>;

[RequirePermission(CommunicationPermissions.CampaignUpdate)]
public sealed record AddEmailRecipientsCommand(Guid CampaignId, IReadOnlyList<Guid>? EmployeeIds, Guid? DepartmentId, IReadOnlyList<string>? Addresses,
    IReadOnlyDictionary<string, string?>? Values, IReadOnlyList<Guid>? ContactIds = null, IReadOnlyList<Guid>? CustomerIds = null,
    string? CustomerSegment = null) : ICommand<AddRecipientsResultDto>;

[RequirePermission(CommunicationPermissions.CampaignUpdate)]
public sealed record RemoveEmailRecipientCommand(Guid CampaignId, Guid RecipientId) : ICommand<EmailRecipientDto>;

/// <summary>Giá trị biến nhập tay riêng một người nhận (FR-EML-003).</summary>
[RequirePermission(CommunicationPermissions.CampaignUpdate)]
public sealed record SetEmailRecipientValuesCommand(Guid CampaignId, Guid RecipientId, IReadOnlyDictionary<string, string?> Values)
    : ICommand<EmailRecipientDto>;

/// <summary>FR-EML-005: tệp DOC (phải trong quyền tải của người soạn) cho mọi người nhận hoặc riêng một người.</summary>
[RequirePermission(CommunicationPermissions.CampaignUpdate)]
public sealed record AddEmailAttachmentCommand(Guid CampaignId, Guid DocumentVersionId, Guid? RecipientId) : ICommand<int>;

internal sealed class SetEmailRecipientValuesValidator : AbstractValidator<SetEmailRecipientValuesCommand>
{
    public SetEmailRecipientValuesValidator() => RuleFor(x => x.Values).NotNull().WithMessage(_ => Texts.T("Thiếu giá trị biến (values)."));
}

internal sealed class CreateEmailCampaignValidator : AbstractValidator<CreateEmailCampaignCommand>
{
    public CreateEmailCampaignValidator()
    {
        RuleFor(x => x.TemplateVersionId).OptionalId();
        RuleFor(x => x.Subject).OptionalText(500);
        RuleFor(x => x).Must(x => x.TemplateVersionId.HasValue || (!string.IsNullOrWhiteSpace(x.Subject) && !string.IsNullOrWhiteSpace(x.Body)))
            .WithName("Subject").WithMessage(_ => Texts.T("Tự soạn cần tiêu đề và nội dung, hoặc chọn phiên bản mẫu."));
    }
}

internal sealed class UpdateEmailCampaignValidator : AbstractValidator<UpdateEmailCampaignCommand>
{
    public UpdateEmailCampaignValidator()
    {
        RuleFor(x => x.Subject).RequiredText(500);
        RuleFor(x => x.Body).Must(b => !string.IsNullOrWhiteSpace(b)).WithMessage(_ => Texts.T("Trường Body là bắt buộc."));
    }
}

internal sealed class CampaignQueryHandlers(ICommunicationDbContext db, CampaignAccess access) :
    IQueryHandler<ListEmailCampaignsQuery, PagedResult<EmailCampaignDto>>,
    IQueryHandler<GetEmailCampaignQuery, EmailCampaignDetailDto>,
    IQueryHandler<ListEmailRecipientsQuery, IReadOnlyList<EmailRecipientDto>>
{
    private static readonly SortMap<EmailCampaign> Sort = new SortMap<EmailCampaign>()
        .Add("subject", c => c.Subject).Add("status", c => c.Status).Add("scheduledAt", c => c.ScheduledAt).Add("createdAt", c => c.CreatedAt)
        .Default("-createdAt");

    public async Task<Result<PagedResult<EmailCampaignDto>>> Handle(ListEmailCampaignsQuery query, CancellationToken cancellationToken)
    {
        var search = query.Search?.Trim();
        return await (await access.VisibleAsync(CommunicationPermissions.CampaignRead, cancellationToken)).AsNoTracking()
            .WhereIf(!string.IsNullOrEmpty(search), c => c.Subject.Contains(search!))
            .WhereIf(query.Status.HasValue, c => c.Status == query.Status)
            .ToPageAsync(query.Page, Sort, EmailCampaignMappings.Projection, cancellationToken);
    }

    public async Task<Result<EmailCampaignDetailDto>> Handle(GetEmailCampaignQuery query, CancellationToken cancellationToken)
    {
        var campaign = await (await access.VisibleAsync(CommunicationPermissions.CampaignRead, cancellationToken)).AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == query.Id, cancellationToken);
        if (campaign is null) return CommonErrors.NotFound(nameof(EmailCampaign));

        var recipients = await db.EmailRecipients.AsNoTracking().Where(r => r.EmailCampaignId == campaign.Id)
            .GroupBy(r => r.Status).Select(g => new { g.Key, Count = g.Count() }).ToListAsync(cancellationToken);
        var messages = await db.EmailMessages.AsNoTracking().Where(m => m.EmailCampaignId == campaign.Id)
            .GroupBy(m => m.Status).Select(g => new { g.Key, Count = g.Count() }).ToListAsync(cancellationToken);
        return new EmailCampaignDetailDto(campaign.ToDto(),
            recipients.ToDictionary(r => r.Key.ToString(), r => r.Count), messages.ToDictionary(m => m.Key.ToString(), m => m.Count));
    }

    public async Task<Result<IReadOnlyList<EmailRecipientDto>>> Handle(ListEmailRecipientsQuery query, CancellationToken cancellationToken)
    {
        if (await access.FindAsync(CommunicationPermissions.CampaignRead, query.CampaignId, cancellationToken) is null)
            return CommonErrors.NotFound(nameof(EmailCampaign));
        var items = await db.EmailRecipients.AsNoTracking().Where(r => r.EmailCampaignId == query.CampaignId)
            .WhereIf(query.Status.HasValue, r => r.Status == query.Status)
            .OrderBy(r => r.Address).Select(EmailRecipientMappings.Projection).ToListAsync(cancellationToken);
        return Result.Success<IReadOnlyList<EmailRecipientDto>>(items);
    }
}

internal sealed class CampaignCommandHandlers(
    ICommunicationDbContext db,
    ICurrentUser currentUser,
    CampaignAccess access,
    IHumanResourceModuleApi humanResource,
    IOrganizationModuleApi organization,
    IDocumentsModuleApi documents,
    ICustomerModuleApi customers,
    TimeProvider clock) :
    ICommandHandler<CreateEmailCampaignCommand, EmailCampaignDto>,
    ICommandHandler<UpdateEmailCampaignCommand, EmailCampaignDto>,
    ICommandHandler<AddEmailRecipientsCommand, AddRecipientsResultDto>,
    ICommandHandler<RemoveEmailRecipientCommand, EmailRecipientDto>,
    ICommandHandler<SetEmailRecipientValuesCommand, EmailRecipientDto>,
    ICommandHandler<AddEmailAttachmentCommand, int>
{
    public async Task<Result<EmailCampaignDto>> Handle(CreateEmailCampaignCommand command, CancellationToken cancellationToken)
    {
        string subject, body;
        if (command.TemplateVersionId is { } versionId)
        {
            var version = await db.EmailTemplateVersions.AsNoTracking().FirstOrDefaultAsync(v => v.Id == versionId, cancellationToken);
            if (version is null) return CommonErrors.ReferenceNotFound(nameof(EmailTemplateVersion), "emailTemplateVersionId");
            if (version.Status != EmailTemplateVersionStatus.Active) return CommunicationErrors.TemplateVersionNotActive;
            if (!await db.EmailTemplates.AnyAsync(t => t.Id == version.EmailTemplateId && t.Status == EmailTemplateStatus.Active, cancellationToken))
                return CommunicationErrors.TemplateInactive;
            subject = string.IsNullOrWhiteSpace(command.Subject) ? version.Subject : command.Subject;
            body = string.IsNullOrWhiteSpace(command.Body) ? version.Body : command.Body;
            var disallowed = TemplateText.VariablesIn(subject, body).Except(version.Variables).ToList();
            if (disallowed.Count > 0) return CommunicationErrors.VariablesNotAllowed(disallowed);
        }
        else
        {
            subject = command.Subject!;
            body = command.Body!;
        }

        var campaign = EmailCampaign.Create(currentUser.CompanyId, command.TemplateVersionId, subject, body);
        db.EmailCampaigns.Add(campaign);
        await db.SaveChangesAsync(cancellationToken);
        return campaign.ToDto();
    }

    public async Task<Result<EmailCampaignDto>> Handle(UpdateEmailCampaignCommand command, CancellationToken cancellationToken)
    {
        var campaign = await access.FindAsync(CommunicationPermissions.CampaignUpdate, command.Id, cancellationToken);
        if (campaign is null) return CommonErrors.NotFound(nameof(EmailCampaign));
        var version = db.CheckAndTrackVersion(campaign, command.RowVersion);
        if (version.IsFailure) return version.Error;

        campaign.UpdateContent(command.Subject, command.Body);
        var renderer = new CampaignRenderer(db);
        var disallowed = await renderer.DisallowedVariablesAsync(campaign, cancellationToken);
        if (disallowed.Count > 0) return CommunicationErrors.VariablesNotAllowed(disallowed);
        await db.SaveChangesAsync(cancellationToken);
        return campaign.ToDto();
    }

    public async Task<Result<AddRecipientsResultDto>> Handle(AddEmailRecipientsCommand command, CancellationToken cancellationToken)
    {
        var campaign = await EditableAsync(command.CampaignId, cancellationToken);
        if (campaign.IsFailure) return campaign.Error;

        var today = clock.GetLocalToday();
        var employeeIds = (command.EmployeeIds ?? []).ToHashSet();
        if (command.DepartmentId is { } departmentId)
        {
            // BR-EML-02: nhóm động được chốt thành danh sách cụ thể tại thời điểm chọn.
            if (!await organization.DepartmentExistsAsync(departmentId, cancellationToken)) return CommonErrors.ReferenceNotFound("Department", "departmentId");
            employeeIds.UnionWith(await humanResource.GetPrimaryEmployeeIdsAsync(departmentId, today, cancellationToken));
        }

        var contacts = await humanResource.GetEmployeeContactsAsync(employeeIds, today, cancellationToken);
        if (contacts.Count != employeeIds.Count) return CommonErrors.ReferenceNotFound("Employee", "employeeIds");
        var departmentNames = await organization.GetDepartmentsAsync(
            contacts.Where(c => c.PrimaryDepartmentId != null).Select(c => c.PrimaryDepartmentId!.Value).Distinct().ToList(), cancellationToken);

        // FR-CRM-006: người liên hệ khách hàng (theo phạm vi xem CRM của người soạn), chốt danh sách lúc thêm (BR-EML-02).
        IReadOnlyList<ContactRecipient> customerContacts = [];
        if (command.ContactIds is { Count: > 0 } || command.CustomerIds is { Count: > 0 } || !string.IsNullOrWhiteSpace(command.CustomerSegment))
        {
            var found = await customers.GetContactRecipientsAsync(command.ContactIds ?? [], command.CustomerIds ?? [], command.CustomerSegment,
                cancellationToken);
            if (found.IsFailure) return found.Error;
            customerContacts = found.Value;
        }

        var existing = await db.EmailRecipients.Where(r => r.EmailCampaignId == campaign.Value.Id && r.Status == EmailRecipientStatus.Included)
            .Select(r => r.Address).ToListAsync(cancellationToken);
        var taken = existing.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var shared = command.Values ?? new Dictionary<string, string?>();
        var added = new List<EmailRecipient>();

        EmailRecipient Add(Guid? employeeId, string? address, IReadOnlyDictionary<string, string?> builtIn, Guid? contactId = null)
        {
            var trimmed = address?.Trim() ?? string.Empty;
            var status = !EmailRecipient.IsValidAddress(trimmed) ? EmailRecipientStatus.Invalid_Address
                : !taken.Add(trimmed) ? EmailRecipientStatus.Duplicate
                : EmailRecipientStatus.Included;
            var snapshot = PersonalizationSnapshot.Empty.With(builtIn).With(shared);
            var recipient = EmailRecipient.Create(currentUser.CompanyId, campaign.Value.Id, employeeId,
                string.IsNullOrEmpty(trimmed) ? "(không có địa chỉ)" : trimmed[..Math.Min(trimmed.Length, 320)], snapshot, status, contactId);
            added.Add(recipient);
            return recipient;
        }

        foreach (var contact in contacts.OrderBy(c => c.Code))
        {
            var department = contact.PrimaryDepartmentId is { } d ? departmentNames.GetValueOrDefault(d)?.Name : null;
            Add(contact.EmployeeId, contact.Email, new Dictionary<string, string?>
            {
                ["Employee_Code"] = contact.Code, ["Employee_Name"] = contact.Name, ["Email"] = contact.Email, ["Department_Name"] = department,
            });
        }
        foreach (var contact in customerContacts.OrderBy(c => c.CustomerName).ThenBy(c => c.ContactName))
            Add(null, contact.Email, new Dictionary<string, string?>
            {
                ["Contact_Name"] = contact.ContactName, ["Customer_Name"] = contact.CustomerName, ["Email"] = contact.Email,
            }, contact.ContactId);
        foreach (var address in command.Addresses ?? [])
            Add(null, address, new Dictionary<string, string?> { ["Email"] = address?.Trim() });

        db.EmailRecipients.AddRange(added);
        campaign.Value.MarkChanged();
        db.LockForUpdate(campaign.Value);
        await db.SaveChangesAsync(cancellationToken);
        return new AddRecipientsResultDto(added.Count(r => r.Status == EmailRecipientStatus.Included),
            added.Count(r => r.Status == EmailRecipientStatus.Invalid_Address), added.Count(r => r.Status == EmailRecipientStatus.Duplicate),
            added.Select(r => r.ToDto()).ToList());
    }

    public async Task<Result<EmailRecipientDto>> Handle(RemoveEmailRecipientCommand command, CancellationToken cancellationToken)
    {
        var loaded = await RecipientAsync(command.CampaignId, command.RecipientId, cancellationToken);
        if (loaded.IsFailure) return loaded.Error;
        loaded.Value.Recipient.Remove();
        loaded.Value.Campaign.MarkChanged();
        db.LockForUpdate(loaded.Value.Campaign);
        await db.SaveChangesAsync(cancellationToken);
        return loaded.Value.Recipient.ToDto();
    }

    public async Task<Result<EmailRecipientDto>> Handle(SetEmailRecipientValuesCommand command, CancellationToken cancellationToken)
    {
        var invalid = command.Values.Keys.Where(k => !TemplateText.IsValidName(k)).ToList();
        if (invalid.Count > 0) return CommunicationErrors.VariableNameInvalid;
        var loaded = await RecipientAsync(command.CampaignId, command.RecipientId, cancellationToken);
        if (loaded.IsFailure) return loaded.Error;
        if (!loaded.Value.Recipient.IsIncluded) return CommunicationErrors.RecipientNotIncluded;

        loaded.Value.Recipient.ChangeSnapshot(loaded.Value.Recipient.Snapshot.With(command.Values));
        loaded.Value.Campaign.MarkChanged();
        db.LockForUpdate(loaded.Value.Campaign);
        await db.SaveChangesAsync(cancellationToken);
        return loaded.Value.Recipient.ToDto();
    }

    public async Task<Result<int>> Handle(AddEmailAttachmentCommand command, CancellationToken cancellationToken)
    {
        var campaign = await EditableAsync(command.CampaignId, cancellationToken);
        if (campaign.IsFailure) return campaign.Error;
        // FR-EML-005: chỉ đính kèm tệp người soạn được tải theo quyền DOC (kiểm tra lại khi chốt).
        if (!await documents.CanDownloadVersionAsync(command.DocumentVersionId, cancellationToken))
            return CommunicationErrors.AttachmentNotAllowed(new Dictionary<string, string[]> { ["documentVersionId"] = [command.DocumentVersionId.ToString()] });

        var targets = await db.EmailRecipients
            .Where(r => r.EmailCampaignId == campaign.Value.Id && r.Status == EmailRecipientStatus.Included
                        && (command.RecipientId == null || r.Id == command.RecipientId))
            .ToListAsync(cancellationToken);
        if (command.RecipientId is not null && targets.Count == 0) return CommunicationErrors.RecipientNotIncluded;

        foreach (var recipient in targets) recipient.ChangeSnapshot(recipient.Snapshot.WithAttachment(command.DocumentVersionId));
        campaign.Value.MarkChanged();
        db.LockForUpdate(campaign.Value);
        await db.SaveChangesAsync(cancellationToken);
        return targets.Count;
    }

    private async Task<Result<EmailCampaign>> EditableAsync(Guid campaignId, CancellationToken cancellationToken)
    {
        var campaign = await access.FindAsync(CommunicationPermissions.CampaignUpdate, campaignId, cancellationToken);
        if (campaign is null) return CommonErrors.NotFound(nameof(EmailCampaign));
        if (!campaign.IsEditable) return CommunicationErrors.CampaignNotEditable;
        return campaign;
    }

    private async Task<Result<(EmailCampaign Campaign, EmailRecipient Recipient)>> RecipientAsync(Guid campaignId, Guid recipientId,
        CancellationToken cancellationToken)
    {
        var campaign = await EditableAsync(campaignId, cancellationToken);
        if (campaign.IsFailure) return campaign.Error;
        var recipient = await db.EmailRecipients.FirstOrDefaultAsync(r => r.Id == recipientId && r.EmailCampaignId == campaignId, cancellationToken);
        if (recipient is null) return CommonErrors.NotFound(nameof(EmailRecipient));
        return (campaign.Value, recipient);
    }
}
