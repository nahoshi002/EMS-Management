using System.Security.Cryptography;
using Ems.BuildingBlocks.Application.Errors;
using Ems.BuildingBlocks.Application.Files;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Persistence;
using Ems.BuildingBlocks.Application.Security;
using Ems.Modules.Documents.Contracts;
using Ems.Modules.Documents.Domain;
using Ems.SharedKernel.Results;
using Ems.SharedKernel.Time;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Ems.Modules.Documents.Application.Documents;

// FR-DOC-004 (phiên bản, ngày hiệu lực, một bản hiện hành), FR-DOC-005 (thay tệp tạo phiên bản), FR-DOC-006 (quyền tải tệp),
// BR-DOC-01 (bằng chứng bất biến), SQ11 (phát hành và tải đúng quyền), API-DOC-07, ADR-0005 (IFileStore).

[RequirePermission(DocumentPermissions.Read)]
public sealed record ListDocumentVersionsQuery(Guid DocumentId) : IQuery<IReadOnlyList<DocumentVersionDto>>;

[RequirePermission(DocumentPermissions.Read)]
public sealed record GetCurrentDocumentVersionQuery(Guid DocumentId, DateOnly? On) : IQuery<DocumentVersionDto>;

internal sealed class VersionQueryHandlers(IDocumentsDbContext db, DocumentAccess access, TimeProvider clock) :
    IQueryHandler<ListDocumentVersionsQuery, IReadOnlyList<DocumentVersionDto>>,
    IQueryHandler<GetCurrentDocumentVersionQuery, DocumentVersionDto>
{
    public async Task<Result<IReadOnlyList<DocumentVersionDto>>> Handle(ListDocumentVersionsQuery query, CancellationToken cancellationToken)
    {
        if (await access.FindAsync(DocumentPermissions.Read, query.DocumentId, cancellationToken) is null)
            return CommonErrors.NotFound(nameof(Document));

        var items = await db.DocumentVersions.AsNoTracking().Where(v => v.DocumentId == query.DocumentId)
            .OrderByDescending(v => v.VersionNumber).Select(DocumentVersionMappings.Projection).ToListAsync(cancellationToken);
        return Result.Success<IReadOnlyList<DocumentVersionDto>>(items);
    }

    /// <summary>FR-DOC-004: bản hiện hành tại ngày tra cứu (mặc định hôm nay) – chỉ văn bản đã phát hành mới có.</summary>
    public async Task<Result<DocumentVersionDto>> Handle(GetCurrentDocumentVersionQuery query, CancellationToken cancellationToken)
    {
        var document = await access.FindAsync(DocumentPermissions.Read, query.DocumentId, cancellationToken);
        if (document is null) return CommonErrors.NotFound(nameof(Document));
        if (document.Status != DocumentStatus.Published) return CommonErrors.NotFound(nameof(DocumentVersion));

        var versions = await db.DocumentVersions.AsNoTracking().Where(v => v.DocumentId == query.DocumentId).ToListAsync(cancellationToken);
        var current = DocumentVersionRules.CurrentOn(versions, query.On ?? clock.GetLocalToday());
        return current is null ? CommonErrors.NotFound(nameof(DocumentVersion)) : current.ToDto();
    }
}

/// <summary>Tải lên phiên bản tệp mới cho văn bản nháp. <paramref name="Content"/> phải đọc lại được (seekable).</summary>
[RequirePermission(DocumentPermissions.Update)]
public sealed record UploadDocumentVersionCommand(
    Guid DocumentId, string FileName, Stream Content, DateOnly? EffectiveFrom, DateOnly? EffectiveTo) : ICommand<DocumentVersionDto>;

internal sealed class UploadDocumentVersionValidator : AbstractValidator<UploadDocumentVersionCommand>
{
    public UploadDocumentVersionValidator()
    {
        RuleFor(x => x.FileName).Must(n => !string.IsNullOrWhiteSpace(Path.GetFileName(n))).WithMessage(_ => Texts.T("Thiếu tên tệp."))
            .Must(n => Path.GetFileName(n).Length <= 300).WithMessage(_ => Texts.T("Tên tệp tối đa 300 ký tự."));
        RuleFor(x => x.Content).Must(s => s.CanSeek && s.CanRead).WithMessage(_ => Texts.T("Nội dung tệp không đọc được."));
        RuleFor(x => x.EffectiveTo).GreaterThan(x => x.EffectiveFrom).When(x => x.EffectiveFrom.HasValue && x.EffectiveTo.HasValue)
            .WithMessage(_ => Texts.T("Ngày hết hiệu lực phải sau ngày bắt đầu hiệu lực."));
    }
}

