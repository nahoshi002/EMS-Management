using System.Security.Cryptography;
using System.Text;
using Ems.BuildingBlocks.Application.Errors;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Paging;
using Ems.BuildingBlocks.Application.Persistence;
using Ems.BuildingBlocks.Application.Security;
using Ems.BuildingBlocks.Application.Validation;
using Ems.BuildingBlocks.Application.Workflow;
using Ems.Modules.Customers.Contracts;
using Ems.Modules.Customers.Domain;
using Ems.Modules.Documents.Contracts;
using Ems.Modules.Finance.Contracts;
using Ems.Modules.Platform.Contracts;
using Ems.Modules.Purchase.Contracts;
using Ems.SharedKernel.Results;
using Ems.SharedKernel.Time;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Ems.Modules.Customers.Application.Profiles;

// FR-CRM-001 (cá nhân/tổ chức, người liên hệ, phân nhóm, người phụ trách; cảnh báo trùng; hợp nhất cần quyền – UAT-107), FR-CRM-002 (đối tác dùng chung,
// tách vai trò – UAT-108), FR-CRM-005 (hợp đồng, công nợ theo quyền – UAT-111), API-CRM-01..05, CL11, UI-CRM-01.

[RequirePermission(CustomerPermissions.CustomerRead)]
/// <summary>Search: theo mã/tên/mã số thuế đối tác hoặc nhóm khách hàng.</summary>
/// <param name="CreatedFrom">Tạo từ ngày (giờ Việt Nam) – thẻ trang chủ CRM.New_Customers_Month.</param>
public sealed record ListCustomersQuery(PageRequest Page, CustomerStatus? Status, string? Segment, Guid? OwnerUserId, string? Search = null,
    DateOnly? CreatedFrom = null) : IQuery<PagedResult<CustomerListItemDto>>;

[RequirePermission(CustomerPermissions.CustomerRead)]
public sealed record GetCustomerQuery(Guid Id) : IQuery<CustomerDetailDto>;

/// <summary>FR-CRM-001: hồ sơ có thể trùng theo mã số thuế, email đối tác, email/điện thoại người liên hệ.</summary>
[RequirePermission(CustomerPermissions.CustomerRead)]
public sealed record FindDuplicatesQuery(string? TaxNumber, string? Email, string? Phone) : IQuery<IReadOnlyList<DuplicateCandidateDto>>;

/// <summary>API-CRM-02: hồ sơ nháp trên đối tác có sẵn hoặc đối tác mới.</summary>
[RequirePermission(CustomerPermissions.CustomerCreate)]
public sealed record CreateCustomerCommand(Guid? PartnerId, NewPartnerRequest? NewPartner, Guid OwnerEmployeeId, string? Segment, bool ConfirmDuplicate)
    : ICommand<CustomerDetailDto>;

/// <summary>API-CRM-04 (If-Match): người phụ trách, nhóm khách hàng.</summary>
[RequirePermission(CustomerPermissions.CustomerUpdate)]
public sealed record UpdateCustomerCommand(Guid Id, byte[] RowVersion, Guid OwnerEmployeeId, string? Segment) : ICommand<CustomerDetailDto>;

/// <summary>API-CRM-05: trình hồ sơ nháp qua SYS (202).</summary>
[RequirePermission(CustomerPermissions.CustomerSubmit)]
public sealed record SubmitCustomerCommand(Guid Id) : ICommand<WorkflowInstanceDto>;

[RequirePermission(CustomerPermissions.CustomerUpdate)]
public sealed record SetCustomerActiveCommand(Guid Id, byte[] RowVersion, bool Active, string Reason) : ICommand<CustomerDetailDto>;

/// <summary>FR-CRM-001: hợp nhất hồ sơ trùng vào hồ sơ <paramref name="SurvivorId"/> (quyền riêng, lý do ở Audit_Log).</summary>
[RequirePermission(CustomerPermissions.CustomerMerge)]
public sealed record MergeCustomerCommand(Guid SurvivorId, byte[] RowVersion, Guid MergedCustomerId, string Reason) : ICommand<CustomerDetailDto>;

