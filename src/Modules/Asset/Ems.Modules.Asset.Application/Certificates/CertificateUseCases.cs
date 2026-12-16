using Ems.BuildingBlocks.Application.Errors;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Paging;
using Ems.BuildingBlocks.Application.Persistence;
using Ems.BuildingBlocks.Application.Security;
using Ems.BuildingBlocks.Application.Validation;
using Ems.Modules.Asset.Contracts;
using Ems.Modules.Asset.Domain;
using Ems.Modules.Documents.Contracts;
using Ems.Modules.Platform.Contracts;
using Ems.SharedKernel.Results;
using Ems.SharedKernel.Time;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace Ems.Modules.Asset.Application.Certificates;

// API-EQC-01..05, 08, 09 · FR-EQC-002..008, SQ05, AC04. Luồng (chốt 2026-11-11): tạo nháp (số giấy, ngày, phạm vi, tệp) →
// EQA Verify → trình phê duyệt nội bộ qua SYS → Active; Revoke có hiệu lực ngay cho lần kiểm tra sau.

[RequirePermission(CertificatePermissions.Read)]
public sealed record ListEquipmentCertificatesQuery(PageRequest Page, string? Search, Guid? EquipmentId, EquipmentCertificateKind? Kind,
    EquipmentCertificateLifecycleStatus? LifecycleStatus, EquipmentCertificateVerificationStatus? VerificationStatus, string? Expiry = null)
    : IQuery<PagedResult<EquipmentCertificateDto>>;

[RequirePermission(CertificatePermissions.Read)]
public sealed record GetEquipmentCertificateQuery(Guid Id) : IQuery<EquipmentCertificateDetailDto>;

/// <summary>API-EQC-02: tạo hồ sơ kỳ mới (nháp). Gia hạn/thực hiện lại → <paramref name="PreviousCertificateId"/> = kỳ trước (FR-EQC-007).</summary>
[RequirePermission(CertificatePermissions.Create)]
public sealed record CreateEquipmentCertificateCommand(Guid EquipmentId, Guid? PreviousCertificateId, CertificateContent Content)
    : ICommand<EquipmentCertificateDto>;

/// <summary>API-EQC-04: sửa nháp (If-Match); kết luận xác minh trước đó bị xóa.</summary>
[RequirePermission(CertificatePermissions.Update)]
public sealed record UpdateEquipmentCertificateCommand(Guid Id, byte[] RowVersion, Guid? PreviousCertificateId, CertificateContent Content)
    : ICommand<EquipmentCertificateDto>;

[RequirePermission(CertificatePermissions.Update)]
public sealed record AddCertificateScopeCommand(Guid CertificateId, string Parameter, string? Range, string? Unit, string Assessment)
    : ICommand<EquipmentCertificateScopeDto>;

[RequirePermission(CertificatePermissions.Update)]
public sealed record UpdateCertificateScopeCommand(Guid CertificateId, Guid ScopeId, byte[] RowVersion, string Parameter, string? Range,
    string? Unit, string Assessment) : ICommand<EquipmentCertificateScopeDto>;

/// <summary>Gắn phiên bản tệp bằng chứng (Document_Version bất biến của DOC – SQ05).</summary>
[RequirePermission(CertificatePermissions.Update)]
public sealed record AddCertificateDocumentCommand(Guid CertificateId, Guid DocumentVersionId) : ICommand<EquipmentCertificateDocumentDto>;

/// <summary>API-EQC-08: EQA kết luận xác minh và chấp nhận (SQ05). <paramref name="Note"/> ghi Audit_Log làm căn cứ.</summary>
[RequirePermission(CertificatePermissions.Verify)]
public sealed record VerifyEquipmentCertificateCommand(Guid Id, byte[] RowVersion, EquipmentCertificateVerificationStatus VerificationStatus,
    EquipmentCertificateAcceptanceResult AcceptanceResult, string? Note) : ICommand<EquipmentCertificateDto>;

