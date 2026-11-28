using Ems.BuildingBlocks.Application.Exports;
using Ems.BuildingBlocks.Application.Paging;
using Ems.Modules.Documents.Domain;
using Ems.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace Ems.Modules.Documents.Application;

/// <summary>
/// Xuất danh mục văn bản (FR-SYS-006): cùng phạm vi và bộ lọc với API-DOC-01 – không lộ tên tài liệu ngoài quyền (FR-DOC-007).
/// Chỉ siêu dữ liệu và phiên bản mới nhất; tệp vẫn tải riêng qua API-DOC-07 có kiểm tra quyền nguồn.
/// </summary>
internal sealed class DocumentExportHandler(IDocumentsDbContext db, DocumentAccess access) : IExportHandler
{
    public string ExportType => nameof(Document);

    public string RequiredPermission => DocumentPermissions.Read;

    public bool SupportsColumnFilters => true;

    public IReadOnlyList<string> Filters { get; } = ["Search", "Status", "Type", "Classification"];

    public async Task<Result<ExportTable>> ExportAsync(ExportFilters filters, int maxRows, CancellationToken cancellationToken = default)
    {
        var status = filters.Enum<DocumentStatus>("Status");
        if (status.IsFailure) return status.Error;
        var search = filters.Text("Search");
        var type = filters.Text("Type");
        var classification = filters.Text("Classification");
        var versions = db.DocumentVersions;

        var columns = (await access.VisibleAsync(DocumentPermissions.Read, cancellationToken)).AsNoTracking()
            .ApplyFilters(filters.Columns, Documents.ListDocumentsHandler.Sort);
        if (columns.IsFailure) return columns.Error;
        var rows = await columns.Value
            .WhereIf(search is not null, d => d.Code.Contains(search!) || d.Name.Contains(search!))
            .WhereIf(status.Value.HasValue, d => d.Status == status.Value)
            .WhereIf(type is not null, d => d.Type == type)
            .WhereIf(classification is not null, d => d.Classification == classification)
            .OrderBy(d => d.Code).Take(maxRows + 1)
            .Select(d => new
            {
                d.Code, d.Name, d.Type, d.Classification, d.Status, d.CreatedAt,
                LatestVersion = versions.Where(v => v.DocumentId == d.Id).Max(v => (int?)v.VersionNumber),
            })
            .ToListAsync(cancellationToken);

        return new ExportTable(
            ["Document_Code", "Document_Name", "Document_Type", "Document_Classification", "Document_Status", "Phien_Ban_Moi_Nhat", "Document_Created_At"],
            rows.Select(r => (IReadOnlyList<string?>)
            [
                r.Code, r.Name, r.Type, r.Classification, r.Status.ToString(), r.LatestVersion?.ToString(), r.CreatedAt.ToString("O"),
            ]).ToList());
    }
}
