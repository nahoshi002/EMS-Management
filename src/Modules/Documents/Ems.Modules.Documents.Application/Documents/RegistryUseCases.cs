using Ems.BuildingBlocks.Application.Errors;
using Ems.BuildingBlocks.Application.Files;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Paging;
using Ems.BuildingBlocks.Application.Persistence;
using Ems.BuildingBlocks.Application.Security;
using Ems.BuildingBlocks.Application.Validation;
using Ems.Modules.Communication.Contracts;
using Ems.Modules.Documents.Contracts;
using Ems.Modules.Documents.Domain;
using Ems.SharedKernel.Results;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Ems.Modules.Documents.Application.Documents;

// Hoàn thiện DOC (chốt 2026-11-14): sổ văn bản theo đơn vị quản lý + loại (FR-DOC-001), tạo kèm tệp một bước, tìm kiếm + hạn lưu (FR-DOC-007),
// giao xử lý (FR-DOC-003), yêu cầu xác nhận đã đọc theo phiên bản (FR-DOC-008). Văn bản cũ/văn bản chứng từ do phân hệ khác tạo không có thông tin đến/đi
// ("chưa phân loại") – vẫn hiện và phân loại được sau.

// ---------- Danh mục loại ----------

[RequirePermission(DocumentPermissions.Read)]
public sealed record ListDocumentTypesQuery(bool IncludeInactive) : IQuery<IReadOnlyList<DocumentTypeDto>>;

[RequirePermission(DocumentPermissions.TypeManage)]
public sealed record SaveDocumentTypeCommand(Guid? Id, byte[]? RowVersion, string Code, string Name, string Symbol, int? RetentionYears,
    string? NumberMode = null, string? NumberPattern = null, string? ApprovalMode = null, string? IssuerMode = null, Guid? IssuerDepartmentId = null)
    : ICommand<DocumentTypeDto>;

[RequirePermission(DocumentPermissions.TypeManage)]
public sealed record SetDocumentTypeActiveCommand(Guid Id, byte[] RowVersion, bool Active) : ICommand<DocumentTypeDto>;

internal sealed class SaveDocumentTypeValidator : AbstractValidator<SaveDocumentTypeCommand>
{
    public SaveDocumentTypeValidator()
    {
        RuleFor(x => x.Code).RequiredText(30);
        RuleFor(x => x.Name).RequiredText(200);
        RuleFor(x => x.Symbol).RequiredText(20);
        RuleFor(x => x.NumberMode).IsEnumName(typeof(DocumentTypeNumberMode), caseSensitive: true).When(x => x.NumberMode is not null);
        RuleFor(x => x.ApprovalMode).IsEnumName(typeof(DocumentTypeApprovalMode), caseSensitive: true).When(x => x.ApprovalMode is not null);
        RuleFor(x => x.NumberPattern).MaximumLength(100);
        RuleFor(x => x.IssuerMode).IsEnumName(typeof(DocumentTypeIssuerMode), caseSensitive: true).When(x => x.IssuerMode is not null);
    }
}

internal sealed class DocumentTypeHandlers(IDocumentsDbContext db, ICurrentUser currentUser, DocumentPeople people) :
    IQueryHandler<ListDocumentTypesQuery, IReadOnlyList<DocumentTypeDto>>, ICommandHandler<SaveDocumentTypeCommand, DocumentTypeDto>,
    ICommandHandler<SetDocumentTypeActiveCommand, DocumentTypeDto>
{
    public async Task<Result<IReadOnlyList<DocumentTypeDto>>> Handle(ListDocumentTypesQuery query, CancellationToken cancellationToken) =>
        await db.DocumentTypes.AsNoTracking().WhereIf(!query.IncludeInactive, t => t.Status == DocumentTypeStatus.Active).OrderBy(t => t.Name)
            .Select(DocumentTypeMappings.Projection).ToListAsync(cancellationToken);

    public async Task<Result<DocumentTypeDto>> Handle(SaveDocumentTypeCommand command, CancellationToken cancellationToken)
    {
        var code = command.Code.Trim();
        if (await db.DocumentTypes.AnyAsync(t => t.Code == code && t.Id != command.Id, cancellationToken))
            return Error.Conflict("DOC_TYPE_EXISTS", "Mã loại văn bản đã tồn tại.");
        // TN-12: thiếu chế độ (client cũ) → giữ giá trị hiện có; loại mới mặc định nhập tay + theo cấu hình duyệt chung.
        DocumentType type;
        var numberMode = command.NumberMode is { } nm ? Enum.Parse<DocumentTypeNumberMode>(nm) : DocumentTypeNumberMode.Manual;
        var approvalMode = command.ApprovalMode is { } am ? Enum.Parse<DocumentTypeApprovalMode>(am) : DocumentTypeApprovalMode.Inherit;
        var issuerMode = command.IssuerMode is { } im ? Enum.Parse<DocumentTypeIssuerMode>(im) : DocumentTypeIssuerMode.Company;
        var issuerDepartment = command.IssuerDepartmentId;
        if (command.Id is { } id)
        {
            type = (await db.DocumentTypes.FirstOrDefaultAsync(t => t.Id == id, cancellationToken))!;
            if (type is null) return CommonErrors.NotFound(nameof(DocumentType));
            var version = db.CheckAndTrackVersion(type, command.RowVersion ?? []);
            if (version.IsFailure) return version.Error;
            if (command.NumberMode is null) numberMode = type.NumberMode;
            var pattern = command.NumberMode is null ? type.NumberPattern : command.NumberPattern;
            if (command.ApprovalMode is null) approvalMode = type.ApprovalMode;
            if (command.IssuerMode is null) (issuerMode, issuerDepartment) = (type.IssuerMode, type.IssuerDepartmentId);
            if (await CheckIssuerAsync(issuerMode, issuerDepartment, cancellationToken) is { } invalid) return invalid;
            command = command with { NumberPattern = pattern };
            type.Update(command.Name, command.Symbol, command.RetentionYears, numberMode, command.NumberPattern, approvalMode, issuerMode, issuerDepartment); // mã loại không đổi
        }
        else
        {
            if (await CheckIssuerAsync(issuerMode, issuerDepartment, cancellationToken) is { } invalid) return invalid;
            db.DocumentTypes.Add(type = DocumentType.Create(currentUser.CompanyId, code, command.Name, command.Symbol, command.RetentionYears, numberMode,
                command.NumberPattern, approvalMode, issuerMode, issuerDepartment));
        }
        await db.SaveChangesAsync(cancellationToken);
        return type.ToDto();
    }

    /// <summary>Phòng/khoa ban hành cố định phải là đơn vị đã duyệt (liên kết chéo ORG – kiểm ở ứng dụng).</summary>
    private async Task<Error?> CheckIssuerAsync(DocumentTypeIssuerMode mode, Guid? department, CancellationToken cancellationToken) =>
        mode == DocumentTypeIssuerMode.Department && department is { } d && d != Guid.Empty && !await people.DepartmentExistsAsync(d, cancellationToken)
            ? CommonErrors.ReferenceNotFound("Department", "issuerDepartmentId")
            : null;

    public async Task<Result<DocumentTypeDto>> Handle(SetDocumentTypeActiveCommand command, CancellationToken cancellationToken)
    {
        var type = await db.DocumentTypes.FirstOrDefaultAsync(t => t.Id == command.Id, cancellationToken);
        if (type is null) return CommonErrors.NotFound(nameof(DocumentType));
        var version = db.CheckAndTrackVersion(type, command.RowVersion);
        if (version.IsFailure) return version.Error;
        type.SetActive(command.Active);
        await db.SaveChangesAsync(cancellationToken);
        return type.ToDto();
    }
}

