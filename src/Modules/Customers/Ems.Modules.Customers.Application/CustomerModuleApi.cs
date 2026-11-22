using Ems.BuildingBlocks.Application.Errors;
using Ems.Modules.Customers.Contracts;
using Ems.Modules.Customers.Domain;
using Ems.Modules.Purchase.Contracts;
using Ems.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace Ems.Modules.Customers.Application;

/// <summary>FR-CRM-006: người nhận email từ CRM – chỉ khách hàng đang hoạt động trong phạm vi xem CRM của người soạn (không lộ hồ sơ ngoài phạm vi).</summary>
internal sealed class CustomerModuleApi(ICustomersDbContext db, CustomerAccess access, IPurchaseModuleApi partners, IServiceProvider services) : ICustomerModuleApi
{
    public Task CaseClosedAsync(Guid customerId, Guid caseId, CancellationToken cancellationToken = default) =>
        ((Care.CareProgramEngine)services.GetService(typeof(Care.CareProgramEngine))!).CaseClosedAsync(customerId, caseId, cancellationToken);

    public async Task<CustomerInfo?> GetCustomerAsync(Guid customerId, CancellationToken cancellationToken = default)
    {
        var customer = await db.Customers.AsNoTracking().FirstOrDefaultAsync(c => c.Id == customerId, cancellationToken);
        if (customer is null) return null;
        var partner = (await partners.GetPartnerProfilesAsync([customer.PartnerId], cancellationToken)).GetValueOrDefault(customer.PartnerId);
        return new CustomerInfo(customer.Id, partner?.Name ?? "", customer.Status.ToString());
    }

    public async Task<IReadOnlyList<Guid>> FindCustomerIdsAsync(string search, int take = 500, CancellationToken cancellationToken = default)
    {
        var partnerIds = await partners.FindPartnerIdsAsync(search, take, cancellationToken);
        if (partnerIds.Count == 0) return [];
        return await db.Customers.AsNoTracking().Where(c => partnerIds.Contains(c.PartnerId)).Select(c => c.Id).Take(take).ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyDictionary<Guid, CustomerInfo>> GetCustomersAsync(IReadOnlyCollection<Guid> customerIds,
        CancellationToken cancellationToken = default)
    {
        var ids = customerIds.Distinct().ToList();
        if (ids.Count == 0) return new Dictionary<Guid, CustomerInfo>();
        var items = await db.Customers.AsNoTracking().Where(c => ids.Contains(c.Id)).ToListAsync(cancellationToken);
        var profiles = await partners.GetPartnerProfilesAsync(items.Select(c => c.PartnerId).Distinct().ToList(), cancellationToken);
        return items.ToDictionary(c => c.Id, c => new CustomerInfo(c.Id, profiles.GetValueOrDefault(c.PartnerId)?.Name ?? "", c.Status.ToString()));
    }

    public async Task<PortalIdentity?> GetPortalIdentityAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var found = await (from a in db.ContactPortalAccounts.AsNoTracking()
                           join c in db.Contacts.AsNoTracking() on a.ContactId equals c.Id
                           join k in db.Customers.AsNoTracking() on c.PartnerId equals k.PartnerId
                           where a.UserId == userId && a.Status == ContactPortalAccountStatus.Active && c.Status == ContactStatus.Active
                                 && k.Status == CustomerStatus.Active
                           select new { Contact = c, Customer = k }).FirstOrDefaultAsync(cancellationToken);
        if (found is null) return null;
        var partner = (await partners.GetPartnerProfilesAsync([found.Customer.PartnerId], cancellationToken)).GetValueOrDefault(found.Customer.PartnerId);
        return new PortalIdentity(userId, found.Contact.Id, found.Contact.Name, found.Customer.Id, partner?.Name ?? "", found.Contact.Email,
            found.Customer.OwnerUserId);
    }

    public async Task<IReadOnlyDictionary<Guid, string>> GetPortalContactNamesAsync(IReadOnlyCollection<Guid> userIds,
        CancellationToken cancellationToken = default)
    {
        var ids = userIds.Distinct().ToList();
        if (ids.Count == 0) return new Dictionary<Guid, string>();
        var rows = await (from a in db.ContactPortalAccounts.AsNoTracking()
                          join c in db.Contacts.AsNoTracking() on a.ContactId equals c.Id
                          where ids.Contains(a.UserId)
                          orderby a.CreatedAt descending
                          select new { a.UserId, c.Name }).ToListAsync(cancellationToken);
        return rows.GroupBy(r => r.UserId).ToDictionary(g => g.Key, g => g.First().Name);
    }

    public async Task<Result<IReadOnlyList<ContactRecipient>>> GetContactRecipientsAsync(IReadOnlyCollection<Guid> contactIds,
        IReadOnlyCollection<Guid> customerIds, string? segment, CancellationToken cancellationToken = default)
    {
        var scope = await access.CustomerIdsAsync(db, CustomerPermissions.CustomerRead, cancellationToken);
        var visible = (await db.Customers.AsNoTracking().Where(c => c.Status == CustomerStatus.Active).ToListAsync(cancellationToken))
            .Where(c => scope is null || scope.Contains(c.Id)).ToList();
        var byPartner = visible.GroupBy(c => c.PartnerId).ToDictionary(g => g.Key, g => g.First());

        var chosen = new Dictionary<Guid, (Contact Contact, Customer Customer)>();
        var requestedContacts = contactIds.Distinct().ToList();
        if (requestedContacts.Count > 0)
        {
            var contacts = await db.Contacts.AsNoTracking().Where(c => requestedContacts.Contains(c.Id)).ToListAsync(cancellationToken);
            foreach (var id in requestedContacts)
            {
                var contact = contacts.FirstOrDefault(c => c.Id == id);
                if (contact is null || !contact.IsActive || !byPartner.TryGetValue(contact.PartnerId, out var owner))
                    return CommonErrors.ReferenceNotFound(nameof(Contact), "contactIds");
                chosen[contact.Id] = (contact, owner);
            }
        }

        var groupCustomers = new List<Customer>();
        foreach (var id in customerIds.Distinct())
        {
            var customer = visible.FirstOrDefault(c => c.Id == id);
            if (customer is null) return CommonErrors.ReferenceNotFound(nameof(Customer), "customerIds");
            groupCustomers.Add(customer);
        }
        if (!string.IsNullOrWhiteSpace(segment)) groupCustomers.AddRange(visible.Where(c => c.Segment == segment.Trim()));
        var partnerIds = groupCustomers.Select(c => c.PartnerId).Distinct().ToList();
        if (partnerIds.Count > 0)
            foreach (var contact in await db.Contacts.AsNoTracking()
                         .Where(c => partnerIds.Contains(c.PartnerId) && c.Status == ContactStatus.Active && c.Email != null).ToListAsync(cancellationToken))
                chosen.TryAdd(contact.Id, (contact, byPartner[contact.PartnerId]));

        var names = await partners.GetPartnerProfilesAsync(chosen.Values.Select(v => v.Customer.PartnerId).Distinct().ToList(), cancellationToken);
        return chosen.Values.Select(v => new ContactRecipient(v.Contact.Id, v.Customer.Id, v.Contact.Name, v.Contact.Email,
            names.TryGetValue(v.Customer.PartnerId, out var p) ? p.Name : "")).ToList();
    }
}