[RequirePermission(CustomerPermissions.ContactManage)]
public sealed record CreateContactCommand(Guid CustomerId, string Name, string? Email, string? Phone, bool ConfirmDuplicate) : ICommand<ContactDto>;

[RequirePermission(CustomerPermissions.ContactManage)]
public sealed record UpdateContactCommand(Guid Id, byte[] RowVersion, string Name, string? Email, string? Phone, bool ConfirmDuplicate) : ICommand<ContactDto>;

[RequirePermission(CustomerPermissions.ContactManage)]
public sealed record SetContactActiveCommand(Guid Id, byte[] RowVersion, bool Active) : ICommand<ContactDto>;

internal sealed class CreateCustomerValidator : AbstractValidator<CreateCustomerCommand>
{
    public CreateCustomerValidator()
    {
        RuleFor(x => x.OwnerEmployeeId).RequiredId();
        RuleFor(x => x.Segment).MaximumLength(100);
        When(x => x.NewPartner is not null, () =>
        {
            RuleFor(x => x.NewPartner!.Code).RequiredText(30);
            RuleFor(x => x.NewPartner!.Name).RequiredText(300);
            RuleFor(x => x.NewPartner!.Type).RequiredText(30);
            RuleFor(x => x.NewPartner!.TaxNumber).MaximumLength(50);
            RuleFor(x => x.NewPartner!.Email).MaximumLength(320).EmailAddress().When(x => !string.IsNullOrWhiteSpace(x.NewPartner!.Email));
        });
    }
}

internal sealed class UpdateCustomerValidator : AbstractValidator<UpdateCustomerCommand>
{
    public UpdateCustomerValidator()
    {
        RuleFor(x => x.OwnerEmployeeId).RequiredId();
        RuleFor(x => x.Segment).MaximumLength(100);
    }
}

internal sealed class SetCustomerActiveValidator : AbstractValidator<SetCustomerActiveCommand>
{
    public SetCustomerActiveValidator() => RuleFor(x => x.Reason).RequiredText(1000);
}

internal sealed class MergeCustomerValidator : AbstractValidator<MergeCustomerCommand>
{
    public MergeCustomerValidator()
    {
        RuleFor(x => x.MergedCustomerId).RequiredId();
        RuleFor(x => x.Reason).RequiredText(1000);
    }
}

internal sealed class ContactInputValidator : AbstractValidator<CreateContactCommand>
{
    public ContactInputValidator()
    {
        RuleFor(x => x.Name).RequiredText(200);
        RuleFor(x => x.Email).MaximumLength(320).EmailAddress().When(x => !string.IsNullOrWhiteSpace(x.Email));
        RuleFor(x => x.Phone).MaximumLength(30);
    }
}

internal sealed class UpdateContactValidator : AbstractValidator<UpdateContactCommand>
{
    public UpdateContactValidator()
    {
        RuleFor(x => x.Name).RequiredText(200);
        RuleFor(x => x.Email).MaximumLength(320).EmailAddress().When(x => !string.IsNullOrWhiteSpace(x.Email));
        RuleFor(x => x.Phone).MaximumLength(30);
    }
}

