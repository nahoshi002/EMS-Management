using System.Net;
using Ems.BuildingBlocks.Application.Errors;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Persistence;
using Ems.BuildingBlocks.Application.Security;
using Ems.BuildingBlocks.Application.Validation;
using Ems.Modules.Communication.Contracts;
using Ems.Modules.Customers.Contracts;
using Ems.Modules.Customers.Domain;
using Ems.Modules.Purchase.Contracts;
using Ems.SharedKernel.Results;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace Ems.Modules.Customers.Application.Care;

// Chăm sóc khách hàng (chốt 2026-11-14): thông tin chăm sóc của người liên hệ (ngày sinh, Zalo), đồng ý nhận tin theo kênh (NĐ 13/2023, NĐ 91/2020 –
// tin chăm sóc chỉ gửi người đã đồng ý; thông báo giao dịch như phản hồi khiếu nại không qua đây), gửi tin SMS / Zalo OA qua EML.

[RequirePermission(CustomerPermissions.CustomerRead)]
public sealed record GetContactCareQuery(Guid ContactId) : IQuery<ContactCareDto>;

[RequirePermission(CustomerPermissions.ContactManage)]
public sealed record SaveContactDetailCommand(Guid ContactId, DateOnly? BirthDate, string? ZaloUserId) : ICommand<ContactCareDto>;

[RequirePermission(CustomerPermissions.ContactManage)]
public sealed record RecordConsentCommand(Guid ContactId, string Channel, bool Granted, string Source) : ICommand<ContactCareDto>;

[RequirePermission(CustomerPermissions.MessageSend)]
/// <param name="Channel">Sms, Zalo (tin Tư vấn OA) hoặc Zalo_Template (tin mẫu ZBS – tính phí, cần <paramref name="ZaloTemplateId"/>).</param>
/// <param name="Body">Nội dung (Zalo_Template: điền vào biến {{Message}} nếu mẫu dùng, có thể trống).</param>
public sealed record SendCareMessageCommand(Guid CustomerId, string Channel, IReadOnlyList<Guid> ContactIds, string Body, Guid? ZaloTemplateId = null)
    : ICommand<IReadOnlyList<CareMessageOutcomeDto>>;

[RequirePermission(CustomerPermissions.CustomerRead)]
public sealed record ListCustomerMessagesQuery(Guid CustomerId) : IQuery<IReadOnlyList<CustomerMessageDto>>;

internal sealed class RecordConsentValidator : AbstractValidator<RecordConsentCommand>
{
    public RecordConsentValidator()
    {
        RuleFor(x => x.Channel).IsEnumName(typeof(ContactConsentChannel), caseSensitive: true);
        RuleFor(x => x.Source).RequiredText(300);
    }
}

internal sealed class SendCareMessageValidator : AbstractValidator<SendCareMessageCommand>
{
    public SendCareMessageValidator()
    {
        RuleFor(x => x.Channel).Must(c => c is "Sms" or "Zalo" or "Zalo_Template").WithMessage(_ => Texts.T("Kênh Sms, Zalo hoặc Zalo_Template (email dùng đợt email)."));
        RuleFor(x => x.ContactIds).NotEmpty().WithMessage(_ => Texts.T("Chọn người nhận."));
        RuleFor(x => x.Body).RequiredText(1000).When(x => x.Channel != "Zalo_Template");
        RuleFor(x => x.Body).MaximumLength(1000).When(x => x.Channel == "Zalo_Template");
        RuleFor(x => x.ZaloTemplateId).NotNull().WithMessage(_ => Texts.T("Chọn mẫu tin ZBS.")).When(x => x.Channel == "Zalo_Template");
    }
}

