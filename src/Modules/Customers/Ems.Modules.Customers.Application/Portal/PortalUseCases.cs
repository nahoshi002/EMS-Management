using Ems.BuildingBlocks.Application.Errors;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Persistence;
using Ems.BuildingBlocks.Application.Security;
using Ems.BuildingBlocks.Application.Validation;
using Ems.Modules.Customers.Contracts;
using Ems.Modules.Customers.Domain;
using Ems.Modules.Purchase.Contracts;
using Ems.Modules.Security.Contracts;
using Ems.SharedKernel.Results;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace Ems.Modules.Customers.Application.Portal;

// Cổng EXT (sổ 06 Phan_quyen: CRM "Xem; gửi bổ sung khi được phép" – hồ sơ của chính đối tác; chốt 2026-11-14):
// tài khoản Partner gắn một người liên hệ của khách hàng Active; trên cổng chỉ đọc thông tin tổ chức và người liên hệ.

/// <summary>Tài khoản cổng của người liên hệ thuộc khách hàng (kể cả đã thu hồi).</summary>
[RequirePermission(CustomerPermissions.PortalAccountManage)]
public sealed record ListPortalAccountsQuery(Guid CustomerId) : IQuery<IReadOnlyList<PortalAccountViewDto>>;

[RequirePermission(CustomerPermissions.PortalAccountManage)]
public sealed record GrantPortalAccountCommand(Guid ContactId, string LoginName) : ICommand<PortalAccountViewDto>;

[RequirePermission(CustomerPermissions.PortalAccountManage)]
public sealed record RevokePortalAccountCommand(Guid Id, byte[] RowVersion, string Reason) : ICommand<PortalAccountViewDto>;

/// <summary>Thông tin tổ chức của người dùng cổng (phạm vi = liên kết người liên hệ).</summary>
[RequirePermission(CustomerPermissions.PortalRead)]
public sealed record GetPortalProfileQuery : IQuery<PortalProfileDto>;

internal sealed class GrantPortalAccountValidator : AbstractValidator<GrantPortalAccountCommand>
{
    public GrantPortalAccountValidator()
    {
        RuleFor(x => x.ContactId).RequiredId();
        RuleFor(x => x.LoginName).RequiredText(200);
    }
}

internal sealed class RevokePortalAccountValidator : AbstractValidator<RevokePortalAccountCommand>
{
    public RevokePortalAccountValidator() => RuleFor(x => x.Reason).RequiredText(1000);
}