/// <summary>API-EQC-05: trình phê duyệt nội bộ (FR-EQC-006) – 202, duyệt xong giấy Active.</summary>
[RequirePermission(CertificatePermissions.Submit)]
public sealed record SubmitEquipmentCertificateCommand(Guid Id) : ICommand<WorkflowInstanceDto>;

/// <summary>API-EQC-09: thu hồi/đình chỉ có lý do (FR-EQC-008). Lý do, người, thời điểm ghi Audit_Log.</summary>
[RequirePermission(CertificatePermissions.Revoke)]
public sealed record RevokeEquipmentCertificateCommand(Guid Id, byte[] RowVersion, string Reason) : ICommand<EquipmentCertificateDto>;

/// <summary>B8 (rà soát 2026-12-11): hủy giấy nháp đã bị từ chối/không chấp nhận (If-Match); hồ sơ giữ để tra cứu, không là căn cứ đánh giá.</summary>
[RequirePermission(CertificatePermissions.Update)]
public sealed record CancelEquipmentCertificateCommand(Guid Id, byte[] RowVersion, string? Reason = null) : ICommand<EquipmentCertificateDto>;

internal sealed class CancelEquipmentCertificateValidator : AbstractValidator<CancelEquipmentCertificateCommand>
{
    public CancelEquipmentCertificateValidator() => RuleFor(x => x.Reason).OptionalText(1000);
}

internal sealed class RevokeEquipmentCertificateValidator : AbstractValidator<RevokeEquipmentCertificateCommand>
{
    public RevokeEquipmentCertificateValidator() => RuleFor(x => x.Reason).Reason();
}

internal sealed class VerifyEquipmentCertificateValidator : AbstractValidator<VerifyEquipmentCertificateCommand>
{
    public VerifyEquipmentCertificateValidator() => RuleFor(x => x.Note).OptionalText(1000);
}

internal sealed class CertificateQueryHandlers(IAssetDbContext db, AssetAccess access, TimeProvider clock) :
    IQueryHandler<ListEquipmentCertificatesQuery, PagedResult<EquipmentCertificateDto>>,
    IQueryHandler<GetEquipmentCertificateQuery, EquipmentCertificateDetailDto>
{
    /// <summary>Dùng chung với bộ xuất (lọc theo cột, ADR-0011).</summary>
    internal static readonly SortMap<EquipmentCertificate> Sort = new SortMap<EquipmentCertificate>()
        .Add("number", c => c.Number).Add("validFrom", c => c.ValidFromAt).Add("validUntil", c => c.ValidUntilAt)
        .Add("kind", c => c.Kind).Add("createdAt", c => c.CreatedAt).Default("-validFrom");

    public async Task<Result<PagedResult<EquipmentCertificateDto>>> Handle(ListEquipmentCertificatesQuery query, CancellationToken cancellationToken)
    {
        var search = query.Search?.Trim();
        var visible = await access.VisibleCertificatesAsync(CertificatePermissions.Read, cancellationToken);
        // Expiry=Expired|Expiring: giấy mới nhất của từng thiết bị theo loại (như thẻ trang chủ – CertificateExpiry).
        List<Guid>? expiryIds = null;
        if (query.Expiry is { } expiry)
        {
            var today = clock.GetLocalToday();
            expiryIds = (await CertificateExpiry.LatestAsync(visible, db, cancellationToken)).Where(x => CertificateExpiry.Matches(expiry, x.End, today))
                .Select(x => x.Id).ToList();
        }
        return await visible.AsNoTracking()
            .WhereIf(expiryIds is not null, c => expiryIds!.Contains(c.Id))
            .WhereIf(!string.IsNullOrEmpty(search), c => c.Number.Contains(search!) || c.Issuer.Contains(search!))
            .WhereIf(query.EquipmentId.HasValue, c => c.EquipmentId == query.EquipmentId)
            .WhereIf(query.Kind.HasValue, c => c.Kind == query.Kind)
            .WhereIf(query.LifecycleStatus.HasValue, c => c.LifecycleStatus == query.LifecycleStatus)
            .WhereIf(query.VerificationStatus.HasValue, c => c.VerificationStatus == query.VerificationStatus)
            .ToPageAsync(query.Page, Sort, EquipmentCertificateMappings.Projection, cancellationToken);
    }

    public async Task<Result<EquipmentCertificateDetailDto>> Handle(GetEquipmentCertificateQuery query, CancellationToken cancellationToken)
    {
        var certificate = await (await access.VisibleCertificatesAsync(CertificatePermissions.Read, cancellationToken)).AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == query.Id, cancellationToken);
        if (certificate is null) return CommonErrors.NotFound(nameof(EquipmentCertificate));
        return await CertificateDetail.LoadAsync(db, certificate, cancellationToken);
    }
}