/// <summary>Gửi tin chăm sóc theo kênh cho người liên hệ: kiểm đồng ý hiện hành, địa chỉ kênh, điền biến; dùng cho gửi tay và chương trình tự động.</summary>
public sealed class CareMessaging(ICustomersDbContext db, IChannelMessageSender channels, ISystemEmailSender emails)
{
    /// <summary>Trạng thái đồng ý hiện hành (dòng mới nhất) theo (người liên hệ, kênh).</summary>
    public async Task<Dictionary<(Guid, ContactConsentChannel), ContactConsentStatus>> ConsentsAsync(IReadOnlyCollection<Guid> contactIds,
        CancellationToken cancellationToken)
    {
        var rows = await db.ContactConsents.AsNoTracking().Where(c => contactIds.Contains(c.ContactId)).ToListAsync(cancellationToken);
        return rows.GroupBy(r => (r.ContactId, r.Channel))
            .ToDictionary(g => g.Key, g => g.OrderByDescending(r => r.RecordedAt).ThenByDescending(r => r.CreatedAt).First().Status);
    }

    public static string Fill(string template, string contactName, string customerName) =>
        template.Replace("{{Contact_Name}}", contactName).Replace("{{Customer_Name}}", customerName);

    /// <summary>
    /// Gửi một tin tới một người liên hệ qua <paramref name="channel"/> (Email / Sms / Zalo) nếu đã đồng ý và có địa chỉ. Trả kết quả và mã tin.
    /// Zalo (2026-11-23): có <paramref name="zaloTemplateId"/> → tin mẫu ZBS qua số điện thoại (tính phí); không có → tin Tư vấn tới Zalo user id, kèm số
    /// điện thoại để chuyển sang mẫu dự phòng khi người nhận không tương tác 7 ngày. Đồng ý dùng chung kênh Zalo.
    /// </summary>
    public async Task<(string Outcome, Guid? MessageId)> SendAsync(Contact contact, ContactConsentChannel channel, string subject, string body,
        IReadOnlyDictionary<(Guid, ContactConsentChannel), ContactConsentStatus> consents, string sourceType, Guid? sourceId, CancellationToken cancellationToken,
        string? customerName = null, Guid? zaloTemplateId = null)
    {
        // Chưa từng ghi nhận = chưa đồng ý (không dùng giá trị mặc định của enum – Granted là phần tử đầu).
        if (!consents.TryGetValue((contact.Id, channel), out var consent) || consent != ContactConsentStatus.Granted) return ("No_Consent", null);
        if (channel == ContactConsentChannel.Email)
        {
            if (string.IsNullOrWhiteSpace(contact.Email)) return ("No_Address", null);
            var html = $"<p>{WebUtility.HtmlEncode(body).Replace("{", "&#123;").Replace("}", "&#125;").Replace("\n", "<br/>")}</p>";
            var sent = await emails.SendAsync(new SystemEmailRequest(contact.Email, subject, html, contact.Id, sourceType, sourceId ?? contact.Id,
                "Chăm sóc khách hàng"), cancellationToken);
            return sent.IsSuccess ? ("Queued", sent.Value) : (sent.Error.Code, null);
        }
        var template = channel == ContactConsentChannel.Zalo && zaloTemplateId is not null;
        var address = channel == ContactConsentChannel.Sms || template
            ? contact.Phone
            : (await db.ContactDetails.AsNoTracking().FirstOrDefaultAsync(d => d.ContactId == contact.Id, cancellationToken))?.ZaloUserId;
        if (string.IsNullOrWhiteSpace(address)) return ("No_Address", null);
        var channelName = template ? "Zalo_Template" : channel.ToString();
        if (!channels.IsEnabled(channelName)) return ("Channel_Disabled", null);
        var variables = channel == ContactConsentChannel.Sms ? null
            : new Dictionary<string, string> { ["Contact_Name"] = contact.Name, ["Customer_Name"] = customerName ?? "", ["Message"] = body };
        var queued = await channels.QueueAsync(new ChannelMessageRequest(channelName, address, body, contact.Id, sourceType, sourceId,
            template ? zaloTemplateId : null, variables, channel == ContactConsentChannel.Zalo && !template ? contact.Phone : null), cancellationToken);
        if (queued.IsSuccess) return ("Queued", queued.Value);
        var failed = queued.Error.Code switch
        {
            "EML_CHANNEL_DISABLED" => "Channel_Disabled",
            "EML_ZALO_TEMPLATE_NOT_USABLE" => "Template_Unusable",
            _ => "Invalid_Address",
        };
        return (failed, null);
    }
}

internal sealed class ContactCareHandlers(
    ICustomersDbContext db,
    ICurrentUser currentUser,
    CustomerAccess access,
    CareMessaging messaging,
    IChannelMessageSender channels,
    IPurchaseModuleApi partners,
    TimeProvider clock) :
    IQueryHandler<GetContactCareQuery, ContactCareDto>,
    ICommandHandler<SaveContactDetailCommand, ContactCareDto>,
    ICommandHandler<RecordConsentCommand, ContactCareDto>,
    ICommandHandler<SendCareMessageCommand, IReadOnlyList<CareMessageOutcomeDto>>,
    IQueryHandler<ListCustomerMessagesQuery, IReadOnlyList<CustomerMessageDto>>
{
    public async Task<Result<ContactCareDto>> Handle(GetContactCareQuery query, CancellationToken cancellationToken)
    {
        var contact = await ContactAsync(query.ContactId, CustomerPermissions.CustomerRead, cancellationToken);
        return contact is null ? CommonErrors.NotFound(nameof(Contact)) : await ViewAsync(contact.Id, cancellationToken);
    }

    public async Task<Result<ContactCareDto>> Handle(SaveContactDetailCommand command, CancellationToken cancellationToken)
    {
        var contact = await ContactAsync(command.ContactId, CustomerPermissions.ContactManage, cancellationToken);
        if (contact is null) return CommonErrors.NotFound(nameof(Contact));
        if (command.BirthDate is { } birth && (birth > DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime) || birth.Year < 1900))
            return Error.Validation("birthDate", "Ngày sinh không hợp lệ.");
        var detail = await db.ContactDetails.FirstOrDefaultAsync(d => d.ContactId == contact.Id, cancellationToken);
        if (detail is null) db.ContactDetails.Add(detail = ContactDetail.Create(currentUser.CompanyId, contact.Id));
        detail.Update(command.BirthDate, command.ZaloUserId);
        await db.SaveChangesAsync(cancellationToken);
        return await ViewAsync(contact.Id, cancellationToken);
    }

