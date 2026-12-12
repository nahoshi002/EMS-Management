using Ems.BuildingBlocks.Application.Errors;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Persistence;
using Ems.BuildingBlocks.Application.Security;
using Ems.BuildingBlocks.Application.Settings;
using Ems.BuildingBlocks.Application.Validation;
using Ems.Modules.Documents.Contracts;
using Ems.Modules.Documents.Domain;
using Ems.Modules.HumanResource.Contracts;
using Ems.Modules.Organization.Contracts;
using Ems.Modules.Platform.Contracts;
using Ems.SharedKernel.Results;
using Ems.SharedKernel.Time;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Ems.Modules.Documents.Application.Documents;

// TN-12 (chốt 2026-12-10): số văn bản theo mẫu của loại, cấp lúc phát hành; tải tệp đính kèm theo cấu hình nơi đính kèm; tự trình duyệt theo chế độ
// duyệt của loại (Theo cấu hình chung / Luôn duyệt / Không duyệt) và tự phát hành khi không cần duyệt.

/// <summary>Kết quả tự trình + phát hành văn bản đính kèm (AttachmentUploadResultDto.Outcome).</summary>
public static class AttachmentOutcomes
{
    public const string Published = "Published";
    public const string PendingApproval = "Pending_Approval";
    public const string AwaitingSignature = "Awaiting_Signature";
    public const string Approved = "Approved";
    public const string Draft = "Draft";
}

/// <summary>
/// Phát hành văn bản kèm cấp số tự động (TN-12). Số = số thứ tự kế tiếp trong sổ (loại × hướng × năm của ngày văn bản) theo mẫu của loại, cấp trong khóa
/// cấp số của sổ (sp_getapplock) nên hai người phát hành cùng lúc nhận hai số liên tiếp; chỉ mục duy nhất của sổ chặn trùng nếu khóa bị vượt.
/// Văn bản nháp bị hủy chưa có số → sổ không hở số.
/// </summary>
public sealed class DocumentIssuing(IDocumentsDbContext db, ISerialNumberLock serial, IServiceProvider services, TimeProvider clock, ISettingsReloader settings)
{
    /// <summary>"Chữ viết tắt trong ký hiệu" (Cấu hình hệ thống → Văn bản báo cáo) – ký hiệu cơ quan khi đơn vị ban hành là bệnh viện.</summary>
    public const string OrganizationAbbreviationKey = "Reports:OrganizationAbbreviation";

    public string SigningMode => WorkflowSettingKeys.SigningMode(settings.Current(WorkflowSettingKeys.DocumentSigningMode));

    public async Task<(DocumentDetail? Detail, DocumentType? Type)> LoadAsync(Guid documentId, CancellationToken cancellationToken)
    {
        var detail = await db.DocumentDetails.FirstOrDefaultAsync(x => x.DocumentId == documentId, cancellationToken);
        var type = detail is null ? null : await db.DocumentTypes.FirstOrDefaultAsync(t => t.Id == detail.DocumentTypeId, cancellationToken);
        return (detail, type);
    }

    /// <summary>Chế độ duyệt của loại văn bản: null = theo cấu hình duyệt văn bản chung.</summary>
    public async Task<bool?> ApprovalOverrideAsync(Guid documentId, CancellationToken cancellationToken) =>
        (await LoadAsync(documentId, cancellationToken)).Type?.ApprovalOverride;

    /// <summary>Có cần duyệt không (cho nút "Phát hành" một bước): công tắc chung Tắt thắng, rồi chế độ của loại, rồi cấu hình của loại hồ sơ Văn bản.</summary>
    public async Task<bool> ApprovalRequiredAsync(Guid documentId, CancellationToken cancellationToken)
    {
        var policy = await services.GetRequiredService<IWorkflowModuleApi>().GetPolicyAsync(DocumentWorkflowResource.Type, cancellationToken);
        if (policy.GlobalOff) return false;
        return await ApprovalOverrideAsync(documentId, cancellationToken) ?? policy.ApprovalEnabled;
    }

    /// <summary>Văn bản đi của loại đánh số nhập tay phải có số trước khi phát hành (chốt 2026-11-14); loại tự động/không đánh số thì không.</summary>
    public static Error? CheckNumber(DocumentDetail? detail, DocumentType? type) =>
        detail is { Number: null } && (type?.NeedsManualNumber(detail.Direction) ?? detail.Direction == DocumentDetailDirection.Outgoing)
            ? RegistryErrors.OutgoingNeedsNumber
            : null;