// ---------- Sổ văn bản ----------

/// <summary>Tìm kiếm trong phạm vi quyền (FR-DOC-007): mã, số, tên, trích yếu, nơi gửi/nhận; lọc đơn vị, loại, hướng, độ khẩn, trạng thái, khoảng ngày văn bản,
/// đến hạn lưu, chưa phân loại.</summary>
[RequirePermission(DocumentPermissions.Read)]
public sealed record ListRegistryQuery(PageRequest Page, string? Search, Guid? DepartmentId, Guid? DocumentTypeId, DocumentDetailDirection? Direction,
    DocumentDetailUrgency? Urgency, DocumentStatus? Status, DateOnly? From, DateOnly? To, bool RetentionDue, bool Unclassified,
    bool Unpublished = false, bool AssignmentsOverdue = false)
    : IQuery<PagedResult<RegistryEntryDto>>;

[RequirePermission(DocumentPermissions.Read)]
public sealed record GetRegistryCountsQuery : IQuery<RegistryCountsDto>;

[RequirePermission(DocumentPermissions.Read)]
public sealed record GetRegistryEntryQuery(Guid DocumentId) : IQuery<RegistryEntryDto>;

/// <summary>Tạo văn bản kèm tệp một bước. <paramref name="Code"/> trống → tự sinh VB-yyyyMMdd-NNN. <paramref name="Content"/> phải đọc lại được.</summary>
[RequirePermission(DocumentPermissions.Create)]
public sealed record CreateRegisteredDocumentCommand(string? Code, string Name, string Classification, SaveDocumentDetailRequest Detail, string FileName,
    Stream Content, DateOnly? EffectiveFrom, DateOnly? EffectiveTo) : ICommand<RegistryEntryDto>;

/// <summary>Ghi/sửa thông tin đến/đi của văn bản chưa phát hành (kể cả phân loại văn bản cũ).</summary>
[RequirePermission(DocumentPermissions.Update)]
public sealed record SaveDocumentDetailCommand(Guid DocumentId, SaveDocumentDetailRequest Detail) : ICommand<RegistryEntryDto>;

internal sealed class CreateRegisteredDocumentValidator : AbstractValidator<CreateRegisteredDocumentCommand>
{
    public CreateRegisteredDocumentValidator()
    {
        RuleFor(x => x.Name).RequiredText(255);
        RuleFor(x => x.Classification).RequiredText(100);
        RuleFor(x => x.Code).MaximumLength(50);
        RuleFor(x => x.FileName).Must(n => !string.IsNullOrWhiteSpace(Path.GetFileName(n))).WithMessage(_ => Texts.T("Chọn tệp văn bản."))
            .Must(n => Path.GetFileName(n ?? "").Length <= 300).WithMessage(_ => Texts.T("Tên tệp tối đa 300 ký tự."));
        RuleFor(x => x.Content).Must(s => s.CanSeek && s.CanRead).WithMessage(_ => Texts.T("Nội dung tệp không đọc được."));
        RuleFor(x => x.EffectiveTo).GreaterThan(x => x.EffectiveFrom).When(x => x.EffectiveFrom.HasValue && x.EffectiveTo.HasValue)
            .WithMessage(_ => Texts.T("Ngày hết hiệu lực phải sau ngày bắt đầu hiệu lực."));
        RuleFor(x => x.Detail).SetValidator(new DetailValidator());
    }
}

internal sealed class SaveDocumentDetailValidator : AbstractValidator<SaveDocumentDetailCommand>
{
    public SaveDocumentDetailValidator() => RuleFor(x => x.Detail).SetValidator(new DetailValidator());
}

internal sealed class DetailValidator : AbstractValidator<SaveDocumentDetailRequest>
{
    public DetailValidator()
    {
        RuleFor(x => x.DepartmentId).NotEqual(Guid.Empty).WithMessage(_ => Texts.T("Chọn đơn vị quản lý."));
        RuleFor(x => x.DocumentTypeId).NotEqual(Guid.Empty).WithMessage(_ => Texts.T("Chọn loại văn bản."));
        RuleFor(x => x.Direction).IsEnumName(typeof(DocumentDetailDirection), caseSensitive: true);
        RuleFor(x => x.Urgency).IsEnumName(typeof(DocumentDetailUrgency), caseSensitive: true);
        RuleFor(x => x.Number).MaximumLength(50);
        RuleFor(x => x.Counterparty).MaximumLength(255);
        RuleFor(x => x.Summary).MaximumLength(2000);
    }
}