    public async Task<Result<ContactCareDto>> Handle(RecordConsentCommand command, CancellationToken cancellationToken)
    {
        var contact = await ContactAsync(command.ContactId, CustomerPermissions.ContactManage, cancellationToken);
        if (contact is null) return CommonErrors.NotFound(nameof(Contact));
        var channel = Enum.Parse<ContactConsentChannel>(command.Channel);
        // "Hiện hành" = ghi nhận mới nhất: bảo đảm thời điểm tăng dần dù hai lần ghi trùng thời điểm đồng hồ.
        var last = await db.ContactConsents.AsNoTracking().Where(c => c.ContactId == contact.Id && c.Channel == channel)
            .MaxAsync(c => (DateTimeOffset?)c.RecordedAt, cancellationToken);
        var now = clock.GetUtcNow();
        var at = last is { } previous && previous >= now ? previous.AddTicks(1) : now;
        db.ContactConsents.Add(ContactConsent.Create(currentUser.CompanyId, contact.Id, channel, command.Granted, command.Source.Trim(), at));
        await db.SaveChangesAsync(cancellationToken);
        return await ViewAsync(contact.Id, cancellationToken);
    }

    public async Task<Result<IReadOnlyList<CareMessageOutcomeDto>>> Handle(SendCareMessageCommand command, CancellationToken cancellationToken)
    {
        var customer = await db.Customers.AsNoTracking().FirstOrDefaultAsync(c => c.Id == command.CustomerId, cancellationToken);
        if (customer is null || !await access.CanAccessAsync(db, CustomerPermissions.MessageSend, customer.Id, cancellationToken))
            return CommonErrors.NotFound(nameof(Customer));
        if (!customer.IsActive) return CustomerErrors.CustomerNotActive;
        var ids = command.ContactIds.Distinct().ToList();
        var contacts = await db.Contacts.AsNoTracking().Where(c => ids.Contains(c.Id) && c.PartnerId == customer.PartnerId).ToListAsync(cancellationToken);
        if (contacts.Count != ids.Count) return CommonErrors.ReferenceNotFound(nameof(Contact), "contactIds");
        if (contacts.Any(c => !c.IsActive)) return CustomerErrors.ContactInactive;
        var partner = (await partners.GetPartnerProfilesAsync([customer.PartnerId], cancellationToken)).GetValueOrDefault(customer.PartnerId);
        // Tin mẫu ZBS dùng đồng ý kênh Zalo (quyết định 2026-11-23).
        var template = command.Channel == "Zalo_Template";
        var channel = template ? ContactConsentChannel.Zalo : Enum.Parse<ContactConsentChannel>(command.Channel);
        var consents = await messaging.ConsentsAsync(ids, cancellationToken);
        var results = new List<CareMessageOutcomeDto>();
        foreach (var contact in contacts)
        {
            var (outcome, id) = await messaging.SendAsync(contact, channel, "", CareMessaging.Fill((command.Body ?? "").Trim(), contact.Name, partner?.Name ?? ""),
                consents, "Customer", customer.Id, cancellationToken, partner?.Name, template ? command.ZaloTemplateId : null);
            results.Add(new CareMessageOutcomeDto(contact.Id, outcome, id));
        }
        db.RecordAccess("Customer", customer.Id, "Care_Message", new { channel = command.Channel, queued = results.Count(r => r.Outcome == "Queued"), total = results.Count });
        await db.SaveChangesAsync(cancellationToken);
        return results;
    }

