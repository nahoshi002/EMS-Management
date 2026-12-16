using System.Security.Cryptography;
using Ems.BuildingBlocks.Application;
using Ems.BuildingBlocks.Application.Exports;
using Ems.BuildingBlocks.Application.Files;
using Ems.BuildingBlocks.Application.Security;
using Microsoft.Extensions.Logging;
using Ems.BuildingBlocks.Application.Workflow;
using Ems.Modules.Documents.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Ems.Modules.Documents.Application;

internal sealed class DocumentsModuleApi(
    IDocumentsDbContext db,
    IPermissionService permissions,
    DocumentAccess access,
    IFileStore files,
    ICurrentUser currentUser,
    Microsoft.Extensions.Options.IOptions<DocumentOptions> options,
    ILogger<DocumentsModuleApi> logger) : IDocumentsModuleApi
{
    public async Task<Ems.SharedKernel.Results.Result<DocumentVersionInfo>> CreateSystemEvidenceAsync(string name, string fileName, Stream content,
        string sourceType, Guid sourceId, CancellationToken cancellationToken = default)
    {
        // Cùng kiểm soát tiếp nhận tệp như API-DOC tải lên (thiết kế NAH mục DOC).
        var settings = options.Value;
        if (content.Length == 0) return Domain.DocumentErrors.EmptyFile;
        if (content.Length > settings.MaxFileSizeBytes) return Domain.DocumentErrors.FileTooLarge(settings.MaxFileSizeBytes);
        var safeName = Path.GetFileName(fileName);
        if (string.IsNullOrWhiteSpace(safeName) || safeName.Length > 300) return Ems.SharedKernel.Results.Error.Validation("file", "Tên tệp không hợp lệ.");
        var mime = await FileTypeInspector.DetectAsync(safeName, content, settings.EffectiveExtensions, cancellationToken);
        if (mime is null) return Domain.DocumentErrors.FileTypeNotAllowed(Path.GetExtension(safeName));
        var provider = access.SourceProvider(sourceType);
        if (provider is null) return Domain.DocumentErrors.SourceTypeNotSupported(sourceType);
        if (!await provider.ExistsAsync(sourceId, cancellationToken)) return Ems.BuildingBlocks.Application.Errors.CommonErrors.ReferenceNotFound(sourceType, "sourceId");

        // Ghi tệp trước transaction CSDL (quy tắc 8); kho chỉ ghi thêm.
        var stored = await files.PutAsync(currentUser.CompanyId, content, cancellationToken);
        var code = $"CT-{DateTime.UtcNow:yyyyMMddHHmmss}-{Guid.NewGuid().ToString("N")[..8].ToUpperInvariant()}";
        var document = Domain.Document.Create(currentUser.CompanyId, code, name, "Chung_Tu", "Noi_Bo");
        db.Documents.Add(document);
        await db.SaveChangesAsync(cancellationToken); // cấp Document_ID trước khi tạo phiên bản và liên kết
        var version = Domain.DocumentVersion.Create(currentUser.CompanyId, document.Id, 1, stored.StorageKey, safeName, mime, stored.SizeBytes,
            stored.Sha256, null, null);
        db.DocumentVersions.Add(version);
        db.DocumentLinks.Add(Domain.DocumentLink.Create(currentUser.CompanyId, document.Id, sourceType, sourceId, "Theo_Nguon"));
        await db.SaveChangesAsync(cancellationToken);
        return new DocumentVersionInfo(version.Id, document.Id, 1, safeName, mime, stored.SizeBytes, stored.Sha256);
    }

    public Task<bool> DocumentExistsAsync(Guid documentId, CancellationToken cancellationToken = default) =>
        db.Documents.AnyAsync(d => d.Id == documentId, cancellationToken);

    public Task<bool> DocumentVersionExistsAsync(Guid documentVersionId, CancellationToken cancellationToken = default) =>
        db.DocumentVersions.AnyAsync(v => v.Id == documentVersionId, cancellationToken);

    public async Task<bool> CanDownloadVersionAsync(Guid documentVersionId, CancellationToken cancellationToken = default)
    {
        if (!await permissions.HasPermissionAsync(DocumentPermissions.Download, cancellationToken)) return false;
        var documentId = await db.DocumentVersions.AsNoTracking().Where(v => v.Id == documentVersionId)
            .Select(v => (Guid?)v.DocumentId).FirstOrDefaultAsync(cancellationToken);
        return documentId is { } id
               && await access.FindAsync(DocumentPermissions.Download, id, cancellationToken) is not null
               && await access.SourcesAllowAsync(id, cancellationToken);
    }

    public async Task<IReadOnlyList<LinkedDocumentInfo>> GetLinkedDocumentsAsync(string sourceType, Guid sourceId, DateOnly on,
        CancellationToken cancellationToken = default)
    {
        var linked = db.DocumentLinks.AsNoTracking().Where(l => l.SourceType == sourceType && l.SourceId == sourceId).Select(l => l.DocumentId);
        var documents = await (await access.VisibleAsync(DocumentPermissions.Read, cancellationToken)).AsNoTracking()
            .Where(d => linked.Contains(d.Id)).OrderBy(d => d.Code).ToListAsync(cancellationToken);
        var ids = documents.Select(d => d.Id).ToList();
        var versions = await db.DocumentVersions.AsNoTracking().Where(v => ids.Contains(v.DocumentId)).ToListAsync(cancellationToken);
        return documents.Select(d =>
        {
            var own = versions.Where(v => v.DocumentId == d.Id).ToList();
            var current = own.Where(v => (v.EffectiveFrom is null || v.EffectiveFrom <= on) && (v.EffectiveTo is null || on < v.EffectiveTo))
                .OrderByDescending(v => v.VersionNumber).FirstOrDefault();
            var latest = own.Where(v => v.EffectiveFrom is not null || v.EffectiveTo is not null).OrderByDescending(v => v.EffectiveFrom)
                .ThenByDescending(v => v.VersionNumber).FirstOrDefault();
            return new LinkedDocumentInfo(d.Id, d.Code, d.Name, d.Type, d.Status.ToString(), current?.VersionNumber, current?.EffectiveFrom,
                current?.EffectiveTo, latest?.EffectiveTo);
        }).ToList();
    }

    public async Task<IReadOnlyDictionary<Guid, DocumentVersionInfo>> GetVersionsAsync(IReadOnlyCollection<Guid> documentVersionIds,
        CancellationToken cancellationToken = default) =>
        await db.DocumentVersions.AsNoTracking().Where(v => documentVersionIds.Contains(v.Id))
            .Select(v => new DocumentVersionInfo(v.Id, v.DocumentId, v.VersionNumber, v.FileName, v.MimeType, v.SizeBytes, v.Checksum))
            .ToDictionaryAsync(v => v.Id, cancellationToken);

    public async Task<DocumentFileContent?> ReadVersionForSystemAsync(Guid documentVersionId, string purpose,
        CancellationToken cancellationToken = default)
    {
        var version = await db.DocumentVersions.AsNoTracking().FirstOrDefaultAsync(v => v.Id == documentVersionId, cancellationToken);
        if (version is null) return null;

        await using var stream = await files.OpenReadAsync(version.StorageKey, cancellationToken);
        if (stream is null) return null;
        using var buffer = new MemoryStream();
        await stream.CopyToAsync(buffer, cancellationToken);
        var bytes = buffer.ToArray();
        // BR-DOC-01: kiểm tra toàn vẹn trước khi giao tệp ra ngoài.
        if (!string.Equals(Convert.ToHexStringLower(SHA256.HashData(bytes)), version.Checksum.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            logger.LogError("Checksum lệch cho Document_Version {VersionId} khi đọc cho {Purpose}.", version.Id, purpose);
            return null;
        }

        // NV-03: mọi lượt đọc tệp ghi Audit_Log (kể cả do hệ thống gửi thư).
        db.RecordAccess("Document_Version", version.Id, purpose, new { version.DocumentId, version.VersionNumber, version.Checksum });
        await db.SaveChangesAsync(cancellationToken);
        return new DocumentFileContent(version.FileName, version.MimeType, bytes, version.Checksum.Trim());
    }
}

public static class DependencyInjection
{
    public static IServiceCollection AddDocumentsApplication(this IServiceCollection services)
    {
        services.AddScoped<Ems.BuildingBlocks.Application.Dashboard.IDashboardContributor, DocumentsDashboard>();
        services.AddModuleApplication(typeof(DependencyInjection).Assembly);
        services.AddScoped<DocumentAccess>();
        services.AddScoped<DocumentPeople>();
        services.AddScoped<Documents.DocumentIssuing>();
        services.AddScoped<Documents.RetentionArchiver>();
        services.AddScoped<Documents.DocumentNotifier>(); // B4, LN-C15: thông báo từ sự kiện Outbox
        services.AddScoped<IDocumentsModuleApi, DocumentsModuleApi>();
        services.AddScoped<IWorkflowResourceProvider, DocumentWorkflowResource>();
        services.AddScoped<IWorkflowOutcomeHandler, DocumentWorkflowOutcome>();
        services.AddScoped<Ems.Modules.Platform.Contracts.ISigningCompletionHandler, Documents.DocumentSigningCompletion>();
        services.AddScoped<IResourceAccessProvider, DocumentResourceAccess>();
        services.AddScoped<BuildingBlocks.Application.Exports.IExportHandler, DocumentExportHandler>();
        services.AddOptions<DocumentOptions>();
        AddExports(services);
        return services;
    }

    /// <summary>
    /// Xuất danh sách xlsx (quyết định 2026-11-23): gọi lại chính truy vấn danh sách (cùng quyền, phạm vi, bộ lọc như màn hình). Tên bộ lọc = tham số API danh sách.
    /// Sổ văn bản (UI) dùng API Document_Registry nên có loại xuất riêng; loại "Document" (API-DOC-01) giữ nguyên.
    /// </summary>
    private static void AddExports(IServiceCollection services)
    {
        services.AddListExport<RegistryEntryDto>("Document_Registry", DocumentPermissions.Read,
            ["Search", "Department_ID", "Document_Type_ID", "Direction", "Urgency", "Status", "From", "To", "Retention_Due", "Unclassified", "Unpublished",
                "Assignments_Overdue"],
            (f, page) =>
            {
                var department = f.Guid("Department_ID");
                if (department.IsFailure) return department.Error;
                var type = f.Guid("Document_Type_ID");
                if (type.IsFailure) return type.Error;
                var direction = f.Enum<Domain.DocumentDetailDirection>("Direction");
                if (direction.IsFailure) return direction.Error;
                var urgency = f.Enum<Domain.DocumentDetailUrgency>("Urgency");
                if (urgency.IsFailure) return urgency.Error;
                var status = f.Enum<Domain.DocumentStatus>("Status");
                if (status.IsFailure) return status.Error;
                var from = f.Date("From");
                if (from.IsFailure) return from.Error;
                var to = f.Date("To");
                if (to.IsFailure) return to.Error;
                return ListExports.Paged(new Documents.ListRegistryQuery(page, f.Text("Search"), department.Value, type.Value, direction.Value, urgency.Value,
                    status.Value, from.Value, to.Value, IsTrue(f, "Retention_Due"), IsTrue(f, "Unclassified"), IsTrue(f, "Unpublished"),
                    IsTrue(f, "Assignments_Overdue")));
            },
            ListExports.Col<RegistryEntryDto>("Số, ký hiệu", r => r.Detail?.Number ?? r.Document.Code),
            ListExports.Col<RegistryEntryDto>("Ngày văn bản", r => r.Detail?.DocumentDate, CellKind.Date),
            ListExports.Col<RegistryEntryDto>("Tên / tiêu đề", r => r.Document.Name),
            ListExports.Col<RegistryEntryDto>("Độ khẩn", r => r.Detail?.Urgency switch
            {
                null => null,
                "Normal" => "Thường",
                "Urgent" => "Khẩn",
                "Flash" => "Hỏa tốc",
                var u => u,
            }),
            ListExports.Col<RegistryEntryDto>("Trích yếu", r => r.Detail?.Summary),
            ListExports.Col<RegistryEntryDto>("Loại văn bản", r => r.TypeName ?? "Chưa phân loại"),
            ListExports.Col<RegistryEntryDto>("Đơn vị quản lý", r => r.DepartmentName),
            ListExports.Col<RegistryEntryDto>("Hướng", r => r.Detail?.Direction switch
            {
                null => null,
                "Incoming" => "Văn bản đến",
                "Outgoing" => "Văn bản đi",
                "Internal" => "Nội bộ",
                var d => d,
            }),
            ListExports.Col<RegistryEntryDto>("Trạng thái", r => StatusLabels.Of(r.Document.Status)));

        services.AddArrayExport<DocumentTypeDto>("Document_Type", DocumentPermissions.Read, ["Include_Inactive"],
            f => ListExports.Array(new Documents.ListDocumentTypesQuery(IsTrue(f, "Include_Inactive"))),
            ListExports.Col<DocumentTypeDto>("Mã loại", r => r.Code),
            ListExports.Col<DocumentTypeDto>("Ký hiệu", r => r.Symbol),
            ListExports.Col<DocumentTypeDto>("Tên loại", r => r.Name),
            ListExports.Col<DocumentTypeDto>("Thời hạn lưu (năm)", r => r.RetentionYears is { } years ? years.ToString(System.Globalization.CultureInfo.InvariantCulture) : "Vĩnh viễn"),
            ListExports.Col<DocumentTypeDto>("Trạng thái", r => StatusLabels.Of(r.Status)));
    }

    private static bool IsTrue(ExportFilters f, string name) => bool.TryParse(f.Text(name), out var b) && b;
}
