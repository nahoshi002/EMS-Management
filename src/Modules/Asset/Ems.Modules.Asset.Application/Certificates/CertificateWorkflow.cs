using Ems.BuildingBlocks.Application.Errors;
using Ems.BuildingBlocks.Application.Security;
using Ems.BuildingBlocks.Application.Workflow;
using Ems.Modules.Asset.Domain;
using Ems.SharedKernel.Domain;
using Ems.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Ems.Modules.Asset.Application.Certificates;

/// <summary>
/// Giấy là hồ sơ nguồn của quy trình phê duyệt nội bộ (Resource_Type = "Equipment_Certificate", FR-EQC-006). Trình được khi còn nháp,
/// thời hạn đủ thông tin (UAT-X-007) và đã được EQA xác minh đạt + chấp nhận. Mọi sửa nháp, thêm phạm vi/tệp đổi Row_Version (BR-WF-01).
/// </summary>
internal sealed class CertificateWorkflowResource(IAssetDbContext db) : IWorkflowResourceProvider
{
    public const string Type = "Equipment_Certificate";

    public string ResourceType => Type;

    public async Task<Result<WorkflowResourceSnapshot>> GetSnapshotAsync(Guid resourceId, CancellationToken cancellationToken = default)
    {
        var certificate = await db.EquipmentCertificates.AsNoTracking().FirstOrDefaultAsync(c => c.Id == resourceId, cancellationToken);
        if (certificate is null) return CommonErrors.NotFound(nameof(EquipmentCertificate));
        try
        {
            certificate.EnsureReadyForApproval();
        }
        catch (DomainException ex)
        {
            return ex.Error;
        }

        return new WorkflowResourceSnapshot(VersionOf(certificate), certificate.CreatedByUserId, Amount: null);
    }

    public static string VersionOf(EquipmentCertificate c) => $"{Convert.ToBase64String(c.RowVersion)}|{(c.UpdatedAt ?? c.CreatedAt).UtcTicks}";
}

/// <summary>
/// Worker: Approved → giấy Active nếu vẫn đúng phiên bản đã duyệt. Giấy mới có hiệu lực tương lai chỉ được tính từ Valid_From_At
/// (BR-EQC-05) – trạng thái Active không thay giấy cũ sớm. Idempotent.
/// </summary>
internal sealed class CertificateWorkflowOutcome(IAssetDbContext db, ILogger<CertificateWorkflowOutcome> logger) : IWorkflowOutcomeHandler
{
    public string ResourceType => CertificateWorkflowResource.Type;

    public async Task ApplyAsync(WorkflowCompletion completion, CancellationToken cancellationToken = default)
    {
        if (completion.Outcome != WorkflowOutcome.Approved) return;
        var certificate = await db.EquipmentCertificates.FirstOrDefaultAsync(c => c.Id == completion.ResourceId, cancellationToken);
        if (certificate is null || !certificate.IsDraft) return;
        if (CertificateWorkflowResource.VersionOf(certificate) != completion.ResourceVersion)
        {
            logger.LogWarning("Giấy {CertificateId} đã đổi sau khi duyệt (quy trình {InstanceId}); cần trình lại.", certificate.Id, completion.InstanceId);
            return;
        }

        certificate.Activate();
        await db.SaveChangesAsync(cancellationToken);
    }
}

/// <summary>Giấy làm nguồn liên kết đa loại (DOC Document_Link cho tệp bằng chứng, SYS): theo EQC.EquipmentCertificate.Read và phạm vi thiết bị.</summary>
internal sealed class CertificateResourceAccess(IAssetDbContext db, IPermissionService permissions, AssetAccess access) : IResourceAccessProvider
{
    public string ResourceType => CertificateWorkflowResource.Type;

    public Task<bool> ExistsAsync(Guid resourceId, CancellationToken cancellationToken = default) =>
        db.EquipmentCertificates.AnyAsync(c => c.Id == resourceId, cancellationToken);

    public async Task<bool> CanReadAsync(Guid resourceId, CancellationToken cancellationToken = default) =>
        await permissions.HasPermissionAsync(CertificatePermissions.Read, cancellationToken)
        && await access.FindCertificateAsync(CertificatePermissions.Read, resourceId, cancellationToken) is not null;
}