    /// <summary>
    /// Chạy <paramref name="transition"/> (vd Publish), cấp số nếu loại tự đánh số rồi lưu. LN-C15: văn bản thay thế một văn bản cũ → văn bản cũ chuyển
    /// Bị thay thế trong cùng lần lưu (hai bản không cùng Đã phát hành); văn bản cũ không còn Đã phát hành → chặn phát hành.
    /// </summary>
    public async Task<Result> PublishAsync(Document document, Action<Document> publish, CancellationToken cancellationToken)
    {
        var (detail, type) = await LoadAsync(document.Id, cancellationToken);
        if (CheckNumber(detail, type) is { } missing) return missing;
        var replaced = detail?.ReplacesDocumentId is { } oldId ? await db.Documents.FirstOrDefaultAsync(d => d.Id == oldId, cancellationToken) : null;
        if (detail?.ReplacesDocumentId is not null && replaced?.Status != DocumentStatus.Published) return RegistryErrors.ReplacedNotPublished;
        void transition(Document d)
        {
            publish(d);
            if (replaced is null) return;
            replaced.Supersede();
            db.RecordAccess("Document", replaced.Id, "Auto_Supersede", new { replacedBy = d.Id, replacedByCode = d.Code });
        }
        if (detail is null || type is null || detail.Number is not null || !type.AutoNumbers(detail.Direction))
        {
            transition(document);
            await db.SaveChangesAsync(cancellationToken);
            return Result.Success();
        }

        var issuedOn = clock.GetLocalToday();
        var date = detail.DocumentDate ?? issuedOn;
        // Đơn vị ban hành quyết định {co_quan} và sổ số (sửa 2026-12-10): bệnh viện → "Chữ viết tắt trong ký hiệu"; phòng-khoa → mã đơn vị.
        // Đơn vị quản lý của văn bản (vd khoa của nhân viên trong hồ sơ) chỉ vào {don_vi_soan} nếu mẫu có.
        var issuer = type.IssuerFor(detail.DepartmentId);
        var departments = await services.GetRequiredService<IOrganizationModuleApi>()
            .GetDepartmentsAsync(issuer is { } i ? [detail.DepartmentId, i] : [detail.DepartmentId], cancellationToken);
        var issuerSymbol = issuer is { } dept ? departments.GetValueOrDefault(dept)?.Code : settings.Current(OrganizationAbbreviationKey)?.Trim();
        if (DocumentNumberPattern.Uses(type.NumberPattern!, "{co_quan}") && string.IsNullOrWhiteSpace(issuerSymbol)) return RegistryErrors.IssuerSymbolMissing;
        var draftingCode = departments.GetValueOrDefault(detail.DepartmentId)?.Code;
        var direction = detail.Direction;
        var typeId = type.Id;
        return await serial.RunExclusiveAsync(db, $"DOC-NO:{document.CompanyId:N}:{issuer?.ToString("N") ?? "CO"}:{date.Year}", async () =>
        {
            // Sổ số = đơn vị ban hành × năm, chung mọi loại và hướng (đi + nội bộ); văn bản đến không vào sổ này.
            var book = db.DocumentDetails.Where(x => x.IssuerDepartmentId == issuer && x.BookYear == date.Year && x.Sequence != null);
            var sequence = (await book.MaxAsync(x => x.Sequence, cancellationToken) ?? 0) + 1;
            var number = DocumentNumberPattern.Render(type.NumberPattern!, sequence, date, type.Symbol, issuerSymbol, draftingCode);
            // Chỉ mục số không trùng theo loại × hướng × năm: số nhập tay cũ có thể trùng chuỗi sinh ra → lấy số kế tiếp.
            var taken = db.DocumentDetails.Where(x => x.DocumentTypeId == typeId && x.Direction == direction && x.BookYear == date.Year);
            while (await taken.AnyAsync(x => x.Number == number, cancellationToken))
                number = DocumentNumberPattern.Render(type.NumberPattern!, ++sequence, date, type.Symbol, issuerSymbol, draftingCode);
            transition(document);
            detail.AssignNumber(issuer, sequence, number, issuedOn);
            await db.SaveChangesAsync(cancellationToken);
            return Result.Success();
        }, cancellationToken);
    }