internal sealed class RegistryHandlers(IDocumentsDbContext db, ICurrentUser currentUser, ISerialNumberLock serial, IPermissionService permissions, DocumentAccess access,
    DocumentPeople people, IFileStore files, IOptions<DocumentOptions> options) :
    IQueryHandler<ListRegistryQuery, PagedResult<RegistryEntryDto>>, IQueryHandler<GetRegistryCountsQuery, RegistryCountsDto>,
    IQueryHandler<GetRegistryEntryQuery, RegistryEntryDto>, ICommandHandler<CreateRegisteredDocumentCommand, RegistryEntryDto>,
    ICommandHandler<SaveDocumentDetailCommand, RegistryEntryDto>
{
    public async Task<Result<PagedResult<RegistryEntryDto>>> Handle(ListRegistryQuery query, CancellationToken cancellationToken)
    {
        var today = people.Today;
        var search = query.Search?.Trim();
        var rows = from d in await access.VisibleAsync(DocumentPermissions.Read, cancellationToken)
                   join x in db.DocumentDetails on d.Id equals x.DocumentId into details
                   from x in details.DefaultIfEmpty()
                   select new { d, x };
        rows = rows
            .WhereIf(!string.IsNullOrEmpty(search), r => r.d.Code.Contains(search!) || r.d.Name.Contains(search!)
                || (r.x != null && ((r.x.Number != null && r.x.Number.Contains(search!)) || (r.x.Summary != null && r.x.Summary.Contains(search!))
                                    || (r.x.Counterparty != null && r.x.Counterparty.Contains(search!)))))
            .WhereIf(query.DepartmentId is not null, r => r.x != null && r.x.DepartmentId == query.DepartmentId)
            .WhereIf(query.DocumentTypeId is not null, r => r.x != null && r.x.DocumentTypeId == query.DocumentTypeId)
            .WhereIf(query.Direction is not null, r => r.x != null && r.x.Direction == query.Direction)
            .WhereIf(query.Urgency is not null, r => r.x != null && r.x.Urgency == query.Urgency)
            .WhereIf(query.Status is not null, r => r.d.Status == query.Status)
            .WhereIf(query.From is not null, r => r.x != null && r.x.DocumentDate >= query.From)
            .WhereIf(query.To is not null, r => r.x != null && r.x.DocumentDate <= query.To)
            .WhereIf(query.RetentionDue, r => r.x != null && r.x.RetentionUntil != null && r.x.RetentionUntil <= today && r.d.Status != DocumentStatus.Archived)
            .WhereIf(query.Unclassified, r => r.x == null)
            // Thẻ trang chủ DOC.Documents_Unpublished / DOC.Assignments_Overdue (ui-gaps 2026-11-22).
            .WhereIf(query.Unpublished, r => r.d.Status == DocumentStatus.Reviewed || r.d.Status == DocumentStatus.Signed)
            .WhereIf(query.AssignmentsOverdue, r => db.DocumentAssignments.Any(a => a.DocumentId == r.d.Id && a.Status == DocumentAssignmentStatus.Open
                && a.DueDate != null && a.DueDate < today));
        // Lọc theo cột (2026-11-28): các cột của sổ văn bản.
        var columns = SortMaps.For(rows).Add("code", r => r.d.Code).Add("name", r => r.d.Name).Add("status", r => r.d.Status)
            .Add("number", r => r.x!.Number).Add("documentDate", r => r.x!.DocumentDate).Add("receivedDate", r => r.x!.ReceivedDate)
            .Add("direction", r => r.x!.Direction).Add("urgency", r => r.x!.Urgency).Add("counterparty", r => r.x!.Counterparty)
            .Add("summary", r => r.x!.Summary).Add("createdAt", r => r.d.CreatedAt);
        var filtered = rows.ApplyFilters(query.Page.Filters, columns);
        if (filtered.IsFailure) return filtered.Error;
        rows = filtered.Value;
        var total = await rows.CountAsync(cancellationToken);
        var page = await rows.OrderByDescending(r => r.x != null ? r.x.DocumentDate : null).ThenByDescending(r => r.d.CreatedAt)
            .Skip(query.Page.Skip).Take(query.Page.PageSize).Select(r => new { r.d, r.x }).AsNoTracking().ToListAsync(cancellationToken);
        var items = await EnrichAsync(page.Select(p => (p.d, p.x)).ToList(), cancellationToken);
        return new PagedResult<RegistryEntryDto>(items, query.Page.PageNumber, query.Page.PageSize, total) { Fields = columns.Describe() };
    }

    public async Task<Result<RegistryCountsDto>> Handle(GetRegistryCountsQuery query, CancellationToken cancellationToken)
    {
        var today = people.Today;
        var visible = (await access.VisibleAsync(DocumentPermissions.Read, cancellationToken)).Select(d => d.Id);
        var details = db.DocumentDetails.AsNoTracking().Where(x => visible.Contains(x.DocumentId));
        var byDepartment = await details.GroupBy(x => x.DepartmentId).Select(g => new { g.Key, Count = g.Count() }).ToListAsync(cancellationToken);
        var byType = await details.GroupBy(x => x.DocumentTypeId).Select(g => new { g.Key, Count = g.Count() }).ToListAsync(cancellationToken);
        var classified = details.Select(x => x.DocumentId);
        var unclassified = await visible.CountAsync(id => !classified.Contains(id), cancellationToken);
        var archived = db.Documents.Where(d => d.Status == DocumentStatus.Archived).Select(d => d.Id);
        var due = await details.CountAsync(x => x.RetentionUntil != null && x.RetentionUntil <= today && !archived.Contains(x.DocumentId), cancellationToken);
        var departments = await people.DepartmentNamesAsync(byDepartment.Select(x => x.Key).ToList(), cancellationToken);
        var typeIds = byType.Select(x => x.Key).ToList();
        var types = await db.DocumentTypes.AsNoTracking().Where(t => typeIds.Contains(t.Id)).ToDictionaryAsync(t => t.Id, t => t.Name, cancellationToken);
        return new RegistryCountsDto(
            byDepartment.Select(x => new RegistryCountDto(x.Key, departments.GetValueOrDefault(x.Key) ?? x.Key.ToString(), x.Count)).OrderBy(x => x.Name).ToList(),
            byType.Select(x => new RegistryCountDto(x.Key, types.GetValueOrDefault(x.Key) ?? x.Key.ToString(), x.Count)).OrderBy(x => x.Name).ToList(),
            unclassified, due);
    }

    public async Task<Result<RegistryEntryDto>> Handle(GetRegistryEntryQuery query, CancellationToken cancellationToken)
    {
        var document = await access.FindAsync(DocumentPermissions.Read, query.DocumentId, cancellationToken);
        if (document is null) return CommonErrors.NotFound(nameof(Document));
        var detail = await db.DocumentDetails.AsNoTracking().FirstOrDefaultAsync(x => x.DocumentId == document.Id, cancellationToken);
        return (await EnrichAsync([(document, detail)], cancellationToken))[0];
    }

    public async Task<Result<RegistryEntryDto>> Handle(CreateRegisteredDocumentCommand command, CancellationToken cancellationToken)
    {
        // Kiểm tra tệp và thông tin TRƯỚC khi ghi gì – tệp hỏng không để lại văn bản rỗng.
        var settings = options.Value;
        if (command.Content.Length == 0) return DocumentErrors.EmptyFile;
        if (command.Content.Length > settings.MaxFileSizeBytes) return DocumentErrors.FileTooLarge(settings.MaxFileSizeBytes);
        var mime = await FileTypeInspector.DetectAsync(command.FileName, command.Content, settings.EffectiveExtensions, cancellationToken);
        if (mime is null) return DocumentErrors.FileTypeNotAllowed(Path.GetExtension(command.FileName));
        var check = await CheckDetailAsync(null, command.Detail, DocumentPermissions.Create, cancellationToken);
        if (check.IsFailure) return check.Error;

        var autoCode = string.IsNullOrWhiteSpace(command.Code);
        if (!autoCode && await db.Documents.AnyAsync(d => d.Code == command.Code!.Trim(), cancellationToken)) return Error.Conflict("DOC_CODE_EXISTS", "Mã văn bản đã tồn tại.");

        command.Content.Position = 0;
        var stored = await files.PutAsync(currentUser.CompanyId, command.Content, cancellationToken); // ghi tệp trước transaction (quy tắc 8)
        // Mã tự sinh: các yêu cầu đồng thời từng lấy cùng số (phát hiện khi kiểm thử tải NFR-PERF-001) → "tìm số + lưu" chạy độc quyền theo công ty.
        async Task<RegistryEntryDto> InsertAsync()
        {
            var code = autoCode ? await NextCodeAsync(cancellationToken) : command.Code!.Trim();
            var document = Document.Create(currentUser.CompanyId, code, command.Name, check.Value.Code, command.Classification);
            db.Documents.Add(document); // Id gán khi Add – thêm trước khi tạo chi tiết/phiên bản
            var detail = DocumentDetail.Create(currentUser.CompanyId, document.Id);
            Apply(detail, check.Value, command.Detail);
            var version = DocumentVersion.Create(currentUser.CompanyId, document.Id, 1, stored.StorageKey, Path.GetFileName(command.FileName), mime,
                stored.SizeBytes, stored.Sha256, command.EffectiveFrom, command.EffectiveTo);
            db.DocumentDetails.Add(detail);
            db.DocumentVersions.Add(version);
            await db.SaveChangesAsync(cancellationToken);
            return (await EnrichAsync([(document, detail)], cancellationToken))[0];
        }
        return autoCode ? await serial.RunExclusiveAsync(db, $"DOC-CODE:{currentUser.CompanyId:N}", InsertAsync, cancellationToken) : await InsertAsync();
    }

    public async Task<Result<RegistryEntryDto>> Handle(SaveDocumentDetailCommand command, CancellationToken cancellationToken)
    {
        var document = await access.FindAsync(DocumentPermissions.Update, command.DocumentId, cancellationToken);
        if (document is null) return CommonErrors.NotFound(nameof(Document));
        if (document.IsReleased) return DocumentErrors.NotEditable;
        var check = await CheckDetailAsync(document.Id, command.Detail, DocumentPermissions.Update, cancellationToken);
        if (check.IsFailure) return check.Error;
        var detail = await db.DocumentDetails.FirstOrDefaultAsync(x => x.DocumentId == document.Id, cancellationToken);
        // Sau khi duyệt (chưa phát hành) vẫn ghi được số, ngày, nơi nhận… – văn bản đi thường lấy số lúc ban hành; loại và đơn vị thì khóa theo bản đã duyệt.
        // LN-C15: văn bản được thay thế cũng khóa theo bản đã duyệt.
        if (!document.IsDraft && (detail is null || detail.DocumentTypeId != command.Detail.DocumentTypeId || detail.DepartmentId != command.Detail.DepartmentId
                                  || detail.ReplacesDocumentId != command.Detail.ReplacesDocumentId))
            return DocumentErrors.NotEditable;
        if (detail is null) db.DocumentDetails.Add(detail = DocumentDetail.Create(currentUser.CompanyId, document.Id));
        Apply(detail, check.Value, command.Detail);
        if (document.IsDraft) document.UpdateMetadata(document.Code, document.Name, check.Value.Code, document.Classification); // Document_Type (sổ 06) = mã loại
        db.LockForUpdate(document);
        await db.SaveChangesAsync(cancellationToken);
        return (await EnrichAsync([(document, detail)], cancellationToken))[0];
    }

    private void Apply(DocumentDetail detail, DocumentType type, SaveDocumentDetailRequest r)
    {
        detail.Set(type, r.DepartmentId, Enum.Parse<DocumentDetailDirection>(r.Direction), r.Number, r.DocumentDate, r.ReceivedDate,
            Enum.Parse<DocumentDetailUrgency>(r.Urgency), r.Counterparty, r.Summary, people.Today);
        detail.SetReplaces(r.ReplacesDocumentId);
    }

    /// <summary>
    /// LN-C15: văn bản bị thay thế phải trong phạm vi xem của người gọi, đang Đã phát hành, khác văn bản này và chưa được văn bản khác (chưa phát hành)
    /// chọn thay thế – hai văn bản không cùng thay một bản cũ.
    /// </summary>
    private async Task<Error?> CheckReplacesAsync(Guid? documentId, Guid? replacesId, CancellationToken cancellationToken)
    {
        if (replacesId is not { } oldId) return null;
        if (oldId == documentId) return RegistryErrors.ReplacesSelf;
        var old = await access.FindAsync(DocumentPermissions.Read, oldId, cancellationToken);
        if (old is null) return CommonErrors.ReferenceNotFound(nameof(Document), "replacesDocumentId");
        if (old.Status != DocumentStatus.Published) return RegistryErrors.ReplacedNotPublished;
        var pending = db.Documents.Where(d => d.Status == DocumentStatus.Draft || d.Status == DocumentStatus.Reviewed || d.Status == DocumentStatus.Signed)
            .Select(d => d.Id);
        if (await db.DocumentDetails.AnyAsync(x => x.ReplacesDocumentId == oldId && x.DocumentId != documentId && pending.Contains(x.DocumentId),
                cancellationToken))
            return RegistryErrors.ReplacedAlreadyLinked;
        return null;
    }

    /// <summary>Loại đang dùng, đơn vị tồn tại và trong phạm vi người gọi, số không trùng trong sổ (loại × hướng) và năm.</summary>
    private async Task<Result<DocumentType>> CheckDetailAsync(Guid? documentId, SaveDocumentDetailRequest r, string permission, CancellationToken cancellationToken)
    {
        var type = await db.DocumentTypes.FirstOrDefaultAsync(t => t.Id == r.DocumentTypeId, cancellationToken);
        if (type is null) return CommonErrors.ReferenceNotFound(nameof(DocumentType), "documentTypeId");
        if (!type.IsActive) return RegistryErrors.TypeInactive;
        if (!await people.DepartmentExistsAsync(r.DepartmentId, cancellationToken)) return Error.Validation("departmentId", "Đơn vị không tồn tại hoặc chưa được duyệt.");
        if (!await CanUseDepartmentAsync(permission, r.DepartmentId, cancellationToken))
            return Error.Validation("departmentId", "Đơn vị quản lý phải thuộc phạm vi của bạn.");
        var number = string.IsNullOrWhiteSpace(r.Number) ? null : r.Number.Trim();
        if (number is not null && r.DocumentDate is { } date)
        {
            var direction = Enum.Parse<DocumentDetailDirection>(r.Direction);
            if (await db.DocumentDetails.AnyAsync(x => x.DocumentTypeId == type.Id && x.Direction == direction && x.BookYear == date.Year && x.Number == number
                                                       && x.DocumentId != documentId, cancellationToken))
                return RegistryErrors.NumberTaken;
        }
        if (await CheckReplacesAsync(documentId, r.ReplacesDocumentId, cancellationToken) is { } replaces) return replaces;
        return type;
    }

    /// <summary>Phạm vi toàn công ty: mọi đơn vị; phạm vi đơn vị: các đơn vị đó; còn lại: đơn vị chính của người gọi.</summary>
    private async Task<bool> CanUseDepartmentAsync(string permission, Guid departmentId, CancellationToken cancellationToken)
    {
        var scopes = await permissions.GetScopesAsync(permission, cancellationToken);
        if (scopes.HasCompany()) return true;
        if (scopes.Any(s => s.ScopeType == ScopeTypes.Department && s.ScopeId == departmentId)) return true;
        return (await people.MeAsync(cancellationToken)).Department == departmentId;
    }

    /// <summary>Mã tự sinh VB-yyyyMMdd-NNN: số kế tiếp sau số lớn nhất trong ngày (không dùng đếm – văn bản có mã tự đặt cùng tiền tố làm lệch số).</summary>
    private async Task<string> NextCodeAsync(CancellationToken cancellationToken)
    {
        var prefix = $"VB-{people.Today:yyyyMMdd}-";
        var codes = await db.Documents.AsNoTracking().Where(d => d.Code.StartsWith(prefix)).Select(d => d.Code).ToListAsync(cancellationToken);
        return $"{prefix}{SequenceNumbers.Next(codes, prefix):000}";
    }

    private async Task<IReadOnlyList<RegistryEntryDto>> EnrichAsync(IReadOnlyList<(Document Document, DocumentDetail? Detail)> rows, CancellationToken cancellationToken)
    {
        var ids = rows.Select(r => r.Document.Id).ToList();
        var typeIds = rows.Where(r => r.Detail != null).Select(r => r.Detail!.DocumentTypeId).Distinct().ToList();
        var types = await db.DocumentTypes.AsNoTracking().Where(t => typeIds.Contains(t.Id)).ToDictionaryAsync(t => t.Id, cancellationToken);
        var departments = await people.DepartmentNamesAsync(rows.Where(r => r.Detail != null).Select(r => r.Detail!.DepartmentId).Distinct().ToList(), cancellationToken);
        var latest = (await db.DocumentVersions.AsNoTracking().Where(v => ids.Contains(v.DocumentId)).Select(v => new { v.DocumentId, v.Id, v.VersionNumber, v.FileName })
            .ToListAsync(cancellationToken)).GroupBy(v => v.DocumentId).ToDictionary(g => g.Key, g => g.MaxBy(v => v.VersionNumber)!);
        var open = await db.DocumentAssignments.AsNoTracking().Where(a => ids.Contains(a.DocumentId) && a.Status == DocumentAssignmentStatus.Open)
            .GroupBy(a => a.DocumentId).Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.Count, cancellationToken);
        var today = people.Today;
        return rows.Select(r =>
        {
            var type = r.Detail is { } d ? types.GetValueOrDefault(d.DocumentTypeId) : null;
            var version = latest.GetValueOrDefault(r.Document.Id);
            return new RegistryEntryDto(r.Document.ToDto(), r.Detail?.ToDto(), type?.Name, type?.Symbol,
                r.Detail is { } x ? departments.GetValueOrDefault(x.DepartmentId) : null, version?.Id, version?.FileName, open.GetValueOrDefault(r.Document.Id),
                r.Detail?.RetentionUntil is { } until && until <= today && r.Document.Status != DocumentStatus.Archived);
        }).ToList();
    }
}

