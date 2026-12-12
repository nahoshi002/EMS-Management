using Ems.BuildingBlocks.Application.Errors;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Paging;
using Ems.BuildingBlocks.Application.Persistence;
using Ems.BuildingBlocks.Application.Security;
using Ems.BuildingBlocks.Application.Settings;
using Ems.BuildingBlocks.Application.Validation;
using Ems.Modules.Documents.Contracts;
using Ems.Modules.Documents.Domain;
using Ems.Modules.Platform.Contracts;
using Ems.SharedKernel.Domain;
using Ems.SharedKernel.Results;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace Ems.Modules.Documents.Application.Documents;

// API-DOC-01..04 · FR-DOC-001 (mã duy nhất trong công ty theo sổ 06), FR-DOC-002 (soạn, duyệt, ký, phát hành), FR-DOC-007 (tìm kiếm).
// Chưa cài: API-DOC-05 Submit (SYS workflow, NV-02), API-DOC-06 Report.

[RequirePermission(DocumentPermissions.Read)]
public sealed record ListDocumentsQuery(PageRequest Page, string? Search, DocumentStatus? Status, string? Type, string? Classification)
    : IQuery<PagedResult<DocumentDto>>;

internal sealed class ListDocumentsHandler(DocumentAccess access) : IQueryHandler<ListDocumentsQuery, PagedResult<DocumentDto>>
{
    /// <summary>Dùng chung với bộ xuất (lọc theo cột, ADR-0011).</summary>
    internal static readonly SortMap<Document> Sort = new SortMap<Document>()
        .Add("code", d => d.Code).Add("name", d => d.Name).Add("type", d => d.Type).Add("status", d => d.Status)
        .Add("createdAt", d => d.CreatedAt).Add("updatedAt", d => d.UpdatedAt)
        .Default("code");

    public async Task<Result<PagedResult<DocumentDto>>> Handle(ListDocumentsQuery query, CancellationToken cancellationToken)
    {
        var search = query.Search?.Trim();
        // FR-DOC-007: chỉ tìm trong phạm vi quyền – kết quả không lộ tên tài liệu ngoài quyền.
        return await (await access.VisibleAsync(DocumentPermissions.Read, cancellationToken)).AsNoTracking()
            .WhereIf(!string.IsNullOrEmpty(search), d => d.Code.Contains(search!) || d.Name.Contains(search!))
            .WhereIf(query.Status.HasValue, d => d.Status == query.Status)
            .WhereIf(!string.IsNullOrWhiteSpace(query.Type), d => d.Type == query.Type)
            .WhereIf(!string.IsNullOrWhiteSpace(query.Classification), d => d.Classification == query.Classification)
            .ToPageAsync(query.Page, Sort, DocumentMappings.Projection, cancellationToken);
    }
}

[RequirePermission(DocumentPermissions.Read)]
public sealed record GetDocumentQuery(Guid Id) : IQuery<DocumentDto>;

internal sealed class GetDocumentHandler(DocumentAccess access) : IQueryHandler<GetDocumentQuery, DocumentDto>
{
    public async Task<Result<DocumentDto>> Handle(GetDocumentQuery query, CancellationToken cancellationToken)
    {
        var document = await (await access.VisibleAsync(DocumentPermissions.Read, cancellationToken)).AsNoTracking()
            .Where(d => d.Id == query.Id).Select(DocumentMappings.Projection).FirstOrDefaultAsync(cancellationToken);
        if (document is not null) return document;
        await access.NoteOutOfScopeAsync(query.Id, cancellationToken); // LN-C17
        return CommonErrors.NotFound(nameof(Document));
    }
}

[RequirePermission(DocumentPermissions.Create)]
public sealed record CreateDocumentCommand(string Code, string Name, string Type, string Classification) : ICommand<DocumentDto>;

[RequirePermission(DocumentPermissions.Update)]
public sealed record UpdateDocumentCommand(Guid Id, byte[] RowVersion, string Code, string Name, string Type, string Classification)
    : ICommand<DocumentDto>;

internal sealed class CreateDocumentValidator : AbstractValidator<CreateDocumentCommand>
{
    public CreateDocumentValidator()
    {
        RuleFor(x => x.Code).RequiredText(80);
        RuleFor(x => x.Name).RequiredText(300);
        RuleFor(x => x.Type).RequiredText(50);
        RuleFor(x => x.Classification).RequiredText(30);
    }
}

internal sealed class UpdateDocumentValidator : AbstractValidator<UpdateDocumentCommand>
{
    public UpdateDocumentValidator()
    {
        RuleFor(x => x.Code).RequiredText(80);
        RuleFor(x => x.Name).RequiredText(300);
        RuleFor(x => x.Type).RequiredText(50);
        RuleFor(x => x.Classification).RequiredText(30);
    }
}

// Chuyển trạng thái (AC08, BR-WF-02): mỗi bước một mã quyền. Duyệt (Draft → Reviewed) chỉ qua SYS Workflow:
// SubmitDocumentCommand trình quy trình, quy trình Approved → Worker áp kết quả (DocumentWorkflowOutcome).

