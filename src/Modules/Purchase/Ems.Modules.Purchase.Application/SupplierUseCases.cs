using Ems.BuildingBlocks.Application.Errors;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Persistence;
using Ems.BuildingBlocks.Application.Security;
using Ems.BuildingBlocks.Application.Validation;
using Ems.Modules.Documents.Contracts;
using Ems.Modules.Purchase.Contracts;
using Ems.Modules.Purchase.Domain;
using Ems.SharedKernel.Results;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace Ems.Modules.Purchase.Application;

// FR-PUR-007 (đánh giá nhà cung cấp: người đánh giá, kỳ, bằng chứng), UI-PUR-03.

[RequirePermission(PurchasePermissions.SupplierRead)]
public sealed record ListSuppliersQuery(SupplierStatus? Status) : IQuery<IReadOnlyList<SupplierViewDto>>;

[RequirePermission(PurchasePermissions.SupplierManage)]
public sealed record CreateSupplierCommand(Guid PartnerId) : ICommand<SupplierViewDto>;

[RequirePermission(PurchasePermissions.SupplierManage)]
public sealed record SetSupplierActiveCommand(Guid Id, byte[] RowVersion, bool Active) : ICommand<SupplierViewDto>;

/// <summary>Kết luận mới nhất lưu ở Supplier_Rating; kỳ, bằng chứng và người đánh giá ghi Audit_Log (sổ 06 không có bảng đánh giá).</summary>
[RequirePermission(PurchasePermissions.SupplierManage)]
public sealed record EvaluateSupplierCommand(Guid Id, byte[] RowVersion, string Rating, string Period, Guid EvidenceDocumentId) : ICommand<SupplierViewDto>;

internal sealed class EvaluateSupplierValidator : AbstractValidator<EvaluateSupplierCommand>
{
    public EvaluateSupplierValidator()
    {
        RuleFor(x => x.Rating).RequiredText(100);
        RuleFor(x => x.Period).RequiredText(50);
        RuleFor(x => x.EvidenceDocumentId).RequiredId();
    }
}

internal sealed class SupplierHandlers(IPurchaseDbContext db, ICurrentUser currentUser, IDocumentsModuleApi documents) :
    IQueryHandler<ListSuppliersQuery, IReadOnlyList<SupplierViewDto>>,
    ICommandHandler<CreateSupplierCommand, SupplierViewDto>,
    ICommandHandler<SetSupplierActiveCommand, SupplierViewDto>,
    ICommandHandler<EvaluateSupplierCommand, SupplierViewDto>
{
    public async Task<Result<IReadOnlyList<SupplierViewDto>>> Handle(ListSuppliersQuery query, CancellationToken cancellationToken)
    {
        var items = await (from s in db.Suppliers.AsNoTracking()
                           join p in db.Partners.AsNoTracking() on s.PartnerId equals p.Id
                           where query.Status == null || s.Status == query.Status
                           orderby p.Code
                           select new { s, p.Code, p.Name }).ToListAsync(cancellationToken);
        return Result.Success<IReadOnlyList<SupplierViewDto>>(items.Select(x => new SupplierViewDto(x.s.ToDto(), x.Code, x.Name)).ToList());
    }

    public async Task<Result<SupplierViewDto>> Handle(CreateSupplierCommand command, CancellationToken cancellationToken)
    {
        var partner = await db.Partners.AsNoTracking().FirstOrDefaultAsync(p => p.Id == command.PartnerId, cancellationToken);
        if (partner is null) return CommonErrors.NotFound(nameof(Partner));
        if (!partner.IsActive) return PurchaseErrors.PartnerInactive;
        if (await db.Suppliers.AnyAsync(s => s.PartnerId == partner.Id, cancellationToken)) return PurchaseErrors.SupplierExists;
        var supplier = Supplier.Create(currentUser.CompanyId, partner.Id);
        db.Suppliers.Add(supplier);
        await db.SaveChangesAsync(cancellationToken);
        return new SupplierViewDto(supplier.ToDto(), partner.Code, partner.Name);
    }

    public async Task<Result<SupplierViewDto>> Handle(SetSupplierActiveCommand command, CancellationToken cancellationToken) =>
        await ChangeAsync(command.Id, command.RowVersion, s => { if (command.Active) s.Activate(); else s.Deactivate(); }, cancellationToken);

    public async Task<Result<SupplierViewDto>> Handle(EvaluateSupplierCommand command, CancellationToken cancellationToken)
    {
        if (!await documents.DocumentExistsAsync(command.EvidenceDocumentId, cancellationToken)) return CommonErrors.NotFound("Document");
        return await ChangeAsync(command.Id, command.RowVersion, s =>
        {
            s.Evaluate(command.Rating);
            db.RecordAccess("Supplier", s.Id, "Evaluate",
                new { rating = command.Rating.Trim(), period = command.Period.Trim(), evidenceDocumentId = command.EvidenceDocumentId });
        }, cancellationToken);
    }

    private async Task<Result<SupplierViewDto>> ChangeAsync(Guid id, byte[] rowVersion, Action<Supplier> change, CancellationToken cancellationToken)
    {
        var supplier = await db.Suppliers.FirstOrDefaultAsync(s => s.Id == id, cancellationToken);
        if (supplier is null) return CommonErrors.NotFound(nameof(Supplier));
        var version = db.CheckAndTrackVersion(supplier, rowVersion);
        if (version.IsFailure) return version.Error;
        change(supplier);
        await db.SaveChangesAsync(cancellationToken);
        var partner = await db.Partners.AsNoTracking().FirstAsync(p => p.Id == supplier.PartnerId, cancellationToken);
        return new SupplierViewDto(supplier.ToDto(), partner.Code, partner.Name);
    }
}