// ---------- Giao xử lý (FR-DOC-003) ----------

[RequirePermission(DocumentPermissions.Read)]
public sealed record ListAssignmentsQuery(Guid DocumentId) : IQuery<IReadOnlyList<AssignmentViewDto>>;

/// <summary>Việc của tôi: giao cho tôi hoặc đơn vị chính của tôi, còn đang xử lý (kèm việc vừa xong 30 ngày).</summary>
[AllowAuthenticated]
public sealed record ListMyAssignmentsQuery : IQuery<IReadOnlyList<AssignmentViewDto>>;

[RequirePermission(DocumentPermissions.AssignmentManage)]
public sealed record AssignDocumentCommand(Guid DocumentId, CreateDocumentAssignmentRequest Request) : ICommand<AssignmentViewDto>;

/// <summary>Người hoặc người thuộc đơn vị được giao báo kết quả (kiểm tra trong xử lý); người có quyền giao cũng ghi thay được.</summary>
[AllowAuthenticated]
public sealed record CompleteAssignmentCommand(Guid AssignmentId, string Result) : ICommand<AssignmentViewDto>;

[RequirePermission(DocumentPermissions.AssignmentManage)]
public sealed record CancelAssignmentCommand(Guid AssignmentId, string Reason) : ICommand<AssignmentViewDto>;

