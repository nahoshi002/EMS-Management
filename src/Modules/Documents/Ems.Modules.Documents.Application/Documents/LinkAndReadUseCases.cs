using Ems.BuildingBlocks.Application.Errors;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Persistence;
using Ems.BuildingBlocks.Application.Security;
using Ems.BuildingBlocks.Application.Validation;
using Ems.Modules.Documents.Contracts;
using Ems.Modules.Documents.Domain;
using Ems.SharedKernel.Results;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace Ems.Modules.Documents.Application.Documents;

// FR-DOC-005 (hồ sơ bằng chứng theo đối tượng nguồn), CL09 L01, quy tắc 11 (liên kết đa loại), FR-DOC-008 (xác nhận đã đọc).

[RequirePermission(DocumentPermissions.Read)]
public sealed record ListDocumentLinksQuery(Guid DocumentId) : IQuery<IReadOnlyList<DocumentLinkDto>>;

[RequirePermission(DocumentPermissions.Update)]
public sealed record CreateDocumentLinkCommand(Guid DocumentId, string SourceType, Guid SourceId, string AccessPolicy)
    : ICommand<DocumentLinkDto>;

internal sealed class CreateDocumentLinkValidator : AbstractValidator<CreateDocumentLinkCommand>
{
    public CreateDocumentLinkValidator()
    {
        RuleFor(x => x.SourceType).RequiredText(100);
        RuleFor(x => x.SourceId).RequiredId();
        RuleFor(x => x.AccessPolicy).RequiredText(100);
    }
}

internal sealed class LinkHandlers(IDocumentsDbContext db, ICurrentUser currentUser, DocumentAccess access) :
    IQueryHandler<ListDocumentLinksQuery, IReadOnlyList<DocumentLinkDto>>,
    ICommandHandler<CreateDocumentLinkCommand, DocumentLinkDto>
{
    public async Task<Result<IReadOnlyList<DocumentLinkDto>>> Handle(ListDocumentLinksQuery query, CancellationToken cancellationToken)
    {
        if (await access.FindAsync(DocumentPermissions.Read, query.DocumentId, cancellationToken) is null)
            return CommonErrors.NotFound(nameof(Document));

        var items = await db.DocumentLinks.AsNoTracking().Where(l => l.DocumentId == query.DocumentId)
            .OrderBy(l => l.CreatedAt).Select(DocumentLinkMappings.Projection).ToListAsync(cancellationToken);
        return Result.Success<IReadOnlyList<DocumentLinkDto>>(items);
    }

    public async Task<Result<DocumentLinkDto>> Handle(CreateDocumentLinkCommand command, CancellationToken cancellationToken)
    {
        var document = await access.FindAsync(DocumentPermissions.Update, command.DocumentId, cancellationToken);
        if (document is null) return CommonErrors.NotFound(nameof(Document));
        document.EnsureDraft(); // BR-DOC-01: liên kết của bản đã dùng để duyệt giữ nguyên

        // Quy tắc 11: loại nguồn thuộc danh mục cho phép (có bộ kiểm tra), hồ sơ nguồn tồn tại trong công ty.
        var sourceType = command.SourceType.Trim();
        var provider = access.SourceProvider(sourceType);
        if (provider is null) return DocumentErrors.SourceTypeNotSupported(sourceType);
        if (!await provider.ExistsAsync(command.SourceId, cancellationToken)) return CommonErrors.ReferenceNotFound(sourceType, "sourceId");
        // Không gắn văn bản vào hồ sơ mà chính người gắn không được xem.
        if (!await provider.CanReadAsync(command.SourceId, cancellationToken)) return DocumentErrors.SourceAccessDenied;

        if (await db.DocumentLinks.AnyAsync(l => l.DocumentId == document.Id && l.SourceType == sourceType && l.SourceId == command.SourceId,
                cancellationToken))
            return Error.Conflict("DOC_LINK_DUPLICATE", "Văn bản đã liên kết với hồ sơ này.");

        var link = DocumentLink.Create(currentUser.CompanyId, document.Id, sourceType, command.SourceId, command.AccessPolicy);
        db.LockForUpdate(document); // chặn trình duyệt song song với việc thêm liên kết
        db.DocumentLinks.Add(link);
        await db.SaveChangesAsync(cancellationToken);
        return link.ToDto();
    }
}

/// <summary>FR-DOC-008: người dùng hiện tại xác nhận đã đọc một phiên bản. Gửi lại không tạo bản ghi trùng.</summary>
[RequirePermission(DocumentPermissions.Read)]
public sealed record ConfirmDocumentReadCommand(Guid DocumentVersionId) : ICommand<DocumentReadDto>;

/// <summary>FR-DOC-008: ai đã xác nhận đọc phiên bản nào (theo dõi theo phiên bản).</summary>
[RequirePermission(DocumentPermissions.TrackRead)]
public sealed record ListDocumentReadsQuery(Guid DocumentVersionId) : IQuery<IReadOnlyList<DocumentReadDto>>;

internal sealed class ReadHandlers(IDocumentsDbContext db, ICurrentUser currentUser, DocumentAccess access, TimeProvider clock) :
    ICommandHandler<ConfirmDocumentReadCommand, DocumentReadDto>,
    IQueryHandler<ListDocumentReadsQuery, IReadOnlyList<DocumentReadDto>>
{
    public async Task<Result<DocumentReadDto>> Handle(ConfirmDocumentReadCommand command, CancellationToken cancellationToken)
    {
        var version = await db.DocumentVersions.AsNoTracking().FirstOrDefaultAsync(v => v.Id == command.DocumentVersionId, cancellationToken);
        var document = version is null ? null : await access.FindAsync(DocumentPermissions.Read, version.DocumentId, cancellationToken);
        if (version is null || document is null) return CommonErrors.NotFound(nameof(DocumentVersion));
        if (document.Status != DocumentStatus.Published) return DocumentErrors.ReadRequiresPublished;

        var existing = await db.DocumentReads.AsNoTracking()
            .FirstOrDefaultAsync(r => r.DocumentVersionId == version.Id && r.UserId == currentUser.UserId, cancellationToken);
        if (existing is not null) return existing.ToDto();

        var read = DocumentRead.Create(currentUser.CompanyId, version.Id, currentUser.UserId, clock.GetUtcNow());
        db.DocumentReads.Add(read);
        await db.SaveChangesAsync(cancellationToken);
        return read.ToDto();
    }

    public async Task<Result<IReadOnlyList<DocumentReadDto>>> Handle(ListDocumentReadsQuery query, CancellationToken cancellationToken)
    {
        var version = await db.DocumentVersions.AsNoTracking().FirstOrDefaultAsync(v => v.Id == query.DocumentVersionId, cancellationToken);
        if (version is null || await access.FindAsync(DocumentPermissions.TrackRead, version.DocumentId, cancellationToken) is null)
            return CommonErrors.NotFound(nameof(DocumentVersion));

        var items = await db.DocumentReads.AsNoTracking().Where(r => r.DocumentVersionId == version.Id)
            .OrderBy(r => r.ReadAt).Select(DocumentReadMappings.Projection).ToListAsync(cancellationToken);
        return Result.Success<IReadOnlyList<DocumentReadDto>>(items);
    }
}