/// <summary>API-DOC-05: trình bản nháp vào quy trình duyệt dùng chung (AC08 "Kiểm tra và trình duyệt").</summary>
[RequirePermission(DocumentPermissions.Submit)]
public sealed record SubmitDocumentCommand(Guid Id) : ICommand<WorkflowInstanceDto>;

internal sealed class SubmitDocumentHandler(IDocumentsDbContext db, DocumentAccess access, IWorkflowModuleApi workflow, DocumentIssuing issuing)
    : ICommandHandler<SubmitDocumentCommand, WorkflowInstanceDto>
{
    public async Task<Result<WorkflowInstanceDto>> Handle(SubmitDocumentCommand command, CancellationToken cancellationToken)
    {
        var document = await access.FindAsync(DocumentPermissions.Submit, command.Id, cancellationToken);
        if (document is null) return CommonErrors.NotFound(nameof(Document));
        // Kiểm tra trạng thái nháp, có tệp và chụp phiên bản hồ sơ do DocumentWorkflowResource cung cấp cho SYS.
        // TN-12: chế độ duyệt của loại văn bản (Luôn duyệt / Không duyệt) ghi đè cấu hình chung của loại hồ sơ Văn bản.
        var submitted = await workflow.SubmitAsync(DocumentWorkflowResource.Type, command.Id, await issuing.ApprovalOverrideAsync(command.Id, cancellationToken),
            cancellationToken);
        if (submitted.IsFailure) return submitted.Error;
        // Tắt trình duyệt (ADR-0010): quy trình đã duyệt ngay → văn bản Đã duyệt trong cùng thao tác (bộ áp kết quả qua Outbox bỏ qua vì không còn Nháp).
        if (submitted.Value.Status == "Approved" && document.IsDraft)
        {
            document.Review(hasVersion: true);
            await db.SaveChangesAsync(cancellationToken);
        }
        return submitted.Value;
    }
}

[RequirePermission(DocumentPermissions.Sign)]
public sealed record SignDocumentCommand(Guid Id, byte[] RowVersion) : ICommand<DocumentDto>;

[RequirePermission(DocumentPermissions.Publish)]
public sealed record PublishDocumentCommand(Guid Id, byte[] RowVersion) : ICommand<DocumentDto>;

[RequirePermission(DocumentPermissions.Archive)]
public sealed record SupersedeDocumentCommand(Guid Id, byte[] RowVersion) : ICommand<DocumentDto>;

[RequirePermission(DocumentPermissions.Archive)]
public sealed record ArchiveDocumentCommand(Guid Id, byte[] RowVersion) : ICommand<DocumentDto>;