internal sealed class CustomerHandlers(
    ICustomersDbContext db,
    ICurrentUser currentUser,
    CustomerAccess access,
    IPurchaseModuleApi partners,
    IFinanceModuleApi finance,
    IDocumentsModuleApi documents,
    IWorkflowModuleApi workflow,
    TimeProvider clock) :
    IQueryHandler<ListCustomersQuery, PagedResult<CustomerListItemDto>>,
    IQueryHandler<GetCustomerQuery, CustomerDetailDto>,
    IQueryHandler<FindDuplicatesQuery, IReadOnlyList<DuplicateCandidateDto>>,
    ICommandHandler<CreateCustomerCommand, CustomerDetailDto>,
    ICommandHandler<UpdateCustomerCommand, CustomerDetailDto>,
    ICommandHandler<SubmitCustomerCommand, WorkflowInstanceDto>,
    ICommandHandler<SetCustomerActiveCommand, CustomerDetailDto>,
    ICommandHandler<MergeCustomerCommand, CustomerDetailDto>,
    ICommandHandler<CreateContactCommand, ContactDto>,
    ICommandHandler<UpdateContactCommand, ContactDto>,
    ICommandHandler<SetContactActiveCommand, ContactDto>
{
    private static readonly SortMap<Customer> Sort = new SortMap<Customer>().Add("segment", c => c.Segment!).Add("createdAt", c => c.CreatedAt)
        .Default("-createdAt");

    public async Task<Result<PagedResult<CustomerListItemDto>>> Handle(ListCustomersQuery query, CancellationToken cancellationToken)
    {
        var ids = (await access.CustomerIdsAsync(db, CustomerPermissions.CustomerRead, cancellationToken))?.ToList();
        var segment = query.Segment?.Trim();
        var search = query.Search?.Trim();
        var matchedPartners = string.IsNullOrEmpty(search) ? null : await partners.FindPartnerIdsAsync(search, 500, cancellationToken);
        var createdFrom = query.CreatedFrom is { } from ? EmsTime.StartOfLocalDayUtc(from) : (DateTimeOffset?)null;
        var page = await db.Customers.AsNoTracking()
            .WhereIf(ids is not null, c => ids!.Contains(c.Id))
            .WhereIf(createdFrom is not null, c => c.CreatedAt >= createdFrom)
            .WhereIf(matchedPartners is not null, c => matchedPartners!.Contains(c.PartnerId) || (c.Segment != null && c.Segment.Contains(search!)))
            .WhereIf(query.Status is not null, c => c.Status == query.Status)
            .WhereIf(query.Status is null, c => c.Status != CustomerStatus.Merged)
            .WhereIf(!string.IsNullOrEmpty(segment), c => c.Segment == segment)
            .WhereIf(query.OwnerUserId is not null, c => c.OwnerUserId == query.OwnerUserId)
            .ToPageAsync(query.Page, Sort, CustomerMappings.Projection, cancellationToken);
        if (page.IsFailure) return page.Error;
        // Mã/tên đối tác đọc qua PUR theo lô (một lần cho cả trang), không đòi quyền PUR.Partner.Read của người xem.
        var profiles = await partners.GetPartnerProfilesAsync(page.Value.Items.Select(c => c.PartnerId).Distinct().ToList(), cancellationToken);
        var owners = await access.NamesAsync(page.Value.Items.Select(c => c.OwnerUserId), cancellationToken);
        return new PagedResult<CustomerListItemDto>(
            page.Value.Items.Select(c => new CustomerListItemDto(c,
                profiles.TryGetValue(c.PartnerId, out var p) ? p.Code : string.Empty,
                p?.Name ?? string.Empty,
                owners.GetValueOrDefault(c.OwnerUserId)?.Name)).ToList(),
            page.Value.PageNumber, page.Value.PageSize, page.Value.TotalCount) { Fields = page.Value.Fields };
    }

    public async Task<Result<CustomerDetailDto>> Handle(GetCustomerQuery query, CancellationToken cancellationToken)
    {
        var customer = await FindAsync(query.Id, CustomerPermissions.CustomerRead, true, cancellationToken);
        return customer is null ? CommonErrors.NotFound(nameof(Customer)) : await DetailAsync(customer, cancellationToken);
    }

    public async Task<Result<IReadOnlyList<DuplicateCandidateDto>>> Handle(FindDuplicatesQuery query, CancellationToken cancellationToken) =>
        Result.Success<IReadOnlyList<DuplicateCandidateDto>>(await DuplicatesAsync(query.TaxNumber, query.Email, query.Email, query.Phone, null, null,
            cancellationToken));

    public async Task<Result<CustomerDetailDto>> Handle(CreateCustomerCommand command, CancellationToken cancellationToken)
    {
        if (command.PartnerId is null == command.NewPartner is null) return CustomerErrors.PartnerSourceInvalid;
        var owner = await access.OwnerOfEmployeeAsync(command.OwnerEmployeeId, "ownerEmployeeId", cancellationToken);
        if (owner.IsFailure) return owner.Error;
        if (!await access.CanOwnAsync(CustomerPermissions.CustomerCreate, owner.Value, cancellationToken))
            return CommonErrors.ReferenceNotFound("Employee", "ownerEmployeeId");

        PartnerProfile? partner = null;
        if (command.PartnerId is { } partnerId)
        {
            partner = (await partners.GetPartnerProfilesAsync([partnerId], cancellationToken)).GetValueOrDefault(partnerId);
            if (partner is null) return CommonErrors.ReferenceNotFound("Partner", "partnerId");
            if (!partner.IsActive) return CustomerErrors.PartnerInactive;
            // FR-CRM-002: một đối tác một vai trò khách hàng (đối tác có thể đồng thời là nhà cung cấp).
            if (await db.Customers.AnyAsync(c => c.PartnerId == partnerId && c.Status != CustomerStatus.Merged, cancellationToken))
                return CustomerErrors.CustomerExists;
        }

        var probe = command.NewPartner ?? new NewPartnerRequest(partner!.Code, partner.Name, partner.Type, partner.TaxNumber, partner.Email);
        var duplicates = await DuplicatesAsync(probe.TaxNumber, probe.Email, null, null, command.PartnerId, null, cancellationToken);
        if (duplicates.Count > 0 && !command.ConfirmDuplicate) return CustomerErrors.PossibleDuplicate(Describe(duplicates));

        if (partner is null)
        {
            var created = await partners.CreatePartnerAsync(new NewPartner(probe.Code, probe.Name, probe.Type, probe.TaxNumber, probe.Email), cancellationToken);
            if (created.IsFailure) return created.Error;
            partner = created.Value;
        }
        var customer = Customer.Create(currentUser.CompanyId, partner.Id, owner.Value, command.Segment);
        db.Customers.Add(customer);
        if (duplicates.Count > 0)
            db.RecordAccess("Customer", customer.Id, "Create_Despite_Duplicate", new { duplicates = Describe(duplicates) });
        await db.SaveChangesAsync(cancellationToken);
        return await DetailAsync(customer, cancellationToken);
    }

    public async Task<Result<CustomerDetailDto>> Handle(UpdateCustomerCommand command, CancellationToken cancellationToken)
    {
        var customer = await FindAsync(command.Id, CustomerPermissions.CustomerUpdate, false, cancellationToken);
        if (customer is null) return CommonErrors.NotFound(nameof(Customer));
        var version = db.CheckAndTrackVersion(customer, command.RowVersion);
        if (version.IsFailure) return version.Error;
        var owner = await access.OwnerOfEmployeeAsync(command.OwnerEmployeeId, "ownerEmployeeId", cancellationToken);
        if (owner.IsFailure) return owner.Error;
        if (owner.Value != customer.OwnerUserId)
        {
            if (!await access.CanOwnAsync(CustomerPermissions.CustomerUpdate, owner.Value, cancellationToken))
                return CommonErrors.ReferenceNotFound("Employee", "ownerEmployeeId");
            db.RecordAccess("Customer", customer.Id, "Change_Owner", new { from = customer.OwnerUserId, to = owner.Value });
        }
        customer.Update(owner.Value, command.Segment);
        await db.SaveChangesAsync(cancellationToken);
        return await DetailAsync(customer, cancellationToken);
    }

    public async Task<Result<WorkflowInstanceDto>> Handle(SubmitCustomerCommand command, CancellationToken cancellationToken)
    {
        var customer = await FindAsync(command.Id, CustomerPermissions.CustomerSubmit, true, cancellationToken);
        if (customer is null) return CommonErrors.NotFound(nameof(Customer));
        return await workflow.SubmitAsync(CustomerWorkflow.Type, customer.Id, cancellationToken);
    }

    public async Task<Result<CustomerDetailDto>> Handle(SetCustomerActiveCommand command, CancellationToken cancellationToken)
    {
        var customer = await FindAsync(command.Id, CustomerPermissions.CustomerUpdate, false, cancellationToken);
        if (customer is null) return CommonErrors.NotFound(nameof(Customer));
        var version = db.CheckAndTrackVersion(customer, command.RowVersion);
        if (version.IsFailure) return version.Error;
        // Dùng lại hồ sơ đã ngừng: trực tiếp (hồ sơ đã được duyệt trước đó); hồ sơ nháp phải trình duyệt.
        if (command.Active && customer.Status != CustomerStatus.Inactive) return CustomerErrors.CustomerStatusInvalid;
        if (command.Active) customer.Activate();
        else customer.Deactivate();
        db.RecordAccess("Customer", customer.Id, command.Active ? "Activate" : "Deactivate", new { reason = command.Reason.Trim() });
        await db.SaveChangesAsync(cancellationToken);
        return await DetailAsync(customer, cancellationToken);
    }

    public async Task<Result<CustomerDetailDto>> Handle(MergeCustomerCommand command, CancellationToken cancellationToken)
    {
        if (command.SurvivorId == command.MergedCustomerId) return CustomerErrors.MergeSelf;
        var survivor = await FindAsync(command.SurvivorId, CustomerPermissions.CustomerUpdate, false, cancellationToken);
        var merged = await FindAsync(command.MergedCustomerId, CustomerPermissions.CustomerUpdate, false, cancellationToken);
        if (survivor is null) return CommonErrors.NotFound(nameof(Customer));
        if (merged is null) return CommonErrors.ReferenceNotFound(nameof(Customer), "mergedCustomerId");
        var version = db.CheckAndTrackVersion(survivor, command.RowVersion);
        if (version.IsFailure) return version.Error;
        if (survivor.IsMerged || merged.IsMerged) return CustomerErrors.CustomerMerged;

        var moved = new Dictionary<string, int>();
        var opportunities = await db.Opportunities.Where(o => o.CustomerId == merged.Id).ToListAsync(cancellationToken);
        foreach (var opportunity in opportunities) opportunity.MoveTo(survivor.Id);
        moved["opportunities"] = opportunities.Count;
        var interactions = await db.Interactions.Where(i => i.CustomerId == merged.Id).ToListAsync(cancellationToken);
        foreach (var interaction in interactions) interaction.MoveTo(survivor.Id);
        moved["interactions"] = interactions.Count;
        var tasks = await db.CustomerCareTasks.Where(t => t.CustomerId == merged.Id).ToListAsync(cancellationToken);
        foreach (var task in tasks) task.MoveTo(survivor.Id);
        moved["careTasks"] = tasks.Count;
        if (merged.PartnerId != survivor.PartnerId)
        {
            // Đối tác không gộp (còn dùng ở PUR/FIN – chốt 2026-11-12); người liên hệ chuyển sang đối tác của hồ sơ được giữ lại.
            var contacts = await db.Contacts.Where(c => c.PartnerId == merged.PartnerId).ToListAsync(cancellationToken);
            foreach (var contact in contacts) contact.MoveTo(survivor.PartnerId);
            moved["contacts"] = contacts.Count;
        }
        merged.MarkMerged();
        db.RecordAccess("Customer", merged.Id, "Merged_Into", new { survivor = survivor.Id, reason = command.Reason.Trim(), moved });
        db.RecordAccess("Customer", survivor.Id, "Merge", new { merged = merged.Id, reason = command.Reason.Trim(), moved });
        db.LockForUpdate(survivor);
        db.LockForUpdate(merged);
        await db.SaveChangesAsync(cancellationToken);
        return await DetailAsync(survivor, cancellationToken);
    }

    public async Task<Result<ContactDto>> Handle(CreateContactCommand command, CancellationToken cancellationToken)
    {
        var customer = await FindAsync(command.CustomerId, CustomerPermissions.ContactManage, true, cancellationToken);
        if (customer is null) return CommonErrors.ReferenceNotFound(nameof(Customer), "customerId");
        if (customer.IsMerged) return CustomerErrors.CustomerMerged;
        var duplicates = await DuplicatesAsync(null, null, command.Email, command.Phone, null, null, cancellationToken);
        if (duplicates.Count > 0 && !command.ConfirmDuplicate) return CustomerErrors.PossibleDuplicate(Describe(duplicates));
        var contact = Contact.Create(currentUser.CompanyId, customer.PartnerId, command.Name, command.Email, command.Phone);
        db.Contacts.Add(contact);
        if (duplicates.Count > 0) db.RecordAccess("Contact", contact.Id, "Create_Despite_Duplicate", new { duplicates = Describe(duplicates) });
        await db.SaveChangesAsync(cancellationToken);
        return contact.ToDto();
    }

    public async Task<Result<ContactDto>> Handle(UpdateContactCommand command, CancellationToken cancellationToken)
    {
        var contact = await ContactInScopeAsync(command.Id, cancellationToken);
        if (contact is null) return CommonErrors.NotFound(nameof(Contact));
        var version = db.CheckAndTrackVersion(contact, command.RowVersion);
        if (version.IsFailure) return version.Error;
        var changedEmail = !string.Equals(command.Email?.Trim(), contact.Email, StringComparison.OrdinalIgnoreCase);
        var changedPhone = Digits(command.Phone) != Digits(contact.Phone);
        var duplicates = await DuplicatesAsync(null, null, changedEmail ? command.Email : null, changedPhone ? command.Phone : null, null, contact.Id,
            cancellationToken);
        if (duplicates.Count > 0 && !command.ConfirmDuplicate) return CustomerErrors.PossibleDuplicate(Describe(duplicates));
        contact.Update(command.Name, command.Email, command.Phone);
        await db.SaveChangesAsync(cancellationToken);
        return contact.ToDto();
    }

    public async Task<Result<ContactDto>> Handle(SetContactActiveCommand command, CancellationToken cancellationToken)
    {
        var contact = await ContactInScopeAsync(command.Id, cancellationToken);
        if (contact is null) return CommonErrors.NotFound(nameof(Contact));
        var version = db.CheckAndTrackVersion(contact, command.RowVersion);
        if (version.IsFailure) return version.Error;
        if (command.Active) contact.Activate();
        else contact.Deactivate();
        await db.SaveChangesAsync(cancellationToken);
        return contact.ToDto();
    }

    private async Task<Customer?> FindAsync(Guid id, string permission, bool readOnly, CancellationToken cancellationToken)
    {
        var customer = await (readOnly ? db.Customers.AsNoTracking() : db.Customers).FirstOrDefaultAsync(c => c.Id == id, cancellationToken);
        return customer is not null && await access.CanAccessAsync(db, permission, customer.Id, cancellationToken) ? customer : null;
    }

    /// <summary>Người liên hệ thuộc đối tác của một khách hàng trong phạm vi quản lý người liên hệ.</summary>
    private async Task<Contact?> ContactInScopeAsync(Guid id, CancellationToken cancellationToken)
    {
        var contact = await db.Contacts.FirstOrDefaultAsync(c => c.Id == id, cancellationToken);
        if (contact is null) return null;
        var customerIds = await db.Customers.AsNoTracking().Where(c => c.PartnerId == contact.PartnerId).Select(c => c.Id).ToListAsync(cancellationToken);
        if (customerIds.Count == 0) return null;
        var scope = await access.CustomerIdsAsync(db, CustomerPermissions.ContactManage, cancellationToken);
        return scope is null || customerIds.Any(scope.Contains) ? contact : null;
    }

    /// <summary>
    /// FR-CRM-001: hồ sơ có thể trùng – đối tác cùng mã số thuế/email (trừ đối tác đang chọn), người liên hệ cùng email/điện thoại (so chữ số).
    /// Chỉ cảnh báo; người dùng xác nhận vẫn tạo (chốt 2026-11-12).
    /// </summary>
    private async Task<List<DuplicateCandidateDto>> DuplicatesAsync(string? taxNumber, string? partnerEmail, string? contactEmail, string? phone,
        Guid? exceptPartnerId, Guid? exceptContactId, CancellationToken cancellationToken)
    {
        var found = new List<(Guid PartnerId, string Reason)>();
        var tax = taxNumber?.Trim();
        var mail = partnerEmail?.Trim();
        foreach (var p in await partners.FindPartnersByIdentityAsync(tax, mail, cancellationToken))
        {
            if (p.Id == exceptPartnerId) continue;
            found.Add((p.Id, !string.IsNullOrEmpty(tax) && p.TaxNumber == tax ? "Tax_Number" : "Partner_Email"));
        }
        var contactMail = contactEmail?.Trim().ToLowerInvariant();
        if (!string.IsNullOrEmpty(contactMail))
            foreach (var c in await db.Contacts.AsNoTracking().Where(c => c.Email != null && c.Email.ToLower() == contactMail && c.Id != exceptContactId)
                         .ToListAsync(cancellationToken))
                found.Add((c.PartnerId, "Contact_Email"));
        var digits = Digits(phone);
        if (digits.Length >= 6)
        {
            // So khớp theo chữ số (bỏ khoảng trắng, dấu): lọc thô trong SQL theo 6 số cuối rồi so đủ ở bộ nhớ.
            var tail = digits[^6..];
            foreach (var c in await db.Contacts.AsNoTracking().Where(c => c.Phone != null && c.Id != exceptContactId).ToListAsync(cancellationToken))
                if (Digits(c.Phone).EndsWith(tail, StringComparison.Ordinal) && Digits(c.Phone) == digits) found.Add((c.PartnerId, "Contact_Phone"));
        }
        if (found.Count == 0) return [];
        var partnerIds = found.Select(f => f.PartnerId).Distinct().ToList();
        var profiles = await partners.GetPartnerProfilesAsync(partnerIds, cancellationToken);
        var customers = await db.Customers.AsNoTracking().Where(c => partnerIds.Contains(c.PartnerId) && c.Status != CustomerStatus.Merged)
            .ToDictionaryAsync(c => c.PartnerId, c => c.Id, cancellationToken);
        return found.Distinct().Where(f => profiles.ContainsKey(f.PartnerId))
            .Select(f => new DuplicateCandidateDto(f.PartnerId, profiles[f.PartnerId].Code, profiles[f.PartnerId].Name,
                customers.TryGetValue(f.PartnerId, out var customerId) ? customerId : null, f.Reason))
            .OrderBy(d => d.PartnerCode).ToList();
    }

    private static List<string> Describe(IEnumerable<DuplicateCandidateDto> duplicates) =>
        duplicates.Select(d => $"{d.PartnerCode} – {d.PartnerName} ({d.Reason}{(d.CustomerId is null ? "" : ", đã là khách hàng")})").ToList();

    private static string Digits(string? phone) => new((phone ?? "").Where(char.IsAsciiDigit).ToArray());

    private async Task<CustomerDetailDto> DetailAsync(Customer customer, CancellationToken cancellationToken)
    {
        var partner = (await partners.GetPartnerProfilesAsync([customer.PartnerId], cancellationToken))[customer.PartnerId];
        var contacts = await db.Contacts.AsNoTracking().Where(c => c.PartnerId == customer.PartnerId).OrderBy(c => c.Name)
            .Select(ContactMappings.Projection).ToListAsync(cancellationToken);
        var openOpportunities = await db.Opportunities.CountAsync(o => o.CustomerId == customer.Id && o.Status == OpportunityStatus.Open, cancellationToken);
        var openTasks = await db.CustomerCareTasks.CountAsync(t => t.CustomerId == customer.Id && t.Status == CustomerCareTaskStatus.Open, cancellationToken);
        var contracts = (await documents.GetLinkedDocumentsAsync(CustomerWorkflow.Type, customer.Id, clock.GetLocalToday(), cancellationToken))
            .Select(d => new CustomerContractDto(d.DocumentId, d.Code, d.Name, d.Type, d.Status, d.CurrentVersionNumber, d.CurrentEffectiveFrom,
                d.CurrentEffectiveTo, d.LatestEffectiveTo)).ToList();
        // FR-CRM-005, UAT-111: công nợ chỉ cho người có quyền xem công nợ FIN; không có quyền → khối công nợ ẩn (null), không lỗi.
        IReadOnlyList<ReceivableDto>? receivables = null;
        if (await access.CanSeeFinanceAsync(cancellationToken))
            receivables = (await finance.GetPartnerReceivablesAsync(customer.PartnerId, cancellationToken))
                .Select(r => new ReceivableDto(r.DebtId, r.SourceType, r.SourceId, r.Amount, r.SettledAmount, r.Balance, r.CurrencyCode, r.DueDate, r.Status))
                .ToList();
        var owner = (await access.NamesAsync([customer.OwnerUserId], cancellationToken)).GetValueOrDefault(customer.OwnerUserId);
        return new CustomerDetailDto(customer.ToDto(),
            new PartnerSummaryDto(partner.Id, partner.Code, partner.Name, partner.Type, partner.TaxNumber, partner.Email, partner.IsActive),
            contacts, openOpportunities, openTasks, contracts, receivables, owner?.Name, owner?.EmployeeId);
    }
}