    /// <summary>
    /// Văn bản đính kèm vừa tạo: tự trình duyệt theo chế độ của loại. Không cần duyệt → Đã duyệt và phát hành ngay (trình ký bắt buộc → dừng ở Đã duyệt chờ ký).
    /// Cần duyệt → vào hàng chờ; duyệt xong <see cref="DocumentWorkflowOutcome"/> tự phát hành. Người tải chỉ cần quyền tạo văn bản – hệ thống trình thay.
    /// </summary>
    public async Task<(string Outcome, string? Message)> SubmitAttachmentAsync(Document document, CancellationToken cancellationToken)
    {
        var approvalOverride = await ApprovalOverrideAsync(document.Id, cancellationToken);
        var submitted = await services.GetRequiredService<IWorkflowModuleApi>()
            .SubmitAsync(DocumentWorkflowResource.Type, document.Id, approvalOverride, cancellationToken);
        if (submitted.IsFailure) return (AttachmentOutcomes.Draft, submitted.Error.Message);
        if (submitted.Value.Status != "Approved") return (AttachmentOutcomes.PendingApproval, null);
        document.Review(hasVersion: true);
        return await IssueApprovedAttachmentAsync(document, cancellationToken);
    }

    /// <summary>Văn bản đính kèm đã duyệt → phát hành (cấp số) trừ khi trình ký bắt buộc. Ghi nhật ký "Auto_Publish".</summary>
    public async Task<(string Outcome, string? Message)> IssueApprovedAttachmentAsync(Document document, CancellationToken cancellationToken)
    {
        if (SigningMode == "Required")
        {
            await db.SaveChangesAsync(cancellationToken);
            return (AttachmentOutcomes.AwaitingSignature, null);
        }
        var (detail, type) = await LoadAsync(document.Id, cancellationToken);
        if (CheckNumber(detail, type) is { } missing)
        {
            await db.SaveChangesAsync(cancellationToken);
            return (AttachmentOutcomes.Approved, missing.Message);
        }
        db.RecordAccess("Document", document.Id, "Auto_Publish", new { context = detail?.AttachmentContext });
        var published = await PublishAsync(document, d => d.Publish(), cancellationToken);
        return published.IsSuccess ? (AttachmentOutcomes.Published, null) : (AttachmentOutcomes.Approved, published.Error.Message);
    }
}

// ---------- Cấu hình nơi đính kèm ----------

[RequirePermission(DocumentPermissions.Read)]
public sealed record ListAttachmentProfilesQuery : IQuery<IReadOnlyList<AttachmentProfileViewDto>>;

/// <summary>Cấu hình đang dùng của một nơi đính kèm (hộp tải tệp); chưa cấu hình → 404 và web dùng hộp tạo văn bản đầy đủ.</summary>
[RequirePermission(DocumentPermissions.Create)]
public sealed record GetAttachmentProfileQuery(string Context) : IQuery<AttachmentProfileViewDto>;

[RequirePermission(DocumentPermissions.TypeManage)]
public sealed record SaveAttachmentProfileCommand(Guid? Id, byte[]? RowVersion, SaveAttachmentProfileRequest Request) : ICommand<AttachmentProfileViewDto>;

[RequirePermission(DocumentPermissions.TypeManage)]
public sealed record SetAttachmentProfileActiveCommand(Guid Id, byte[] RowVersion, bool Active) : ICommand<AttachmentProfileViewDto>;

internal sealed class SaveAttachmentProfileValidator : AbstractValidator<SaveAttachmentProfileCommand>
{
    public SaveAttachmentProfileValidator()
    {
        RuleFor(x => x.Request.Context).RequiredText(50);
        RuleFor(x => x.Request.DocumentTypeId).NotEqual(Guid.Empty).WithMessage(_ => Texts.T("Chọn loại văn bản."));
        RuleFor(x => x.Request.Direction).IsEnumName(typeof(DocumentAttachmentProfileDirection), caseSensitive: true);
        RuleFor(x => x.Request.NameTemplate).RequiredText(200);
    }
}