    public async Task<Result<IReadOnlyList<CustomerMessageDto>>> Handle(ListCustomerMessagesQuery query, CancellationToken cancellationToken)
    {
        var customer = await db.Customers.AsNoTracking().FirstOrDefaultAsync(c => c.Id == query.CustomerId, cancellationToken);
        if (customer is null || !await access.CanAccessAsync(db, CustomerPermissions.CustomerRead, customer.Id, cancellationToken))
            return CommonErrors.NotFound(nameof(Customer));
        var contacts = await db.Contacts.AsNoTracking().Where(c => c.PartnerId == customer.PartnerId).ToDictionaryAsync(c => c.Id, c => c.Name, cancellationToken);
        var messages = await channels.GetForContactsAsync(contacts.Keys.ToList(), cancellationToken);
        return messages.Select(m => new CustomerMessageDto(m.Id, m.Channel, m.Address, m.Body, m.Status, m.ContactId,
            m.ContactId is { } c ? contacts.GetValueOrDefault(c) : null, m.CreatedAt, m.SentAt, m.LastError)).ToList();
    }

    private async Task<Contact?> ContactAsync(Guid contactId, string permission, CancellationToken cancellationToken)
    {
        var contact = await db.Contacts.AsNoTracking().FirstOrDefaultAsync(c => c.Id == contactId, cancellationToken);
        if (contact is null) return null;
        var customer = await db.Customers.AsNoTracking().FirstOrDefaultAsync(c => c.PartnerId == contact.PartnerId && c.Status != CustomerStatus.Merged,
            cancellationToken);
        return customer is not null && await access.CanAccessAsync(db, permission, customer.Id, cancellationToken) ? contact : null;
    }

    private async Task<ContactCareDto> ViewAsync(Guid contactId, CancellationToken cancellationToken)
    {
        var detail = await db.ContactDetails.AsNoTracking().FirstOrDefaultAsync(d => d.ContactId == contactId, cancellationToken);
        var history = await db.ContactConsents.AsNoTracking().Where(c => c.ContactId == contactId).OrderByDescending(c => c.RecordedAt).ThenByDescending(c => c.CreatedAt)
            .ToListAsync(cancellationToken);
        var dto = history.Select(h => new ConsentStateDto(h.Channel.ToString(), h.Status.ToString(), h.Source, h.RecordedAt)).ToList();
        return new ContactCareDto(contactId, detail?.BirthDate, detail?.ZaloUserId, dto.GroupBy(d => d.Channel).Select(g => g.First()).ToList(), dto);
    }
}