/// <summary>
/// Hồ sơ khách hàng là hồ sơ nguồn quy trình duyệt (Resource_Type = "Customer", API-CRM-05 – chốt 2026-11-12): duyệt → Active; từ chối/trả → giữ nháp.
/// Phiên bản hồ sơ = mã băm đối tác, người phụ trách, nhóm.
/// </summary>
internal sealed class CustomerWorkflow(ICustomersDbContext db, ILogger<CustomerWorkflow> logger) : IWorkflowResourceProvider, IWorkflowOutcomeHandler
{
    public const string Type = "Customer";

    public string ResourceType => Type;

    public static string VersionOf(Customer customer) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{customer.PartnerId:N}|{customer.OwnerUserId:N}|{customer.Segment}")));

    public async Task<Result<WorkflowResourceSnapshot>> GetSnapshotAsync(Guid resourceId, CancellationToken cancellationToken = default)
    {
        var customer = await db.Customers.AsNoTracking().FirstOrDefaultAsync(c => c.Id == resourceId, cancellationToken);
        if (customer is null) return CommonErrors.NotFound(nameof(Customer));
        if (customer.Status != CustomerStatus.Draft) return CustomerErrors.CustomerNotDraft;
        return new WorkflowResourceSnapshot(VersionOf(customer), customer.CreatedByUserId, null);
    }

    public async Task ApplyAsync(WorkflowCompletion completion, CancellationToken cancellationToken = default)
    {
        var customer = await db.Customers.FirstOrDefaultAsync(c => c.Id == completion.ResourceId, cancellationToken);
        if (customer is null || customer.Status != CustomerStatus.Draft || completion.Outcome != WorkflowOutcome.Approved) return;
        if (VersionOf(customer) != completion.ResourceVersion)
        {
            logger.LogWarning("Hồ sơ khách hàng {CustomerId} đổi sau khi trình (quy trình {InstanceId}): giữ nháp.", customer.Id, completion.InstanceId);
            return;
        }
        customer.Activate();
        await db.SaveChangesAsync(cancellationToken);
    }
}