internal sealed class PortalHandlers(
    ICustomersDbContext db,
    ICurrentUser currentUser,
    CustomerAccess access,
    ISecurityModuleApi security,
    IPurchaseModuleApi partners,
    ICustomerModuleApi customers) :
    IQueryHandler<ListPortalAccountsQuery, IReadOnlyList<PortalAccountViewDto>>,
    ICommandHandler<GrantPortalAccountCommand, PortalAccountViewDto>,
    ICommandHandler<RevokePortalAccountCommand, PortalAccountViewDto>,
    IQueryHandler<GetPortalProfileQuery, PortalProfileDto>
{
    public async Task<Result<IReadOnlyList<PortalAccountViewDto>>> Handle(ListPortalAccountsQuery query, CancellationToken cancellationToken)
    {
        var customer = await db.Customers.AsNoTracking().FirstOrDefaultAsync(c => c.Id == query.CustomerId, cancellationToken);
        if (customer is null || !await access.CanAccessAsync(db, CustomerPermissions.PortalAccountManage, customer.Id, cancellationToken))
            return CommonErrors.NotFound(nameof(Customer));
        var rows = await (from a in db.ContactPortalAccounts.AsNoTracking()
                          join c in db.Contacts.AsNoTracking() on a.ContactId equals c.Id
                          where c.PartnerId == customer.PartnerId
                          orderby a.CreatedAt descending
                          select new { Account = a, Contact = c }).ToListAsync(cancellationToken);
        var users = (await security.GetUserSummariesAsync(rows.Select(r => r.Account.UserId).Distinct().ToList(), cancellationToken))
            .ToDictionary(u => u.UserId);
        return rows.Select(r => View(r.Account, r.Contact, users.GetValueOrDefault(r.Account.UserId))).ToList();
    }

    public async Task<Result<PortalAccountViewDto>> Handle(GrantPortalAccountCommand command, CancellationToken cancellationToken)
    {
        var contact = await db.Contacts.AsNoTracking().FirstOrDefaultAsync(c => c.Id == command.ContactId, cancellationToken);
        if (contact is null) return CommonErrors.ReferenceNotFound(nameof(Contact), "contactId");
        var customer = await db.Customers.AsNoTracking()
            .FirstOrDefaultAsync(c => c.PartnerId == contact.PartnerId && c.Status != CustomerStatus.Merged, cancellationToken);
        if (customer is null || !await access.CanAccessAsync(db, CustomerPermissions.PortalAccountManage, customer.Id, cancellationToken))
            return CommonErrors.ReferenceNotFound(nameof(Contact), "contactId");
        if (!customer.IsActive) return CustomerErrors.CustomerNotActive;
        if (!contact.IsActive) return CustomerErrors.ContactInactive;

        var userId = await security.FindActiveUserIdAsync(currentUser.CompanyId, command.LoginName.Trim(), cancellationToken);
        var user = userId is null ? null : (await security.GetUserSummariesAsync([userId.Value], cancellationToken)).FirstOrDefault();
        if (user is null || !user.Active || user.Type != "Partner") return CustomerErrors.PortalUserInvalid;
        if (await db.ContactPortalAccounts.AnyAsync(a => a.UserId == user.UserId && a.Status == ContactPortalAccountStatus.Active, cancellationToken))
            return CustomerErrors.PortalUserLinked;
        if (await db.ContactPortalAccounts.AnyAsync(a => a.ContactId == contact.Id && a.Status == ContactPortalAccountStatus.Active, cancellationToken))
            return CustomerErrors.PortalContactLinked;

        var account = ContactPortalAccount.Create(currentUser.CompanyId, contact.Id, user.UserId);
        db.ContactPortalAccounts.Add(account);
        await db.SaveChangesAsync(cancellationToken);
        return View(account, contact, user);
    }

    public async Task<Result<PortalAccountViewDto>> Handle(RevokePortalAccountCommand command, CancellationToken cancellationToken)
    {
        var account = await db.ContactPortalAccounts.FirstOrDefaultAsync(a => a.Id == command.Id, cancellationToken);
        var contact = account is null ? null : await db.Contacts.AsNoTracking().FirstOrDefaultAsync(c => c.Id == account.ContactId, cancellationToken);
        var customer = contact is null ? null
            : await db.Customers.AsNoTracking().FirstOrDefaultAsync(c => c.PartnerId == contact.PartnerId && c.Status != CustomerStatus.Merged, cancellationToken);
        if (account is null || contact is null || customer is null
            || !await access.CanAccessAsync(db, CustomerPermissions.PortalAccountManage, customer.Id, cancellationToken))
            return CommonErrors.NotFound(nameof(ContactPortalAccount));
        var version = db.CheckAndTrackVersion(account, command.RowVersion);
        if (version.IsFailure) return version.Error;
        account.Revoke(command.Reason);
        await db.SaveChangesAsync(cancellationToken);
        var user = (await security.GetUserSummariesAsync([account.UserId], cancellationToken)).FirstOrDefault();
        return View(account, contact, user);
    }

    public async Task<Result<PortalProfileDto>> Handle(GetPortalProfileQuery query, CancellationToken cancellationToken)
    {
        if (await customers.GetPortalIdentityAsync(currentUser.UserId, cancellationToken) is not { } me) return CustomerErrors.PortalNotLinked;
        var customer = await db.Customers.AsNoTracking().FirstAsync(c => c.Id == me.CustomerId, cancellationToken);
        var partner = (await partners.GetPartnerProfilesAsync([customer.PartnerId], cancellationToken)).GetValueOrDefault(customer.PartnerId);
        var contacts = await db.Contacts.AsNoTracking().Where(c => c.PartnerId == customer.PartnerId && c.Status == ContactStatus.Active)
            .OrderBy(c => c.Name).ToListAsync(cancellationToken);
        return new PortalProfileDto(customer.Id, partner?.Code ?? "", partner?.Name ?? "", partner?.TaxNumber, partner?.Email, me.ContactId, me.ContactName,
            contacts.Select(c => new PortalContactDto(c.Id, c.Name, c.Email, c.Phone, c.Id == me.ContactId)).ToList());
    }

    private static PortalAccountViewDto View(ContactPortalAccount account, Contact contact, UserSummary? user) =>
        new(account.ToDto(), contact.Name, contact.Email, user?.LoginName ?? "", user?.Active == true);
}