internal sealed class AssignmentHandlers(IDocumentsDbContext db, ICurrentUser currentUser, IPermissionService permissions, DocumentAccess access,
    DocumentPeople people, TimeProvider clock) :
    IQueryHandler<ListAssignmentsQuery, IReadOnlyList<AssignmentViewDto>>, IQueryHandler<ListMyAssignmentsQuery, IReadOnlyList<AssignmentViewDto>>,
    ICommandHandler<AssignDocumentCommand, AssignmentViewDto>, ICommandHandler<CompleteAssignmentCommand, AssignmentViewDto>,
    ICommandHandler<CancelAssignmentCommand, AssignmentViewDto>
{
    public async Task<Result<IReadOnlyList<AssignmentViewDto>>> Handle(ListAssignmentsQuery query, CancellationToken cancellationToken)
    {
        if (await access.FindAsync(DocumentPermissions.Read, query.DocumentId, cancellationToken) is null) return CommonErrors.NotFound(nameof(Document));
        var rows = await db.DocumentAssignments.AsNoTracking().Where(a => a.DocumentId == query.DocumentId).OrderByDescending(a => a.CreatedAt)
            .ToListAsync(cancellationToken);
        return Result.Success(await ViewAsync(rows, cancellationToken));
    }

    public async Task<Result<IReadOnlyList<AssignmentViewDto>>> Handle(ListMyAssignmentsQuery query, CancellationToken cancellationToken)
    {
        var (employee, department) = await people.MeAsync(cancellationToken);
        if (employee is null && department is null) return Result.Success<IReadOnlyList<AssignmentViewDto>>([]);
        var since = clock.GetUtcNow().AddDays(-30);
        var rows = await db.DocumentAssignments.AsNoTracking()
            .Where(a => (employee != null && a.EmployeeId == employee) || (department != null && a.DepartmentId == department))
            .Where(a => a.Status == DocumentAssignmentStatus.Open || (a.Status == DocumentAssignmentStatus.Done && a.CompletedAt >= since))
            // Trạng thái lưu dạng chữ ("Done" < "Open"): sắp tường minh để việc đang mở luôn lên đầu, không bị đẩy xuống trang cuối.
            .OrderBy(a => a.Status == DocumentAssignmentStatus.Open ? 0 : 1).ThenBy(a => a.DueDate).ThenByDescending(a => a.CreatedAt).ToListAsync(cancellationToken);
        return Result.Success(await ViewAsync(rows, cancellationToken));
    }

    public async Task<Result<AssignmentViewDto>> Handle(AssignDocumentCommand command, CancellationToken cancellationToken)
    {
        var document = await access.FindAsync(DocumentPermissions.Read, command.DocumentId, cancellationToken);
        if (document is null) return CommonErrors.NotFound(nameof(Document));
        var r = command.Request;
        if (r.EmployeeId is { } e && !await people.EmployeeExistsAsync(e, cancellationToken)) return CommonErrors.ReferenceNotFound("Employee", "employeeId");
        if (r.DepartmentId is { } d && !await people.DepartmentExistsAsync(d, cancellationToken)) return CommonErrors.ReferenceNotFound("Department", "departmentId");
        var assignment = DocumentAssignment.Create(currentUser.CompanyId, document.Id, r.EmployeeId, r.DepartmentId, r.Instruction ?? "", r.DueDate, people.Today);
        // B4: thông báo người được giao đi qua Outbox (sự kiện DocumentAssigned) trong cùng lần lưu – DocumentNotifier tạo thông báo.
        db.DocumentAssignments.Add(assignment);
        await db.SaveChangesAsync(cancellationToken);
        return (await ViewAsync([assignment], cancellationToken))[0];
    }

    public async Task<Result<AssignmentViewDto>> Handle(CompleteAssignmentCommand command, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(command.Result)) return Error.Validation("result", "Nhập kết quả xử lý.");
        var assignment = await db.DocumentAssignments.FirstOrDefaultAsync(a => a.Id == command.AssignmentId, cancellationToken);
        if (assignment is null) return CommonErrors.NotFound(nameof(DocumentAssignment));
        var (employee, department) = await people.MeAsync(cancellationToken);
        var mine = (assignment.EmployeeId is { } e && e == employee) || (assignment.DepartmentId is { } d && d == department);
        if (!mine && !await permissions.HasPermissionAsync(DocumentPermissions.AssignmentManage, cancellationToken)) return RegistryErrors.NotAssignee;
        assignment.Complete(command.Result, currentUser.UserId, clock.GetUtcNow());
        await db.SaveChangesAsync(cancellationToken);
        return (await ViewAsync([assignment], cancellationToken))[0];
    }

    public async Task<Result<AssignmentViewDto>> Handle(CancelAssignmentCommand command, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(command.Reason)) return Error.Validation("reason", "Nhập lý do hủy.");
        var assignment = await db.DocumentAssignments.FirstOrDefaultAsync(a => a.Id == command.AssignmentId, cancellationToken);
        if (assignment is null || await access.FindAsync(DocumentPermissions.Read, assignment.DocumentId, cancellationToken) is null)
            return CommonErrors.NotFound(nameof(DocumentAssignment));
        assignment.Cancel(command.Reason);
        await db.SaveChangesAsync(cancellationToken);
        return (await ViewAsync([assignment], cancellationToken))[0];
    }

    private async Task<IReadOnlyList<AssignmentViewDto>> ViewAsync(IReadOnlyList<DocumentAssignment> rows, CancellationToken cancellationToken)
    {
        var employees = await people.EmployeeNamesAsync(rows.Select(a => a.EmployeeId).OfType<Guid>().Distinct().ToList(), cancellationToken);
        var departments = await people.DepartmentNamesAsync(rows.Select(a => a.DepartmentId).OfType<Guid>().Distinct().ToList(), cancellationToken);
        var users = await people.UserNamesAsync(rows.Select(a => a.CompletedByUserId).OfType<Guid>().Distinct().ToList(), cancellationToken);
        var docIds = rows.Select(a => a.DocumentId).Distinct().ToList();
        var docs = await db.Documents.AsNoTracking().Where(d => docIds.Contains(d.Id)).ToDictionaryAsync(d => d.Id, d => (d.Code, d.Name), cancellationToken);
        var latest = (await db.DocumentVersions.AsNoTracking().Where(v => docIds.Contains(v.DocumentId))
                .Select(v => new { v.DocumentId, v.Id, v.VersionNumber, v.FileName, v.MimeType, v.SizeBytes }).ToListAsync(cancellationToken))
            .GroupBy(v => v.DocumentId).ToDictionary(g => g.Key, g => g.MaxBy(v => v.VersionNumber)!);
        var today = people.Today;
        return rows.Select(a => new AssignmentViewDto(a.ToDto(),
            a.EmployeeId is { } e ? employees.GetValueOrDefault(e) ?? "" : departments.GetValueOrDefault(a.DepartmentId ?? Guid.Empty) ?? "",
            docs.GetValueOrDefault(a.DocumentId).Code ?? "", docs.GetValueOrDefault(a.DocumentId).Name ?? "", a.IsOverdue(today),
            a.CompletedByUserId is { } u ? users.GetValueOrDefault(u) : null,
            latest.GetValueOrDefault(a.DocumentId)?.Id, latest.GetValueOrDefault(a.DocumentId)?.FileName, latest.GetValueOrDefault(a.DocumentId)?.MimeType,
            latest.GetValueOrDefault(a.DocumentId)?.SizeBytes)).ToList();
    }
}

