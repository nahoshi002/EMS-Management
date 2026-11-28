using Ems.BuildingBlocks.Application.Errors;
using Ems.BuildingBlocks.Application.Files;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Persistence;
using Ems.BuildingBlocks.Application.Security;
using Ems.Modules.Documents.Domain;
using Ems.Modules.Platform.Contracts;
using Ems.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace Ems.Modules.Documents.Application.Documents;

// Ký số VNPT SmartCA cho văn bản (2026-11-28, chủ dự án): người có quyền ký ký phiên bản PDF mới nhất của văn bản Đã duyệt; trạng thái quy trình giữ nguyên,
// văn bản có thêm "trạng thái ký số" (lượt ký mới nhất); bản đã ký lưu thành phiên bản mới, bản gốc giữ nguyên (AC08 "Ký và lưu kết quả với bản gốc").

/// <param name="SignerIdNumber">Số định danh SmartCA của người ký (CCCD/CMND/hộ chiếu/MST) – nhập mỗi lần, không lưu sau lượt ký.</param>
[RequirePermission(DocumentPermissions.Sign)]
public sealed record StartDocumentSigningCommand(Guid DocumentId, string SignerIdNumber) : ICommand<SigningRequestInfo>;

/// <summary>Trạng thái ký số của văn bản: lượt ký mới nhất (rỗng nếu chưa ký số lần nào).</summary>
[RequirePermission(DocumentPermissions.Read)]
public sealed record GetDocumentSigningQuery(Guid DocumentId) : IQuery<IReadOnlyList<SigningRequestInfo>>;

internal sealed class DocumentSigningHandlers(IDocumentsDbContext db, DocumentAccess access, IFileStore files, IDigitalSigningService signing,
    Ems.BuildingBlocks.Application.Settings.ISettingsReloader settings) :
    ICommandHandler<StartDocumentSigningCommand, SigningRequestInfo>,
    IQueryHandler<GetDocumentSigningQuery, IReadOnlyList<SigningRequestInfo>>
{
    public async Task<Result<SigningRequestInfo>> Handle(StartDocumentSigningCommand command, CancellationToken cancellationToken)
    {
        var document = await access.FindAsync(DocumentPermissions.Sign, command.DocumentId, cancellationToken);
        if (document is null) return CommonErrors.NotFound(nameof(Document));
        if (WorkflowSettingKeys.SigningMode(settings.Current(WorkflowSettingKeys.DocumentSigningMode)) == "Off") return DocumentErrors.SigningDisabled;
        document.EnsureCanDigitallySign();

        var version = await db.DocumentVersions.AsNoTracking().Where(v => v.DocumentId == document.Id).OrderByDescending(v => v.VersionNumber)
            .FirstOrDefaultAsync(cancellationToken);
        if (version is null) return DocumentErrors.NoVersion;
        if (!version.MimeType.Equals("application/pdf", StringComparison.OrdinalIgnoreCase)) return DocumentErrors.DigitalSignNeedsPdf;

        await using var stored = await files.OpenReadAsync(version.StorageKey, cancellationToken);
        if (stored is null) return DocumentErrors.FileMissing;
        using var pdf = new MemoryStream();
        await stored.CopyToAsync(pdf, cancellationToken);
        pdf.Position = 0;
        return await signing.StartAsync(new StartSigningRequest(SigningSources.Document, document.Id, version.FileName, pdf,
            command.SignerIdNumber, $"{document.Code} – {document.Name}"), cancellationToken);
    }

    public async Task<Result<IReadOnlyList<SigningRequestInfo>>> Handle(GetDocumentSigningQuery query, CancellationToken cancellationToken)
    {
        if (await access.FindAsync(DocumentPermissions.Read, query.DocumentId, cancellationToken) is null) return CommonErrors.NotFound(nameof(Document));
        return Result.Success(await signing.GetLatestAsync(SigningSources.Document, [query.DocumentId], cancellationToken));
    }
}

/// <summary>
/// Nhận bản đã ký từ Platform (Worker, công ty và người yêu cầu ký): thêm phiên bản PDF mới cho văn bản. Idempotent theo checksum; văn bản đã phát hành
/// hoặc đã đổi trạng thái khác thì không thêm (lượt ký ghi lỗi, bản đã ký vẫn tải được từ lượt ký).
/// </summary>
internal sealed class DocumentSigningCompletion(IDocumentsDbContext db) : ISigningCompletionHandler
{
    public string SourceType => SigningSources.Document;

    public async Task<Result> OnSignedAsync(SignedFile file, CancellationToken cancellationToken = default)
    {
        var document = await db.Documents.FirstOrDefaultAsync(d => d.Id == file.SourceId, cancellationToken);
        if (document is null) return CommonErrors.NotFound(nameof(Document));
        if (document.Status is not (DocumentStatus.Reviewed or DocumentStatus.Signed)) return DocumentErrors.DigitalSignNotAllowed;
        var versions = await db.DocumentVersions.Where(v => v.DocumentId == document.Id).ToListAsync(cancellationToken);
        if (versions.Any(v => v.Checksum == file.Sha256.ToLowerInvariant())) return Result.Success();

        var latest = versions.MaxBy(v => v.VersionNumber);
        var version = DocumentVersion.Create(document.CompanyId, document.Id, (latest?.VersionNumber ?? 0) + 1, file.StorageKey,
            $"{Path.GetFileNameWithoutExtension(file.FileName)}-da-ky-so.pdf", "application/pdf", file.SizeBytes, file.Sha256, latest?.EffectiveFrom,
            latest?.EffectiveTo);
        db.LockForUpdate(document);
        db.DocumentVersions.Add(version);
        db.RecordAccess("Document", document.Id, "Digital_Sign", new { signer = file.SignerName, signingRequestId = file.RequestId, versionNumber = version.VersionNumber });
        await db.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
