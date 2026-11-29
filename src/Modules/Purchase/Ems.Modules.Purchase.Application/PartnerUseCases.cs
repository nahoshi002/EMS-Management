using Ems.BuildingBlocks.Application;
using Ems.BuildingBlocks.Application.Errors;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Paging;
using Ems.BuildingBlocks.Application.Persistence;
using Ems.BuildingBlocks.Application.Security;
using Ems.BuildingBlocks.Application.Validation;
using Ems.Modules.Purchase.Contracts;
using Ems.Modules.Purchase.Domain;
using Ems.SharedKernel.Results;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Ems.Modules.Purchase.Application;

[RequirePermission(PurchasePermissions.PartnerRead)]
public sealed record ListPartnersQuery(PageRequest Page, string? Search, PartnerStatus? Status) : IQuery<PagedResult<PartnerDto>>;

[RequirePermission(PurchasePermissions.PartnerRead)]
public sealed record GetPartnerQuery(Guid Id) : IQuery<PartnerDto>;

[RequirePermission(PurchasePermissions.PartnerManage)]
public sealed record CreatePartnerCommand(string Code, string Name, string Type, string? TaxNumber, string? Email) : ICommand<PartnerDto>;

/// <summary>Mã đối tác không đổi (giữ tham chiếu chứng từ).</summary>
[RequirePermission(PurchasePermissions.PartnerManage)]
public sealed record UpdatePartnerCommand(Guid Id, byte[] RowVersion, string Code, string Name, string Type, string? TaxNumber, string? Email)
    : ICommand<PartnerDto>;

[RequirePermission(PurchasePermissions.PartnerManage)]
public sealed record SetPartnerActiveCommand(Guid Id, byte[] RowVersion, bool Active) : ICommand<PartnerDto>;

internal sealed class CreatePartnerValidator : AbstractValidator<CreatePartnerCommand>
{
    public CreatePartnerValidator()
    {
        RuleFor(x => x.Code).RequiredText(30);
        RuleFor(x => x.Name).RequiredText(300);
        RuleFor(x => x.Type).RequiredText(30);
        RuleFor(x => x.TaxNumber).MaximumLength(50);
        RuleFor(x => x.Email).MaximumLength(320).EmailAddress().When(x => !string.IsNullOrWhiteSpace(x.Email));
    }
}

internal sealed class UpdatePartnerValidator : AbstractValidator<UpdatePartnerCommand>
{
    public UpdatePartnerValidator()
    {
        RuleFor(x => x.Name).RequiredText(300);
        RuleFor(x => x.Type).RequiredText(30);
        RuleFor(x => x.TaxNumber).MaximumLength(50);
        RuleFor(x => x.Email).MaximumLength(320).EmailAddress().When(x => !string.IsNullOrWhiteSpace(x.Email));
    }
}