internal sealed class AttachmentProfileHandlers(IDocumentsDbContext db, ICurrentUser currentUser) :
    IQueryHandler<ListAttachmentProfilesQuery, IReadOnlyList<AttachmentProfileViewDto>>,
    IQueryHandler<GetAttachmentProfileQuery, AttachmentProfileViewDto>,
    ICommandHandler<SaveAttachmentProfileCommand, AttachmentProfileViewDto>,
    ICommandHandler<SetAttachmentProfileActiveCommand, AttachmentProfileViewDto>
{
    public async Task<Result<IReadOnlyList<AttachmentProfileViewDto>>> Handle(ListAttachmentProfilesQuery query, CancellationToken cancellationToken)
    {
        var profiles = await db.DocumentAttachmentProfiles.AsNoTracking().OrderBy(p => p.Context).ToListAsync(cancellationToken);
        return Result.Success(await ViewsAsync(profiles, cancellationToken));
    }

    public async Task<Result<AttachmentProfileViewDto>> Handle(GetAttachmentProfileQuery query, CancellationToken cancellationToken)
    {
        var profile = await db.DocumentAttachmentProfiles.AsNoTracking()
            .FirstOrDefaultAsync(p => p.Context == query.Context && p.Status == DocumentAttachmentProfileStatus.Active, cancellationToken);
        if (profile is null) return RegistryErrors.ProfileMissing;
        var view = (await ViewsAsync([profile], cancellationToken)).Single();
        // Loại đã ngừng → coi như chưa cấu hình (không tạo văn bản với loại ngừng dùng).
        return await db.DocumentTypes.AnyAsync(t => t.Id == profile.DocumentTypeId && t.Status == DocumentTypeStatus.Active, cancellationToken)
            ? view
            : RegistryErrors.ProfileMissing;
    }

    public async Task<Result<AttachmentProfileViewDto>> Handle(SaveAttachmentProfileCommand command, CancellationToken cancellationToken)
    {
        var r = command.Request;
        var type = await db.DocumentTypes.FirstOrDefaultAsync(t => t.Id == r.DocumentTypeId, cancellationToken);
        if (type is null) return CommonErrors.ReferenceNotFound(nameof(DocumentType), "documentTypeId");
        var direction = Enum.Parse<DocumentAttachmentProfileDirection>(r.Direction);
        DocumentAttachmentProfile profile;
        if (command.Id is { } id)
        {
            profile = (await db.DocumentAttachmentProfiles.FirstOrDefaultAsync(p => p.Id == id, cancellationToken))!;
            if (profile is null) return CommonErrors.NotFound(nameof(DocumentAttachmentProfile));
            var version = db.CheckAndTrackVersion(profile, command.RowVersion ?? []);
            if (version.IsFailure) return version.Error;
            profile.Update(type, direction, r.NameTemplate); // nơi đính kèm không đổi
        }
        else
        {
            var context = r.Context.Trim();
            if (await db.DocumentAttachmentProfiles.AnyAsync(p => p.Context == context, cancellationToken)) return RegistryErrors.ProfileExists;
            db.DocumentAttachmentProfiles.Add(profile = DocumentAttachmentProfile.Create(currentUser.CompanyId, context, type, direction, r.NameTemplate));
        }
        await db.SaveChangesAsync(cancellationToken);
        return (await ViewsAsync([profile], cancellationToken)).Single();
    }

    public async Task<Result<AttachmentProfileViewDto>> Handle(SetAttachmentProfileActiveCommand command, CancellationToken cancellationToken)
    {
        var profile = await db.DocumentAttachmentProfiles.FirstOrDefaultAsync(p => p.Id == command.Id, cancellationToken);
        if (profile is null) return CommonErrors.NotFound(nameof(DocumentAttachmentProfile));
        var version = db.CheckAndTrackVersion(profile, command.RowVersion);
        if (version.IsFailure) return version.Error;
        profile.SetActive(command.Active);
        await db.SaveChangesAsync(cancellationToken);
        return (await ViewsAsync([profile], cancellationToken)).Single();
    }

    private async Task<IReadOnlyList<AttachmentProfileViewDto>> ViewsAsync(IReadOnlyList<DocumentAttachmentProfile> profiles, CancellationToken cancellationToken)
    {
        var typeIds = profiles.Select(p => p.DocumentTypeId).Distinct().ToList();
        var types = await db.DocumentTypes.AsNoTracking().Where(t => typeIds.Contains(t.Id)).ToDictionaryAsync(t => t.Id, cancellationToken);
        return profiles.Select(p =>
        {
            var t = types.GetValueOrDefault(p.DocumentTypeId);
            return new AttachmentProfileViewDto(p.ToDto(), t?.Name ?? "", t?.Symbol ?? "", (t?.NumberMode ?? DocumentTypeNumberMode.Manual).ToString(),
                (t?.ApprovalMode ?? DocumentTypeApprovalMode.Inherit).ToString());
        }).ToList();
    }
}

// ---------- Tải tệp đính kèm ----------