internal sealed class UploadDocumentVersionHandler(
    IDocumentsDbContext db,
    ICurrentUser currentUser,
    DocumentAccess access,
    IFileStore files,
    IOptions<DocumentOptions> options) : ICommandHandler<UploadDocumentVersionCommand, DocumentVersionDto>
{
    public async Task<Result<DocumentVersionDto>> Handle(UploadDocumentVersionCommand command, CancellationToken cancellationToken)
    {
        var document = await access.FindAsync(DocumentPermissions.Update, command.DocumentId, cancellationToken);
        if (document is null) return CommonErrors.NotFound(nameof(Document));
        document.EnsureDraft(); // BR-DOC-01: phiên bản đã dùng để duyệt không bị thay

        // Kiểm soát dung lượng và loại tệp khi tiếp nhận (thiết kế NAH mục DOC).
        var settings = options.Value;
        if (command.Content.Length == 0) return DocumentErrors.EmptyFile;
        if (command.Content.Length > settings.MaxFileSizeBytes) return DocumentErrors.FileTooLarge(settings.MaxFileSizeBytes);
        var mime = await FileTypeInspector.DetectAsync(command.FileName, command.Content, settings.EffectiveExtensions, cancellationToken);
        if (mime is null) return DocumentErrors.FileTypeNotAllowed(Path.GetExtension(command.FileName));

        // Ghi tệp TRƯỚC transaction CSDL (quy tắc 8: không gọi hệ thống ngoài trong transaction). Kho chỉ ghi thêm:
        // nếu lưu CSDL thất bại, tệp mồ côi không được tham chiếu và không ai tải được.
        var stored = await files.PutAsync(currentUser.CompanyId, command.Content, cancellationToken);

        var next = (await db.DocumentVersions.Where(v => v.DocumentId == document.Id)
            .MaxAsync(v => (int?)v.VersionNumber, cancellationToken) ?? 0) + 1;
        var version = DocumentVersion.Create(currentUser.CompanyId, document.Id, next, stored.StorageKey, command.FileName, mime,
            stored.SizeBytes, stored.Sha256, command.EffectiveFrom, command.EffectiveTo);

        // Khóa lạc quan trên Document: tải lên song song với trình duyệt/tải lên khác → một bên nhận 412.
        db.LockForUpdate(document);
        db.DocumentVersions.Add(version);
        await db.SaveChangesAsync(cancellationToken);
        return version.ToDto();
    }
}

/// <summary>Tệp được phép tải. Endpoint chịu trách nhiệm đóng luồng.</summary>
public sealed record DocumentFile(Stream Content, string FileName, string MimeType, string Checksum);

/// <summary>API-DOC-07: tải tệp sau khi kiểm tra quyền tài liệu và quyền hồ sơ nguồn (FR-DOC-006, SQ11).</summary>
[RequirePermission(DocumentPermissions.Download)]
public sealed record DownloadDocumentVersionQuery(Guid DocumentVersionId) : IQuery<DocumentFile>;

internal sealed class DownloadDocumentVersionHandler(
    IDocumentsDbContext db,
    DocumentAccess access,
    IFileStore files,
    IAccessDeniedRecorder denied,
    ILogger<DownloadDocumentVersionHandler> logger) : IQueryHandler<DownloadDocumentVersionQuery, DocumentFile>
{
    public async Task<Result<DocumentFile>> Handle(DownloadDocumentVersionQuery query, CancellationToken cancellationToken)
    {
        var version = await db.DocumentVersions.AsNoTracking().FirstOrDefaultAsync(v => v.Id == query.DocumentVersionId, cancellationToken);
        // Ngoài phạm vi văn bản: trả như không tồn tại – biết mã tệp không đủ để tải (FR-DOC-006).
        if (version is null || await access.FindAsync(DocumentPermissions.Download, version.DocumentId, cancellationToken) is null)
            return CommonErrors.NotFound(nameof(DocumentVersion));

        // SQ11 "alt Có đủ quyền / else Ngoài quyền": cần cả quyền ở hồ sơ nguồn liên kết (BR-DOC-01).
        if (!await access.SourcesAllowAsync(version.DocumentId, cancellationToken))
        {
            await denied.RecordAsync("Document_Version", "Document_Link source", cancellationToken);
            return DocumentErrors.SourceAccessDenied;
        }

        // BR-DOC-01: kiểm tra toàn vẹn trước khi giao tệp.
        await using (var check = await files.OpenReadAsync(version.StorageKey, cancellationToken))
        {
            if (check is null) return DocumentErrors.FileMissing;
            var actual = Convert.ToHexStringLower(await SHA256.HashDataAsync(check, cancellationToken));
            if (!string.Equals(actual, version.Checksum.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                logger.LogError("Checksum lệch cho Document_Version {VersionId}: lưu {Expected}, đọc {Actual}",
                    version.Id, version.Checksum, actual);
                return DocumentErrors.FileIntegrityFailed;
            }
        }

        // SQ11 "Nội dung tệp và ghi lịch sử"; NV-03 đề xuất: mọi lượt tải ghi Audit_Log. Ghi xong mới giao tệp.
        db.RecordAccess("Document_Version", version.Id, "Download",
            new { version.DocumentId, version.VersionNumber, version.Checksum });
        await db.SaveChangesAsync(cancellationToken);

        var content = await files.OpenReadAsync(version.StorageKey, cancellationToken);
        return content is null
            ? DocumentErrors.FileMissing
            : new DocumentFile(content, version.FileName, version.MimeType, version.Checksum.Trim());
    }
}