internal sealed class PartnerHandlers(IPurchaseDbContext db, ICurrentUser currentUser) :
    IQueryHandler<ListPartnersQuery, PagedResult<PartnerDto>>,
    IQueryHandler<GetPartnerQuery, PartnerDto>,
    ICommandHandler<CreatePartnerCommand, PartnerDto>,
    ICommandHandler<UpdatePartnerCommand, PartnerDto>,
    ICommandHandler<SetPartnerActiveCommand, PartnerDto>
{
    private static readonly SortMap<Partner> Sort = new SortMap<Partner>().Add("code", p => p.Code).Add("name", p => p.Name).Default("code");

    public Task<Result<PagedResult<PartnerDto>>> Handle(ListPartnersQuery query, CancellationToken cancellationToken)
    {
        var search = query.Search?.Trim();
        return db.Partners.AsNoTracking()
            .WhereIf(!string.IsNullOrEmpty(search), p => p.Code.Contains(search!) || p.Name.Contains(search!) || p.TaxNumber == search)
            .WhereIf(query.Status is not null, p => p.Status == query.Status)
            .ToPageAsync(query.Page, Sort, PartnerMappings.Projection, cancellationToken);
    }

    public async Task<Result<PartnerDto>> Handle(GetPartnerQuery query, CancellationToken cancellationToken) =>
        await db.Partners.AsNoTracking().Where(p => p.Id == query.Id).Select(PartnerMappings.Projection).FirstOrDefaultAsync(cancellationToken)
            is { } dto ? dto : CommonErrors.NotFound(nameof(Partner));

    public async Task<Result<PartnerDto>> Handle(CreatePartnerCommand command, CancellationToken cancellationToken)
    {
        var code = command.Code.Trim();
        if (await db.Partners.AnyAsync(p => p.Code == code, cancellationToken)) return CommonErrors.DuplicateCode(nameof(Partner), code);
        var partner = Partner.Create(currentUser.CompanyId, code, command.Name, command.Type, command.TaxNumber, command.Email);
        db.Partners.Add(partner);
        await db.SaveChangesAsync(cancellationToken);
        return partner.ToDto();
    }

    public async Task<Result<PartnerDto>> Handle(UpdatePartnerCommand command, CancellationToken cancellationToken)
    {
        var partner = await db.Partners.FirstOrDefaultAsync(p => p.Id == command.Id, cancellationToken);
        if (partner is null) return CommonErrors.NotFound(nameof(Partner));
        var version = db.CheckAndTrackVersion(partner, command.RowVersion);
        if (version.IsFailure) return version.Error;
        if (!string.Equals(command.Code?.Trim(), partner.Code, StringComparison.Ordinal))
            return Error.Validation("code", "Mã đối tác không đổi được (chứng từ đã tham chiếu).");
        partner.Update(command.Name, command.Type, command.TaxNumber, command.Email);
        await db.SaveChangesAsync(cancellationToken);
        return partner.ToDto();
    }

    public async Task<Result<PartnerDto>> Handle(SetPartnerActiveCommand command, CancellationToken cancellationToken)
    {
        var partner = await db.Partners.FirstOrDefaultAsync(p => p.Id == command.Id, cancellationToken);
        if (partner is null) return CommonErrors.NotFound(nameof(Partner));
        var version = db.CheckAndTrackVersion(partner, command.RowVersion);
        if (version.IsFailure) return version.Error;
        if (command.Active) partner.Activate();
        else partner.Deactivate();
        await db.SaveChangesAsync(cancellationToken);
        return partner.ToDto();
    }
}

internal sealed class PurchaseModuleApi(IPurchaseDbContext db, Orders.OrderBook book, ICurrentUser currentUser) : IPurchaseModuleApi
{
    public async Task<InvoicePayableSource?> FindInvoicePayableAsync(Guid financeRequestId, Guid partnerId, CancellationToken cancellationToken = default)
    {
        // Đề nghị từ hóa đơn có đối tác = nhà cung cấp; mã = FinanceKeys.InvoiceRequestId(hóa đơn, dòng ngân sách của dòng đơn mua – mọi phiên bản).
        var invoices = await (from i in db.SupplierInvoices.AsNoTracking()
                              join s in db.Suppliers.AsNoTracking() on i.SupplierId equals s.Id
                              join o in db.PurchaseOrders.AsNoTracking() on i.PurchaseOrderId equals o.Id
                              where s.PartnerId == partnerId
                                    && (i.Status == SupplierInvoiceStatus.Transferred || i.Status == SupplierInvoiceStatus.Matched)
                              select new { i.Id, o.Number }).ToListAsync(cancellationToken);
        foreach (var number in invoices.Select(i => i.Number).Distinct())
        {
            var budgetLines = await (from l in db.PurchaseOrderLines.AsNoTracking()
                                     join o in db.PurchaseOrders.AsNoTracking() on l.PurchaseOrderId equals o.Id
                                     where o.Number == number && l.BudgetLineId != null
                                     select l.BudgetLineId!.Value).Distinct().ToListAsync(cancellationToken);
            foreach (var invoice in invoices.Where(i => i.Number == number))
                if (budgetLines.Any(b => Finance.Contracts.FinanceKeys.InvoiceRequestId(invoice.Id, b) == financeRequestId))
                    return new InvoicePayableSource(invoice.Id, await book.RootIdAsync(number, cancellationToken));
        }
        return null;
    }

