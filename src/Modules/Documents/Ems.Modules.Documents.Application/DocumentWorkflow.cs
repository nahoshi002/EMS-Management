using Ems.BuildingBlocks.Application.Errors;
using Ems.BuildingBlocks.Application.Security;
using Ems.BuildingBlocks.Application.Workflow;
using Ems.Modules.Documents.Domain;
using Ems.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Ems.Modules.Documents.Application;

/// <summary>
/// Văn bản là hồ sơ nguồn của quy trình duyệt (CL09 L01 Resource_Type = "Document").
/// Trình được khi còn nháp và có ít nhất một phiên bản tệp (AC08). Phiên bản hồ sơ = Row_Version + thời điểm sửa cuối:
/// mọi thay đổi nội dung, tệp hoặc liên kết đều đổi giá trị này (tải tệp/liên kết khóa lạc quan Document) → BR-WF-01.
/// </summary>
internal sealed class DocumentWorkflowResource(IDocumentsDbContext db) : IWorkflowResourceProvider
{
    public const string Type = nameof(Document);

    public string ResourceType => Type;

    public async Task<Result<WorkflowResourceSnapshot>> GetSnapshotAsync(Guid resourceId, CancellationToken cancellationToken = default)
    {
        var document = await db.Documents.AsNoTracking().FirstOrDefaultAsync(d => d.Id == resourceId, cancellationToken);
        if (document is null) return CommonErrors.NotFound(nameof(Document));
        if (!document.IsDraft) return DocumentErrors.NotEditable;
        if (!await db.DocumentVersions.AnyAsync(v => v.DocumentId == resourceId, cancellationToken)) return DocumentErrors.NoVersion;

        // Loại văn bản (Document_Type mã) cho điều kiện bước "chỉ áp dụng cho loại" (chốt 2026-11-28).
        return new WorkflowResourceSnapshot(VersionOf(document), document.CreatedByUserId, Amount: null, Category: document.Type);
    }

    public static string VersionOf(Document document) =>
        document.WorkflowVersion();
}

/// <summary>
/// Áp kết quả quy trình vào văn bản (chạy trong Worker): Approved → Reviewed (AC08 "Được duyệt"), chỉ khi văn bản vẫn là
/// đúng phiên bản đã duyệt (BR-WF-01). Từ chối/trả bổ sung/hủy: văn bản vẫn nháp để sửa và trình lại.
/// Idempotent: Outbox giao lại thì văn bản đã Reviewed được bỏ qua.
/// </summary>
internal sealed class DocumentWorkflowOutcome(IDocumentsDbContext db, ILogger<DocumentWorkflowOutcome> logger, Documents.DocumentIssuing issuing)
    : IWorkflowOutcomeHandler
{
    public string ResourceType => DocumentWorkflowResource.Type;

    public async Task ApplyAsync(WorkflowCompletion completion, CancellationToken cancellationToken = default)
    {
        if (completion.Outcome != WorkflowOutcome.Approved) return;

        var document = await db.Documents.FirstOrDefaultAsync(d => d.Id == completion.ResourceId, cancellationToken);
        if (document is null || !document.IsDraft) return;
        if (DocumentWorkflowResource.VersionOf(document) != completion.ResourceVersion)
        {
            logger.LogWarning("Văn bản {DocumentId} đã đổi sau khi duyệt (quy trình {InstanceId}); không chuyển Reviewed – cần trình lại.",
                document.Id, completion.InstanceId);
            return;
        }

        document.Review(hasVersion: true);
        // TN-12: văn bản tạo từ nơi đính kèm được phát hành ngay sau khi duyệt (cấp số nếu loại tự đánh số; trình ký bắt buộc → chờ ký).
        if (await db.DocumentDetails.AnyAsync(x => x.DocumentId == document.Id && x.AttachmentContext != null, cancellationToken))
        {
            await issuing.IssueApprovedAttachmentAsync(document, cancellationToken);
            return;
        }
        await db.SaveChangesAsync(cancellationToken);
    }
}

/// <summary>Văn bản làm nguồn của liên kết đa loại (vd tạo quy trình qua API-SYS-02): theo quyền DOC.Document.Read và phạm vi.</summary>
internal sealed class DocumentResourceAccess(IDocumentsDbContext db, IPermissionService permissions, DocumentAccess access)
    : IResourceAccessProvider
{
    public string ResourceType => DocumentWorkflowResource.Type;

    public Task<bool> ExistsAsync(Guid resourceId, CancellationToken cancellationToken = default) =>
        db.Documents.AnyAsync(d => d.Id == resourceId, cancellationToken);

    public async Task<bool> CanReadAsync(Guid resourceId, CancellationToken cancellationToken = default) =>
        await permissions.HasPermissionAsync(DocumentPermissions.Read, cancellationToken)
        && await access.FindAsync(DocumentPermissions.Read, resourceId, cancellationToken) is not null;
}