internal sealed class DocumentCommandHandlers(IDocumentsDbContext db, ICurrentUser currentUser, DocumentAccess access, ISettingsReloader settings,
    DocumentIssuing issuing) :
    ICommandHandler<CreateDocumentCommand, DocumentDto>,
    ICommandHandler<UpdateDocumentCommand, DocumentDto>,
    ICommandHandler<SignDocumentCommand, DocumentDto>,
    ICommandHandler<PublishDocumentCommand, DocumentDto>,
    ICommandHandler<SupersedeDocumentCommand, DocumentDto>,
    ICommandHandler<ArchiveDocumentCommand, DocumentDto>
{
    public async Task<Result<DocumentDto>> Handle(CreateDocumentCommand command, CancellationToken cancellationToken)
    {
        var code = command.Code.Trim();
        if (await db.Documents.AnyAsync(d => d.Code == code, cancellationToken)) return CommonErrors.DuplicateCode(nameof(Document), code);

        var document = Document.Create(currentUser.CompanyId, code, command.Name, command.Type, command.Classification);
        db.Documents.Add(document);
        await db.SaveChangesAsync(cancellationToken);
        return document.ToDto();
    }

    public async Task<Result<DocumentDto>> Handle(UpdateDocumentCommand command, CancellationToken cancellationToken)
    {
        var document = await access.FindAsync(DocumentPermissions.Update, command.Id, cancellationToken);
        if (document is null) return CommonErrors.NotFound(nameof(Document));

        var version = db.CheckAndTrackVersion(document, command.RowVersion);
        if (version.IsFailure) return version.Error;

        var code = command.Code.Trim();
        if (await db.Documents.AnyAsync(d => d.Code == code && d.Id != command.Id, cancellationToken))
            return CommonErrors.DuplicateCode(nameof(Document), code);

        document.UpdateMetadata(code, command.Name, command.Type, command.Classification);
        await db.SaveChangesAsync(cancellationToken);
        return document.ToDto();
    }

    public Task<Result<DocumentDto>> Handle(SignDocumentCommand command, CancellationToken cancellationToken) =>
        SigningMode == "Off"
            ? Task.FromResult<Result<DocumentDto>>(DocumentErrors.SigningDisabled)
            : TransitionAsync(DocumentPermissions.Sign, command.Id, command.RowVersion, d => d.Sign(), cancellationToken);

    /// <summary>Chế độ trình ký văn bản (Cấu hình hệ thống, ADR-0010): Optional / Required / Off.</summary>
    private string SigningMode => WorkflowSettingKeys.SigningMode(settings.Current(WorkflowSettingKeys.DocumentSigningMode));

    public async Task<Result<DocumentDto>> Handle(PublishDocumentCommand command, CancellationToken cancellationToken)
    {
        // Chốt 2026-11-14: văn bản đi của loại nhập tay phải có số trước khi phát hành; TN-12: loại tự động được cấp số ngay lúc này.
        var document = await access.FindAsync(DocumentPermissions.Publish, command.Id, cancellationToken);
        if (document is null) return CommonErrors.NotFound(nameof(Document));
        var version = db.CheckAndTrackVersion(document, command.RowVersion);
        if (version.IsFailure) return version.Error;
        var requireSigned = SigningMode == "Required";
        var published = await issuing.PublishAsync(document, d =>
        {
            Guard.Against(requireSigned && d.Status != DocumentStatus.Signed, DocumentErrors.SignatureRequired);
            d.Publish();
        }, cancellationToken);
        return published.IsSuccess ? document.ToDto() : published.Error;
    }

    public Task<Result<DocumentDto>> Handle(SupersedeDocumentCommand command, CancellationToken cancellationToken) =>
        TransitionAsync(DocumentPermissions.Archive, command.Id, command.RowVersion, d => d.Supersede(), cancellationToken);

    public Task<Result<DocumentDto>> Handle(ArchiveDocumentCommand command, CancellationToken cancellationToken) =>
        TransitionAsync(DocumentPermissions.Archive, command.Id, command.RowVersion, d => d.Archive(), cancellationToken);

    private async Task<Result<DocumentDto>> TransitionAsync(string permission, Guid id, byte[] rowVersion, Action<Document> transition,
        CancellationToken cancellationToken)
    {
        var document = await access.FindAsync(permission, id, cancellationToken);
        if (document is null) return CommonErrors.NotFound(nameof(Document));

        var version = db.CheckAndTrackVersion(document, rowVersion);
        if (version.IsFailure) return version.Error;

        transition(document);
        await db.SaveChangesAsync(cancellationToken);
        return document.ToDto();
    }
}

/// <summary>
/// Phát hành một bước từ Nháp khi TẮT trình duyệt và trình ký văn bản không bắt buộc (chốt 2026-11-28, ADR-0010): SYS ghi quy trình tự duyệt
/// (Auto_Approve), văn bản Nháp → Đã duyệt → Đã phát hành trong một thao tác. Cần cả quyền Trình và Phát hành.
/// </summary>
[RequirePermission(DocumentPermissions.Publish)]
public sealed record PublishDirectDocumentCommand(Guid Id, byte[] RowVersion) : ICommand<DocumentDto>;

internal sealed class PublishDirectDocumentHandler(IDocumentsDbContext db, DocumentAccess access, IWorkflowModuleApi workflow,
    IPermissionService permissions, ISettingsReloader settings, DocumentIssuing issuing) : ICommandHandler<PublishDirectDocumentCommand, DocumentDto>
{
    public async Task<Result<DocumentDto>> Handle(PublishDirectDocumentCommand command, CancellationToken cancellationToken)
    {
        if (!await permissions.HasPermissionAsync(DocumentPermissions.Submit, cancellationToken)) return CommonErrors.Forbidden;
        var document = await access.FindAsync(DocumentPermissions.Submit, command.Id, cancellationToken);
        if (document is null) return CommonErrors.NotFound(nameof(Document));
        var version = db.CheckAndTrackVersion(document, command.RowVersion);
        if (version.IsFailure) return version.Error;
        if (!document.IsDraft) return DocumentErrors.NotEditable;

        // TN-12: cần duyệt hay không tính cả chế độ duyệt của loại văn bản.
        if (await issuing.ApprovalRequiredAsync(document.Id, cancellationToken)) return DocumentErrors.ApprovalRequired;
        if (WorkflowSettingKeys.SigningMode(settings.Current(WorkflowSettingKeys.DocumentSigningMode)) == "Required") return DocumentErrors.SignatureRequired;
        // Chốt 2026-11-14: văn bản đi (loại nhập tay) phải có số trước khi phát hành – kiểm TRƯỚC khi ghi quy trình tự duyệt.
        var (detail, type) = await issuing.LoadAsync(command.Id, cancellationToken);
        if (DocumentIssuing.CheckNumber(detail, type) is { } missing) return missing;

        var submitted = await workflow.SubmitAsync(DocumentWorkflowResource.Type, command.Id, false, cancellationToken);
        if (submitted.IsFailure) return submitted.Error;
        var published = await issuing.PublishAsync(document, d =>
        {
            d.Review(hasVersion: true);
            d.Publish();
        }, cancellationToken);
        return published.IsSuccess ? document.ToDto() : published.Error;
    }
}