/// <summary>
/// Tải tệp đính kèm từ biểu mẫu nghiệp vụ (TN-12): loại + hướng theo cấu hình nơi đính kèm (người tải đổi được), đơn vị quản lý = đơn vị được chọn, hoặc đơn vị
/// chính của nhân viên của hồ sơ, hoặc đơn vị của người tải. Tạo văn bản kèm tệp rồi tự trình duyệt / tự phát hành.
/// </summary>
[RequirePermission(DocumentPermissions.Create)]
public sealed record UploadAttachmentCommand(string Context, string? Name, Guid? SubjectEmployeeId, Guid? DepartmentId, Guid? DocumentTypeId,
    string? Direction, string? Number, DateOnly? DocumentDate, string? Summary, string FileName, Stream Content) : ICommand<AttachmentUploadResultDto>;

internal sealed class UploadAttachmentValidator : AbstractValidator<UploadAttachmentCommand>
{
    public UploadAttachmentValidator()
    {
        RuleFor(x => x.Context).RequiredText(50);
        RuleFor(x => x.Name).MaximumLength(255);
        RuleFor(x => x.Number).MaximumLength(50);
        RuleFor(x => x.Summary).MaximumLength(2000);
        RuleFor(x => x.Direction).IsEnumName(typeof(DocumentDetailDirection), caseSensitive: true).When(x => x.Direction is not null);
        RuleFor(x => x.FileName).Must(n => !string.IsNullOrWhiteSpace(Path.GetFileName(n))).WithMessage(_ => Texts.T("Chọn tệp văn bản."))
            .Must(n => Path.GetFileName(n ?? "").Length <= 300).WithMessage(_ => Texts.T("Tên tệp tối đa 300 ký tự."));
    }
}

internal sealed class UploadAttachmentHandler(IDocumentsDbContext db, ISender sender, DocumentPeople people, DocumentIssuing issuing, IServiceProvider services,
    TimeProvider clock) : ICommandHandler<UploadAttachmentCommand, AttachmentUploadResultDto>
{
    public async Task<Result<AttachmentUploadResultDto>> Handle(UploadAttachmentCommand command, CancellationToken cancellationToken)
    {
        var profile = await db.DocumentAttachmentProfiles.AsNoTracking()
            .FirstOrDefaultAsync(p => p.Context == command.Context && p.Status == DocumentAttachmentProfileStatus.Active, cancellationToken);
        if (profile is null) return RegistryErrors.ProfileMissing;

        var departmentId = command.DepartmentId;
        if (departmentId is null && command.SubjectEmployeeId is { } employeeId)
            departmentId = (await services.GetRequiredService<IHumanResourceModuleApi>()
                .GetEmployeeContactsAsync([employeeId], clock.GetLocalToday(), cancellationToken)).FirstOrDefault()?.PrimaryDepartmentId;
        departmentId ??= (await people.MeAsync(cancellationToken)).Department;
        if (departmentId is null) return Error.Validation("departmentId", "Chọn đơn vị quản lý.");

        var name = string.IsNullOrWhiteSpace(command.Name) ? Path.GetFileNameWithoutExtension(Path.GetFileName(command.FileName)) : command.Name.Trim();
        var detail = new SaveDocumentDetailRequest(departmentId.Value, command.DocumentTypeId ?? profile.DocumentTypeId,
            command.Direction ?? profile.Direction.ToString(), command.Number, command.DocumentDate, null, nameof(DocumentDetailUrgency.Normal), null,
            command.Summary);
        var created = await sender.Send(new CreateRegisteredDocumentCommand(null, name, "Thường", detail, command.FileName, command.Content, null, null),
            cancellationToken);
        if (created.IsFailure) return created.Error;

        var documentId = created.Value.Document.Id;
        var document = await db.Documents.FirstAsync(d => d.Id == documentId, cancellationToken);
        var saved = await db.DocumentDetails.FirstAsync(x => x.DocumentId == documentId, cancellationToken);
        saved.MarkAttachment(profile.Context);
        await db.SaveChangesAsync(cancellationToken);

        var (outcome, message) = await issuing.SubmitAttachmentAsync(document, cancellationToken);
        // Trạng thái + số sau khi tự trình/phát hành; không đọc lại qua sổ (người tải có thể chỉ có quyền tạo, không có quyền xem sổ).
        var entry = created.Value with { Document = document.ToDto(), Detail = saved.ToDto() };
        return new AttachmentUploadResultDto(entry, outcome, message);
    }
}