    public async Task<Result> ReturnInvoicePayableAsync(Guid invoiceId, CancellationToken cancellationToken = default)
    {
        var invoice = await db.SupplierInvoices.FirstOrDefaultAsync(i => i.Id == invoiceId, cancellationToken);
        if (invoice is null) return CommonErrors.NotFound(nameof(SupplierInvoice));
        if (invoice.Status == SupplierInvoiceStatus.Matched) return Result.Success(); // đã trả về (gọi lại)
        invoice.ReturnFromFinance();
        db.RecordAccess("Supplier_Invoice", invoice.Id, "Payable_Rejected_By_Finance");
        await db.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }

    public async Task<IReadOnlyDictionary<Guid, PartnerProfile>> GetPartnerProfilesAsync(IReadOnlyCollection<Guid> partnerIds,
        CancellationToken cancellationToken = default)
    {
        if (partnerIds.Count == 0) return new Dictionary<Guid, PartnerProfile>();
        var ids = partnerIds.Distinct().ToList();
        return (await db.Partners.AsNoTracking().Where(p => ids.Contains(p.Id)).ToListAsync(cancellationToken)).ToDictionary(p => p.Id, Profile);
    }

    public async Task<IReadOnlyList<Guid>> FindPartnerIdsAsync(string search, int take = 500, CancellationToken cancellationToken = default)
    {
        var s = search.Trim();
        if (s.Length == 0) return [];
        return await db.Partners.AsNoTracking().Where(p => p.Code.Contains(s) || p.Name.Contains(s) || p.TaxNumber == s)
            .OrderBy(p => p.Code).Select(p => p.Id).Take(take).ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<PartnerProfile>> FindPartnersByIdentityAsync(string? taxNumber, string? email,
        CancellationToken cancellationToken = default)
    {
        var tax = taxNumber?.Trim();
        var mail = email?.Trim().ToLowerInvariant();
        if (string.IsNullOrEmpty(tax) && string.IsNullOrEmpty(mail)) return [];
        return (await db.Partners.AsNoTracking()
                .Where(p => (!string.IsNullOrEmpty(tax) && p.TaxNumber == tax) || (!string.IsNullOrEmpty(mail) && p.Email != null && p.Email.ToLower() == mail))
                .OrderBy(p => p.Code).ToListAsync(cancellationToken))
            .Select(Profile).ToList();
    }

    public async Task<Result<PartnerProfile>> CreatePartnerAsync(NewPartner partner, CancellationToken cancellationToken = default)
    {
        var code = partner.Code.Trim();
        if (await db.Partners.AnyAsync(p => p.Code == code, cancellationToken)) return CommonErrors.DuplicateCode(nameof(Partner), code);
        var created = Partner.Create(currentUser.CompanyId, code, partner.Name, partner.Type, partner.TaxNumber, partner.Email);
        db.Partners.Add(created);
        await db.SaveChangesAsync(cancellationToken);
        return Profile(created);
    }

    private static PartnerProfile Profile(Partner p) => new(p.Id, p.Code, p.Name, p.Type, p.TaxNumber, p.Email, p.Status == PartnerStatus.Active);

    public async Task<IReadOnlyList<ProjectPurchaseRequestInfo>> GetProjectPurchaseRequestsAsync(Guid projectId,
        CancellationToken cancellationToken = default) =>
        await db.PurchaseRequests.AsNoTracking().Where(r => r.ProjectId == projectId).OrderBy(r => r.Number)
            .Select(r => new ProjectPurchaseRequestInfo(r.Id, r.Number, r.Status.ToString())).ToListAsync(cancellationToken);

    public async Task<IReadOnlyDictionary<Guid, PartnerInfo>> GetPartnersAsync(IReadOnlyCollection<Guid> partnerIds,
        CancellationToken cancellationToken = default)
    {
        if (partnerIds.Count == 0) return new Dictionary<Guid, PartnerInfo>();
        return await db.Partners.AsNoTracking().Where(p => partnerIds.Contains(p.Id))
            .Select(p => new PartnerInfo(p.Id, p.Code, p.Name, p.Status == PartnerStatus.Active))
            .ToDictionaryAsync(p => p.Id, cancellationToken);
    }
}