internal static class CertificateDetail
{
    public static async Task<EquipmentCertificateDetailDto> LoadAsync(IAssetDbContext db, EquipmentCertificate certificate, CancellationToken cancellationToken)
    {
        var scopes = await db.EquipmentCertificateScopes.AsNoTracking().Where(s => s.EquipmentCertificateId == certificate.Id)
            .OrderBy(s => s.CreatedAt).Select(EquipmentCertificateScopeMappings.Projection).ToListAsync(cancellationToken);
        var documents = await db.EquipmentCertificateDocuments.AsNoTracking().Where(d => d.EquipmentCertificateId == certificate.Id)
            .OrderBy(d => d.CreatedAt).Select(EquipmentCertificateDocumentMappings.Projection).ToListAsync(cancellationToken);
        return new EquipmentCertificateDetailDto(certificate.ToDto(), scopes, documents);
    }
}

internal sealed class CertificateCommandHandlers(
    IAssetDbContext db,
    ICurrentUser currentUser,
    AssetAccess access,
    IDocumentsModuleApi documents,
    IWorkflowModuleApi workflow,
    TimeProvider clock) :
    ICommandHandler<CreateEquipmentCertificateCommand, EquipmentCertificateDto>,
    ICommandHandler<UpdateEquipmentCertificateCommand, EquipmentCertificateDto>,
    ICommandHandler<AddCertificateScopeCommand, EquipmentCertificateScopeDto>,
    ICommandHandler<UpdateCertificateScopeCommand, EquipmentCertificateScopeDto>,
    ICommandHandler<AddCertificateDocumentCommand, EquipmentCertificateDocumentDto>,
    ICommandHandler<VerifyEquipmentCertificateCommand, EquipmentCertificateDto>,
    ICommandHandler<SubmitEquipmentCertificateCommand, WorkflowInstanceDto>,
    ICommandHandler<RevokeEquipmentCertificateCommand, EquipmentCertificateDto>,
    ICommandHandler<CancelEquipmentCertificateCommand, EquipmentCertificateDto>
{
    public async Task<Result<EquipmentCertificateDto>> Handle(CreateEquipmentCertificateCommand command, CancellationToken cancellationToken)
    {
        var equipment = await access.FindAsync(CertificatePermissions.Create, command.EquipmentId, cancellationToken);
        if (equipment is null) return CommonErrors.NotFound(nameof(Equipment));
        if (equipment.IsDisposed) return AssetErrors.EquipmentDisposed;
        var previous = await CheckPreviousAsync(command.PreviousCertificateId, equipment.Id, command.Content.Kind, null, cancellationToken);
        if (previous.IsFailure) return previous.Error;

        var certificate = EquipmentCertificate.Create(currentUser.CompanyId, equipment.Id, command.PreviousCertificateId, command.Content);
        db.EquipmentCertificates.Add(certificate);
        await db.SaveChangesAsync(cancellationToken);
        return certificate.ToDto();
    }

    public async Task<Result<EquipmentCertificateDto>> Handle(UpdateEquipmentCertificateCommand command, CancellationToken cancellationToken)
    {
        var loaded = await LoadAsync(CertificatePermissions.Update, command.Id, command.RowVersion, cancellationToken);
        if (loaded.IsFailure) return loaded.Error;
        var certificate = loaded.Value;
        var previous = await CheckPreviousAsync(command.PreviousCertificateId, certificate.EquipmentId, command.Content.Kind, certificate.Id, cancellationToken);
        if (previous.IsFailure) return previous.Error;

        certificate.Update(command.PreviousCertificateId, command.Content);
        db.LockForUpdate(certificate);
        await db.SaveChangesAsync(cancellationToken);
        return certificate.ToDto();
    }

    public async Task<Result<EquipmentCertificateScopeDto>> Handle(AddCertificateScopeCommand command, CancellationToken cancellationToken)
    {
        var certificate = await access.FindCertificateAsync(CertificatePermissions.Update, command.CertificateId, cancellationToken);
        if (certificate is null) return CommonErrors.NotFound(nameof(EquipmentCertificate));
        certificate.EnsureDraftAndResetVerification();

        var scope = EquipmentCertificateScope.Create(currentUser.CompanyId, certificate.Id, command.Parameter, command.Range, command.Unit, command.Assessment);
        db.EquipmentCertificateScopes.Add(scope);
        db.LockForUpdate(certificate); // đổi phiên bản giấy: quy trình đã trình trên bản cũ không còn khớp (BR-WF-01)
        await db.SaveChangesAsync(cancellationToken);
        return scope.ToDto();
    }

    public async Task<Result<EquipmentCertificateScopeDto>> Handle(UpdateCertificateScopeCommand command, CancellationToken cancellationToken)
    {
        var certificate = await access.FindCertificateAsync(CertificatePermissions.Update, command.CertificateId, cancellationToken);
        if (certificate is null) return CommonErrors.NotFound(nameof(EquipmentCertificate));
        var scope = await db.EquipmentCertificateScopes.FirstOrDefaultAsync(s => s.Id == command.ScopeId && s.EquipmentCertificateId == certificate.Id,
            cancellationToken);
        if (scope is null) return CommonErrors.NotFound(nameof(EquipmentCertificateScope));
        var version = db.CheckAndTrackVersion(scope, command.RowVersion);
        if (version.IsFailure) return version.Error;
        certificate.EnsureDraftAndResetVerification();

        scope.Update(command.Parameter, command.Range, command.Unit, command.Assessment);
        db.LockForUpdate(certificate);
        await db.SaveChangesAsync(cancellationToken);
        return scope.ToDto();
    }

    public async Task<Result<EquipmentCertificateDocumentDto>> Handle(AddCertificateDocumentCommand command, CancellationToken cancellationToken)
    {
        var certificate = await access.FindCertificateAsync(CertificatePermissions.Update, command.CertificateId, cancellationToken);
        if (certificate is null) return CommonErrors.NotFound(nameof(EquipmentCertificate));
        certificate.EnsureDraftAndResetVerification();
        if (!await documents.DocumentVersionExistsAsync(command.DocumentVersionId, cancellationToken))
            return CommonErrors.ReferenceNotFound("Document_Version", "documentVersionId");
        if (await db.EquipmentCertificateDocuments.AnyAsync(d => d.EquipmentCertificateId == certificate.Id
                                                                 && d.DocumentVersionId == command.DocumentVersionId, cancellationToken))
            return AssetErrors.CertificateDocumentDuplicate;

        var document = EquipmentCertificateDocument.Create(currentUser.CompanyId, certificate.Id, command.DocumentVersionId);
        db.EquipmentCertificateDocuments.Add(document);
        db.LockForUpdate(certificate);
        await db.SaveChangesAsync(cancellationToken);
        return document.ToDto();
    }

    public async Task<Result<EquipmentCertificateDto>> Handle(VerifyEquipmentCertificateCommand command, CancellationToken cancellationToken)
    {
        var loaded = await LoadAsync(CertificatePermissions.Verify, command.Id, command.RowVersion, cancellationToken);
        if (loaded.IsFailure) return loaded.Error;
        var certificate = loaded.Value;

        var scopes = await db.EquipmentCertificateScopes.CountAsync(s => s.EquipmentCertificateId == certificate.Id, cancellationToken);
        var files = await db.EquipmentCertificateDocuments.CountAsync(d => d.EquipmentCertificateId == certificate.Id, cancellationToken);
        certificate.Verify(currentUser.UserId, command.VerificationStatus, command.AcceptanceResult, scopes, files);
        db.LockForUpdate(certificate);
        db.RecordAccess(CertificateWorkflowResource.Type, certificate.Id, "Verify",
            new { verification = command.VerificationStatus, acceptance = command.AcceptanceResult, note = command.Note });
        // C11: từ chối/không chấp nhận → mở hồ sơ xử lý (yêu cầu Recertification) cùng giao dịch, báo EQM qua Outbox.
        if (certificate.IsRejectedOrNotAccepted
            && await Assets.RecertificationCase.OpenAsync(db, currentUser.CompanyId, certificate, cancellationToken) is { } opened)
            db.RecordAccess(CertificateWorkflowResource.Type, certificate.Id, "Recertification_Opened", new { maintenanceRequestId = opened.Id });
        await db.SaveChangesAsync(cancellationToken);
        return certificate.ToDto();
    }

    public async Task<Result<EquipmentCertificateDto>> Handle(CancelEquipmentCertificateCommand command, CancellationToken cancellationToken)
    {
        var loaded = await LoadAsync(CertificatePermissions.Update, command.Id, command.RowVersion, cancellationToken);
        if (loaded.IsFailure) return loaded.Error;
        loaded.Value.Cancel(); // B8
        db.RecordAccess(CertificateWorkflowResource.Type, loaded.Value.Id, "Cancel", new { reason = command.Reason?.Trim() });
        await db.SaveChangesAsync(cancellationToken);
        return loaded.Value.ToDto();
    }

    public async Task<Result<WorkflowInstanceDto>> Handle(SubmitEquipmentCertificateCommand command, CancellationToken cancellationToken)
    {
        if (await access.FindCertificateAsync(CertificatePermissions.Submit, command.Id, cancellationToken) is null)
            return CommonErrors.NotFound(nameof(EquipmentCertificate));
        return await workflow.SubmitAsync(CertificateWorkflowResource.Type, command.Id, cancellationToken);
    }

    public async Task<Result<EquipmentCertificateDto>> Handle(RevokeEquipmentCertificateCommand command, CancellationToken cancellationToken)
    {
        var loaded = await LoadAsync(CertificatePermissions.Revoke, command.Id, command.RowVersion, cancellationToken);
        if (loaded.IsFailure) return loaded.Error;

        loaded.Value.Revoke();
        db.RecordAccess(CertificateWorkflowResource.Type, loaded.Value.Id, "Revoke", new { reason = command.Reason.Trim() });
        // C10: báo người đã đặt lịch chưa kết thúc (Outbox, cùng giao dịch).
        loaded.Value.RaiseBookingHoldersAlert(await Assets.BookingHolders.OpenAsync(db, loaded.Value.EquipmentId, clock.GetUtcNow(), cancellationToken),
            command.Reason.Trim());
        await db.SaveChangesAsync(cancellationToken);
        return loaded.Value.ToDto();
    }

    private async Task<Result<EquipmentCertificate>> LoadAsync(string permission, Guid id, byte[] rowVersion, CancellationToken cancellationToken)
    {
        var certificate = await access.FindCertificateAsync(permission, id, cancellationToken);
        if (certificate is null) return CommonErrors.NotFound(nameof(EquipmentCertificate));
        var version = db.CheckAndTrackVersion(certificate, rowVersion);
        if (version.IsFailure) return version.Error;
        return certificate;
    }

    /// <summary>FR-EQC-007: kỳ trước cùng thiết bị, cùng loại, không phải chính nó.</summary>
    private async Task<Result> CheckPreviousAsync(Guid? previousId, Guid equipmentId, EquipmentCertificateKind kind, Guid? selfId,
        CancellationToken cancellationToken)
    {
        if (previousId is null) return Result.Success();
        var previous = await db.EquipmentCertificates.AsNoTracking().FirstOrDefaultAsync(c => c.Id == previousId, cancellationToken);
        if (previous is null) return CommonErrors.ReferenceNotFound(nameof(EquipmentCertificate), "previousCertificateId");
        return previous.Id == selfId || previous.EquipmentId != equipmentId || previous.Kind != kind
            ? AssetErrors.PreviousCertificateMismatch
            : Result.Success();
    }
}