// ---------- Yêu cầu xác nhận đã đọc (FR-DOC-008) ----------

[RequirePermission(DocumentPermissions.Read)]
public sealed record ListReadRequirementsQuery(Guid DocumentId) : IQuery<IReadOnlyList<ReadRequirementViewDto>>;

[AllowAuthenticated]
public sealed record ListMyReadsQuery : IQuery<IReadOnlyList<MyReadDto>>;

/// <summary>Yêu cầu đọc phiên bản mới nhất của văn bản đã phát hành; mỗi nhân viên/đơn vị một yêu cầu.</summary>
[RequirePermission(DocumentPermissions.ReadRequirementManage)]
public sealed record RequireReadCommand(Guid DocumentId, RequireReadRequest Request) : ICommand<IReadOnlyList<ReadRequirementViewDto>>;

[RequirePermission(DocumentPermissions.ReadRequirementManage)]
public sealed record CancelReadRequirementCommand(Guid RequirementId) : ICommand<bool>;

internal sealed class ReadRequirementHandlers(IDocumentsDbContext db, ICurrentUser currentUser, DocumentAccess access, DocumentPeople people) :
    IQueryHandler<ListReadRequirementsQuery, IReadOnlyList<ReadRequirementViewDto>>, IQueryHandler<ListMyReadsQuery, IReadOnlyList<MyReadDto>>,
    ICommandHandler<RequireReadCommand, IReadOnlyList<ReadRequirementViewDto>>, ICommandHandler<CancelReadRequirementCommand, bool>
{
    public async Task<Result<IReadOnlyList<ReadRequirementViewDto>>> Handle(ListReadRequirementsQuery query, CancellationToken cancellationToken)
    {
        if (await access.FindAsync(DocumentPermissions.Read, query.DocumentId, cancellationToken) is null) return CommonErrors.NotFound(nameof(Document));
        var rows = await db.DocumentReadRequirements.AsNoTracking().Where(r => r.DocumentId == query.DocumentId && r.Status == DocumentReadRequirementStatus.Open)
            .OrderBy(r => r.CreatedAt).ToListAsync(cancellationToken);
        return Result.Success(await ViewAsync(rows, cancellationToken));
    }

    public async Task<Result<IReadOnlyList<MyReadDto>>> Handle(ListMyReadsQuery query, CancellationToken cancellationToken)
    {
        var (employee, department) = await people.MeAsync(cancellationToken);
        if (employee is null && department is null) return Result.Success<IReadOnlyList<MyReadDto>>([]);
        var me = currentUser.UserId;
        var pending = await (from r in db.DocumentReadRequirements.AsNoTracking()
                             join v in db.DocumentVersions on r.DocumentVersionId equals v.Id
                             join d in db.Documents on r.DocumentId equals d.Id
                             where r.Status == DocumentReadRequirementStatus.Open
                                   && ((employee != null && r.EmployeeId == employee) || (department != null && r.DepartmentId == department))
                                   && !db.DocumentReads.Any(x => x.DocumentVersionId == r.DocumentVersionId && x.UserId == me)
                             orderby r.DueDate
                             select new MyReadDto(r.Id, d.Id, d.Code, d.Name, v.Id, v.VersionNumber, r.DueDate, v.FileName, v.MimeType, v.SizeBytes)).ToListAsync(cancellationToken);
        return Result.Success<IReadOnlyList<MyReadDto>>(pending.DistinctBy(p => p.DocumentVersionId).ToList());
    }

    public async Task<Result<IReadOnlyList<ReadRequirementViewDto>>> Handle(RequireReadCommand command, CancellationToken cancellationToken)
    {
        var document = await access.FindAsync(DocumentPermissions.Read, command.DocumentId, cancellationToken);
        if (document is null) return CommonErrors.NotFound(nameof(Document));
        if (document.Status != DocumentStatus.Published) return Error.BusinessRule("DOC_NOT_PUBLISHED", "Chỉ yêu cầu đọc văn bản đã phát hành.");
        var versions = await db.DocumentVersions.AsNoTracking().Where(v => v.DocumentId == document.Id).ToListAsync(cancellationToken);
        if (versions.Count == 0) return RegistryErrors.NoPublishedVersion;
        // B5 (FR-DOC-004, FR-DOC-008): yêu cầu đọc nhắm bản đang hiệu lực hôm nay, không phải bản số lớn nhất (có thể chưa tới ngày hiệu lực).
        var version = DocumentVersionRules.CurrentOn(versions, people.Today);
        if (version is null) return RegistryErrors.NoEffectiveVersion;
        var employees = (command.Request.EmployeeIds ?? []).Distinct().ToList();
        var departments = (command.Request.DepartmentIds ?? []).Distinct().ToList();
        if (employees.Count + departments.Count == 0) return RegistryErrors.OneTarget;
        foreach (var e in employees)
            if (!await people.EmployeeExistsAsync(e, cancellationToken)) return CommonErrors.ReferenceNotFound("Employee", "employeeIds");
        foreach (var d in departments)
            if (!await people.DepartmentExistsAsync(d, cancellationToken)) return CommonErrors.ReferenceNotFound("Department", "departmentIds");

        // Không tạo trùng yêu cầu đang mở cho cùng phiên bản và cùng đối tượng.
        var existing = await db.DocumentReadRequirements.AsNoTracking()
            .Where(r => r.DocumentVersionId == version.Id && r.Status == DocumentReadRequirementStatus.Open).ToListAsync(cancellationToken);
        var created = employees.Where(e => existing.All(x => x.EmployeeId != e))
            .Select(e => DocumentReadRequirement.Create(currentUser.CompanyId, document.Id, version.Id, e, null, command.Request.DueDate))
            .Concat(departments.Where(d => existing.All(x => x.DepartmentId != d))
                .Select(d => DocumentReadRequirement.Create(currentUser.CompanyId, document.Id, version.Id, null, d, command.Request.DueDate))).ToList();
        // B4: mỗi yêu cầu mới phát sự kiện DocumentReadRequested → thông báo qua Outbox trong cùng lần lưu.
        db.DocumentReadRequirements.AddRange(created);
        await db.SaveChangesAsync(cancellationToken);
        return Result.Success(await ViewAsync(existing.Concat(created).ToList(), cancellationToken));
    }

    public async Task<Result<bool>> Handle(CancelReadRequirementCommand command, CancellationToken cancellationToken)
    {
        var requirement = await db.DocumentReadRequirements.FirstOrDefaultAsync(r => r.Id == command.RequirementId, cancellationToken);
        if (requirement is null || await access.FindAsync(DocumentPermissions.Read, requirement.DocumentId, cancellationToken) is null)
            return CommonErrors.NotFound(nameof(DocumentReadRequirement));
        requirement.Cancel();
        await db.SaveChangesAsync(cancellationToken);
        return true;
    }

    /// <summary>Tiến độ: người phải đọc (nhân viên được yêu cầu / người có phân công chính tại đơn vị hôm nay) và ai đã xác nhận đúng phiên bản.</summary>
    private async Task<IReadOnlyList<ReadRequirementViewDto>> ViewAsync(IReadOnlyList<DocumentReadRequirement> rows, CancellationToken cancellationToken)
    {
        var employeeNames = await people.EmployeeNamesAsync(rows.Select(r => r.EmployeeId).OfType<Guid>().Distinct().ToList(), cancellationToken);
        var departmentNames = await people.DepartmentNamesAsync(rows.Select(r => r.DepartmentId).OfType<Guid>().Distinct().ToList(), cancellationToken);
        var versionIds = rows.Select(r => r.DocumentVersionId).Distinct().ToList();
        var versions = await db.DocumentVersions.AsNoTracking().Where(v => versionIds.Contains(v.Id)).ToDictionaryAsync(v => v.Id, v => v.VersionNumber, cancellationToken);
        var reads = (await db.DocumentReads.AsNoTracking().Where(x => versionIds.Contains(x.DocumentVersionId)).ToListAsync(cancellationToken))
            .GroupBy(x => (x.DocumentVersionId, x.UserId)).ToDictionary(g => g.Key, g => g.Min(x => x.ReadAt));
        var result = new List<ReadRequirementViewDto>();
        foreach (var r in rows)
        {
            var users = await people.UsersAsync(r.EmployeeId is { } e ? [e] : [], r.DepartmentId is { } d ? [d] : [], cancellationToken);
            var names = await people.UserNamesAsync(users, cancellationToken);
            var list = users.Select(u => new ReadPersonDto(u, names.GetValueOrDefault(u) ?? u.ToString(), reads.TryGetValue((r.DocumentVersionId, u), out var at) ? at : null))
                .OrderBy(p => p.ReadAt is null).ThenBy(p => p.Name).ToList();
            result.Add(new ReadRequirementViewDto(r.ToDto(),
                r.EmployeeId is { } emp ? employeeNames.GetValueOrDefault(emp) ?? "" : departmentNames.GetValueOrDefault(r.DepartmentId ?? Guid.Empty) ?? "",
                versions.GetValueOrDefault(r.DocumentVersionId), list.Count, list.Count(p => p.ReadAt is not null), list));
        }
        return result;
    }
}
