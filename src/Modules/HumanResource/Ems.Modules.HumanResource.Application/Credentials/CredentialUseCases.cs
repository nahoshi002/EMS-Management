using Ems.BuildingBlocks.Application.Errors;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Persistence;
using Ems.BuildingBlocks.Application.Security;
using Ems.BuildingBlocks.Application.Validation;
using Ems.Modules.Communication.Contracts;
using Ems.Modules.HumanResource.Application.Personnel;
using Ems.Modules.HumanResource.Contracts;
using Ems.Modules.HumanResource.Domain;
using Ems.Modules.Organization.Contracts;
using Ems.Modules.Security.Contracts;
using Ems.Modules.Training.Contracts;
using Ems.SharedKernel.Results;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Ems.Modules.HumanResource.Application.Credentials;

// CER: FR-CER-001..006 (UAT-081..086), BR-CER-01, SQ09, AC06, API-CER-01..06 – chốt 2026-11-12.

[RequirePermission(HumanResourcePermissions.Credential.Read)]
public sealed record ListCredentialTypesQuery : IQuery<IReadOnlyList<CredentialTypeDto>>;

[RequirePermission(HumanResourcePermissions.Credential.TypeManage)]
public sealed record CreateCredentialTypeCommand(string Code, string Name, bool ExpiryRequired) : ICommand<CredentialTypeDto>;

[RequirePermission(HumanResourcePermissions.Credential.TypeManage)]
public sealed record UpdateCredentialTypeCommand(Guid Id, byte[] RowVersion, string Name, bool ExpiryRequired, bool Active) : ICommand<CredentialTypeDto>;

[RequirePermission(HumanResourcePermissions.Credential.Read)]
/// <param name="ExpiredOnly">
/// Thẻ trang chủ CER.Credentials_Expired: mỗi (nhân viên đang làm, loại bằng cấp) lấy hồ sơ (không bị từ chối) có hạn muộn nhất; nhóm có hồ sơ không thời hạn
/// thì bỏ qua; giữ hồ sơ đã hết hạn trước hôm nay – cùng cách đếm của thẻ.
/// </param>
public sealed record ListCredentialsQuery(Guid? EmployeeId, EmployeeCredentialVerificationStatus? Status, bool ExpiredOnly = false)
    : IQuery<IReadOnlyList<EmployeeCredentialDto>>;

[RequirePermission(HumanResourcePermissions.Credential.Read)]
public sealed record GetCredentialQuery(Guid Id) : IQuery<EmployeeCredentialViewDto>;

/// <summary>API-CER-02. <paramref name="EmployeeId"/> trống = hồ sơ của chính mình.</summary>
[RequirePermission(HumanResourcePermissions.Credential.Create)]
public sealed record CreateCredentialCommand(Guid? EmployeeId, Guid CredentialTypeId, string Number, string Issuer, DateOnly ValidFrom, DateOnly? ValidTo,
    bool NoExpiry, Guid? DocumentId) : ICommand<EmployeeCredentialViewDto>;

/// <summary>API-CER-04: sửa hồ sơ nháp (If-Match).</summary>
[RequirePermission(HumanResourcePermissions.Credential.Create)]
public sealed record UpdateCredentialCommand(Guid Id, byte[] RowVersion, string Number, string Issuer, DateOnly ValidFrom, DateOnly? ValidTo, bool NoExpiry,
    Guid? DocumentId) : ICommand<EmployeeCredentialViewDto>;

/// <summary>API-CER-05: nộp xác minh (Draft → Pending).</summary>
[RequirePermission(HumanResourcePermissions.Credential.Create)]
public sealed record SubmitCredentialCommand(Guid Id, byte[] RowVersion) : ICommand<EmployeeCredentialViewDto>;

/// <summary>FR-CER-003: kết luận (Verified/Rejected) kèm căn cứ; đổi kết luận giữ lịch sử và thông báo.</summary>
[RequirePermission(HumanResourcePermissions.Credential.Verify)]
public sealed record VerifyCredentialCommand(Guid Id, byte[] RowVersion, string Conclusion, string Basis) : ICommand<EmployeeCredentialViewDto>;

/// <summary>FR-CER-005: gia hạn = hồ sơ mới (nháp) liên kết kỳ trước; bản cũ giữ nguyên.</summary>
[RequirePermission(HumanResourcePermissions.Credential.Create)]
public sealed record RenewCredentialCommand(Guid Id, string Number, string Issuer, DateOnly ValidFrom, DateOnly? ValidTo, bool NoExpiry, Guid? DocumentId)
    : ICommand<EmployeeCredentialViewDto>;

[RequirePermission(HumanResourcePermissions.Credential.Read)]
public sealed record ListRequirementVersionsQuery(Guid PositionId) : IQuery<IReadOnlyList<RequirementVersionDto>>;

[RequirePermission(HumanResourcePermissions.Credential.RequirementManage)]
public sealed record CreateRequirementVersionCommand(Guid PositionId, IReadOnlyList<Guid> CredentialTypeIds, DateOnly EffectiveFrom)
    : ICommand<RequirementVersionDto>;

/// <summary>API-CER-06 · FR-CER-006: ma trận đáp ứng tại ngày, từng phân công (kiêm nhiệm tính riêng).</summary>
[RequirePermission(HumanResourcePermissions.Credential.Report)]
public sealed record GetCompetencyMatrixQuery(DateOnly? On, Guid? DepartmentId) : IQuery<CompetencyMatrixDto>;

/// <summary>UI-CER-03 · FR-CER-005: hồ sơ đã xác minh sắp hết hạn trong <paramref name="Days"/> ngày, kèm khóa học mở cùng loại.</summary>
[RequirePermission(HumanResourcePermissions.Credential.Report)]
public sealed record ListExpiringCredentialsQuery(int Days) : IQuery<IReadOnlyList<ExpiringCredentialDto>>;

internal sealed class CreateCredentialTypeValidator : AbstractValidator<CreateCredentialTypeCommand>
{
    public CreateCredentialTypeValidator()
    {
        RuleFor(x => x.Code).RequiredText(30);
        RuleFor(x => x.Name).RequiredText(200);
    }
}

internal sealed class CreateCredentialValidator : AbstractValidator<CreateCredentialCommand>
{
    public CreateCredentialValidator()
    {
        RuleFor(x => x.CredentialTypeId).RequiredId();
        RuleFor(x => x.Number).RequiredText(150);
        RuleFor(x => x.Issuer).RequiredText(300);
    }
}

internal sealed class VerifyCredentialValidator : AbstractValidator<VerifyCredentialCommand>
{
    public VerifyCredentialValidator()
    {
        RuleFor(x => x.Conclusion).IsEnumName(typeof(EmployeeCredentialVerificationConclusion), caseSensitive: true);
        RuleFor(x => x.Basis).RequiredText(1000);
    }
}

internal sealed class CreateRequirementVersionValidator : AbstractValidator<CreateRequirementVersionCommand>
{
    public CreateRequirementVersionValidator() => RuleFor(x => x.PositionId).RequiredId();
}

internal sealed class CredentialHandlers(
    IHumanResourceDbContext db,
    PersonnelAccess access,
    IOrganizationModuleApi organization,
    INotificationPublisher notifications,
    ITrainingModuleApi training) :
    IQueryHandler<ListCredentialTypesQuery, IReadOnlyList<CredentialTypeDto>>,
    ICommandHandler<CreateCredentialTypeCommand, CredentialTypeDto>,
    ICommandHandler<UpdateCredentialTypeCommand, CredentialTypeDto>,
    IQueryHandler<ListCredentialsQuery, IReadOnlyList<EmployeeCredentialDto>>,
    IQueryHandler<GetCredentialQuery, EmployeeCredentialViewDto>,
    ICommandHandler<CreateCredentialCommand, EmployeeCredentialViewDto>,
    ICommandHandler<UpdateCredentialCommand, EmployeeCredentialViewDto>,
    ICommandHandler<SubmitCredentialCommand, EmployeeCredentialViewDto>,
    ICommandHandler<VerifyCredentialCommand, EmployeeCredentialViewDto>,
    ICommandHandler<RenewCredentialCommand, EmployeeCredentialViewDto>,
    IQueryHandler<ListRequirementVersionsQuery, IReadOnlyList<RequirementVersionDto>>,
    ICommandHandler<CreateRequirementVersionCommand, RequirementVersionDto>,
    IQueryHandler<GetCompetencyMatrixQuery, CompetencyMatrixDto>,
    IQueryHandler<ListExpiringCredentialsQuery, IReadOnlyList<ExpiringCredentialDto>>
{
    public const string SourceType = "Employee_Credential";

    // ---- Loại chứng chỉ (FR-CER-001) ----

    public async Task<Result<IReadOnlyList<CredentialTypeDto>>> Handle(ListCredentialTypesQuery query, CancellationToken cancellationToken) =>
        await db.CredentialTypes.AsNoTracking().OrderBy(t => t.Code).Select(CredentialTypeMappings.Projection).ToListAsync(cancellationToken);

    public async Task<Result<CredentialTypeDto>> Handle(CreateCredentialTypeCommand command, CancellationToken cancellationToken)
    {
        var code = command.Code.Trim();
        if (await db.CredentialTypes.AnyAsync(t => t.Code == code, cancellationToken)) return CommonErrors.DuplicateCode(nameof(CredentialType), code);
        var type = CredentialType.Create(access.CompanyId, code, command.Name, command.ExpiryRequired);
        db.CredentialTypes.Add(type);
        await db.SaveChangesAsync(cancellationToken);
        return type.ToDto();
    }

    public async Task<Result<CredentialTypeDto>> Handle(UpdateCredentialTypeCommand command, CancellationToken cancellationToken)
    {
        var type = await db.CredentialTypes.FirstOrDefaultAsync(t => t.Id == command.Id, cancellationToken);
        if (type is null) return CommonErrors.NotFound(nameof(CredentialType));
        var version = db.CheckAndTrackVersion(type, command.RowVersion);
        if (version.IsFailure) return version.Error;
        // Đổi "có thời hạn" không áp ngược hồ sơ đã có; chỉ kiểm cho hồ sơ mới.
        type.Update(command.Name, command.ExpiryRequired);
        type.SetActive(command.Active);
        await db.SaveChangesAsync(cancellationToken);
        return type.ToDto();
    }

    // ---- Hồ sơ cá nhân (FR-CER-002/003/005) ----

    private async Task<IQueryable<EmployeeCredential>> VisibleAsync(string permission, CancellationToken cancellationToken)
    {
        var employees = await access.EmployeeIdsAsync(permission, cancellationToken);
        var me = access.Me;
        return db.EmployeeCredentials.Where(c => employees.Contains(c.EmployeeId) || c.CreatedByUserId == me);
    }

    public async Task<Result<IReadOnlyList<EmployeeCredentialDto>>> Handle(ListCredentialsQuery query, CancellationToken cancellationToken)
    {
        var visible = await VisibleAsync(HumanResourcePermissions.Credential.Read, cancellationToken);
        List<Guid>? expiredIds = null;
        if (query.ExpiredOnly)
        {
            var today = access.Today;
            var activeEmployees = db.Employees.Where(e => e.Status == EmployeeStatus.Active).Select(e => e.Id);
            var rows = await visible.AsNoTracking()
                .Where(c => activeEmployees.Contains(c.EmployeeId) && c.VerificationStatus != EmployeeCredentialVerificationStatus.Rejected)
                .Select(c => new { c.Id, c.EmployeeId, c.CredentialTypeId, c.NoExpiry, c.ValidTo }).ToListAsync(cancellationToken);
            expiredIds = rows.GroupBy(r => (r.EmployeeId, r.CredentialTypeId))
                .Where(g => !g.Any(r => r.NoExpiry || r.ValidTo == null))
                .Select(g => g.OrderByDescending(r => r.ValidTo).First())
                .Where(r => r.ValidTo < today).Select(r => r.Id).ToList();
        }
        return await visible.AsNoTracking()
            .Where(c => expiredIds == null || expiredIds.Contains(c.Id))
            .Where(c => query.EmployeeId == null || c.EmployeeId == query.EmployeeId)
            .Where(c => query.Status == null || c.VerificationStatus == query.Status)
            .OrderBy(c => c.EmployeeId).ThenBy(c => c.ValidFrom).Select(EmployeeCredentialMappings.Projection).ToListAsync(cancellationToken);
    }

    public async Task<Result<EmployeeCredentialViewDto>> Handle(GetCredentialQuery query, CancellationToken cancellationToken)
    {
        var credential = await (await VisibleAsync(HumanResourcePermissions.Credential.Read, cancellationToken)).AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == query.Id, cancellationToken);
        return credential is null ? CommonErrors.NotFound(nameof(EmployeeCredential)) : await ViewAsync(credential, cancellationToken);
    }

    public async Task<Result<EmployeeCredentialViewDto>> Handle(CreateCredentialCommand command, CancellationToken cancellationToken)
    {
        var employee = command.EmployeeId ?? await access.MyEmployeeAsync(cancellationToken);
        if (employee is not { } employeeId || !await access.CanSeeEmployeeAsync(HumanResourcePermissions.Credential.Create, employeeId, cancellationToken))
            return CommonErrors.ReferenceNotFound(nameof(Employee), "employeeId");
        var type = await TypeAsync(command.CredentialTypeId, cancellationToken);
        if (type.IsFailure) return type.Error;
        if (command.DocumentId is { } doc && !await access.DocumentExistsAsync(doc, cancellationToken)) return CommonErrors.ReferenceNotFound("Document", "documentId");
        var credential = EmployeeCredential.Create(access.CompanyId, employeeId, type.Value, command.Number, command.Issuer, command.ValidFrom, command.ValidTo,
            command.NoExpiry, command.DocumentId);
        db.EmployeeCredentials.Add(credential);
        await db.SaveChangesAsync(cancellationToken);
        return await ViewAsync(credential, cancellationToken);
    }

    public async Task<Result<EmployeeCredentialViewDto>> Handle(UpdateCredentialCommand command, CancellationToken cancellationToken)
    {
        var loaded = await LoadAsync(command.Id, command.RowVersion, HumanResourcePermissions.Credential.Create, cancellationToken);
        if (loaded.IsFailure) return loaded.Error;
        var credential = loaded.Value;
        if (!credential.IsDraft) return PersonnelErrors.CredentialLocked;
        var type = await db.CredentialTypes.FirstAsync(t => t.Id == credential.CredentialTypeId, cancellationToken);
        if (command.DocumentId is { } doc && !await access.DocumentExistsAsync(doc, cancellationToken)) return CommonErrors.ReferenceNotFound("Document", "documentId");
        credential.Set(type, command.Number, command.Issuer, command.ValidFrom, command.ValidTo, command.NoExpiry, command.DocumentId);
        await db.SaveChangesAsync(cancellationToken);
        return await ViewAsync(credential, cancellationToken);
    }

    public async Task<Result<EmployeeCredentialViewDto>> Handle(SubmitCredentialCommand command, CancellationToken cancellationToken)
    {
        var loaded = await LoadAsync(command.Id, command.RowVersion, HumanResourcePermissions.Credential.Create, cancellationToken);
        if (loaded.IsFailure) return loaded.Error;
        var credential = loaded.Value;
        if (!credential.IsDraft) return PersonnelErrors.CredentialLocked;
        credential.Submit();
        await db.SaveChangesAsync(cancellationToken);
        return await ViewAsync(credential, cancellationToken);
    }

    public async Task<Result<EmployeeCredentialViewDto>> Handle(VerifyCredentialCommand command, CancellationToken cancellationToken)
    {
        var loaded = await LoadAsync(command.Id, command.RowVersion, HumanResourcePermissions.Credential.Verify, cancellationToken, requireScope: true);
        if (loaded.IsFailure) return loaded.Error;
        var credential = loaded.Value;
        if (credential.IsDraft) return PersonnelErrors.CredentialNotSubmitted;
        var subject = await access.UserOfEmployeeAsync(credential.EmployeeId, cancellationToken);
        if (credential.CreatedByUserId == access.Me || subject == access.Me) return PersonnelErrors.SelfVerify; // FR-CER-003
        var conclusion = Enum.Parse<EmployeeCredentialVerificationConclusion>(command.Conclusion);
        var before = credential.VerificationStatus;
        credential.Conclude(conclusion);
        db.EmployeeCredentialVerifications.Add(EmployeeCredentialVerification.Create(credential.CompanyId, credential.Id, access.Me, conclusion,
            command.Basis, access.Now));
        await db.SaveChangesAsync(cancellationToken);

        // FR-CER-003: thông báo người phụ trách (nhân viên và người lập hồ sơ).
        var recipients = new[] { subject, credential.CreatedByUserId }.Where(u => u is not null && u != access.Me).Select(u => u!.Value).Distinct().ToList();
        if (recipients.Count > 0)
            await notifications.PublishAsync(NotificationRequest.Localized(recipients, SourceType, credential.Id,
                () => Texts.F("Hồ sơ chứng chỉ {0}: {1} → {2}", credential.Number, before, credential.VerificationStatus), $"CER-VERIFY:{credential.Id:N}:{await db.EmployeeCredentialVerifications.CountAsync(v => v.EmployeeCredentialId == credential.Id, cancellationToken)}"),
                cancellationToken);
        return await ViewAsync(credential, cancellationToken);
    }

    public async Task<Result<EmployeeCredentialViewDto>> Handle(RenewCredentialCommand command, CancellationToken cancellationToken)
    {
        var previous = await (await VisibleAsync(HumanResourcePermissions.Credential.Create, cancellationToken)).AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == command.Id, cancellationToken);
        if (previous is null) return CommonErrors.NotFound(nameof(EmployeeCredential));
        if (previous.VerificationStatus != EmployeeCredentialVerificationStatus.Verified) return PersonnelErrors.RenewalSource;
        if (await db.EmployeeCredentialRenewals.AnyAsync(r => r.PreviousCredentialId == previous.Id, cancellationToken)) return PersonnelErrors.AlreadyRenewed;
        var type = await TypeAsync(previous.CredentialTypeId, cancellationToken);
        if (type.IsFailure) return type.Error;
        if (command.DocumentId is { } doc && !await access.DocumentExistsAsync(doc, cancellationToken)) return CommonErrors.ReferenceNotFound("Document", "documentId");
        var renewed = EmployeeCredential.Create(access.CompanyId, previous.EmployeeId, type.Value, command.Number, command.Issuer, command.ValidFrom,
            command.ValidTo, command.NoExpiry, command.DocumentId);
        db.EmployeeCredentials.Add(renewed);
        db.EmployeeCredentialRenewals.Add(EmployeeCredentialRenewal.Create(access.CompanyId, previous.Id, renewed.Id));
        await db.SaveChangesAsync(cancellationToken);
        return await ViewAsync(renewed, cancellationToken);
    }

    // ---- Yêu cầu vị trí (FR-CER-004) ----

    public async Task<Result<IReadOnlyList<RequirementVersionDto>>> Handle(ListRequirementVersionsQuery query, CancellationToken cancellationToken)
    {
        var rows = await db.PositionRequirements.AsNoTracking().Where(r => r.PositionId == query.PositionId).ToListAsync(cancellationToken);
        return rows.GroupBy(r => r.VersionNumber).OrderByDescending(g => g.Key)
            .Select(g => new RequirementVersionDto(query.PositionId, g.Key, g.First().EffectiveFrom, g.First().EffectiveTo, g.Select(r => r.ToDto()).ToList()))
            .ToList();
    }

    public async Task<Result<RequirementVersionDto>> Handle(CreateRequirementVersionCommand command, CancellationToken cancellationToken)
    {
        if (!await organization.PositionExistsAsync(command.PositionId, cancellationToken)) return CommonErrors.ReferenceNotFound("Position", "positionId");
        var typeIds = command.CredentialTypeIds.Distinct().ToList();
        if (typeIds.Count == 0) return PersonnelErrors.RequirementEmpty;
        foreach (var typeId in typeIds)
        {
            var type = await TypeAsync(typeId, cancellationToken);
            if (type.IsFailure) return type.Error;
        }
        var existing = await db.PositionRequirements.Where(r => r.PositionId == command.PositionId).ToListAsync(cancellationToken);
        var last = existing.MaxBy(r => r.VersionNumber);
        if (last is not null && command.EffectiveFrom <= last.EffectiveFrom) return PersonnelErrors.RequirementVersionDate;
        // Phiên bản mới kết thúc phiên bản đang mở; không sửa nội dung bản cũ (ma trận quá khứ vẫn đọc đúng bản cũ).
        foreach (var open in existing.Where(r => r.EffectiveTo is null || r.EffectiveTo >= command.EffectiveFrom)) open.EndBefore(command.EffectiveFrom);
        var number = (last?.VersionNumber ?? 0) + 1;
        var rows = typeIds.Select(t => PositionRequirement.Create(access.CompanyId, command.PositionId, t, number, command.EffectiveFrom)).ToList();
        db.PositionRequirements.AddRange(rows);
        await db.SaveChangesAsync(cancellationToken);
        return new RequirementVersionDto(command.PositionId, number, command.EffectiveFrom, null, rows.Select(r => r.ToDto()).ToList());
    }

    // ---- Ma trận, sắp hết hạn (FR-CER-005/006) ----

    public async Task<Result<CompetencyMatrixDto>> Handle(GetCompetencyMatrixQuery query, CancellationToken cancellationToken)
    {
        var refDate = query.On ?? access.Today;
        var visible = await access.EmployeeIdsAsync(HumanResourcePermissions.Credential.Report, cancellationToken);
        var assignments = await (from a in db.EmployeeAssignments.AsNoTracking()
                                 join e in db.Employees.AsNoTracking() on a.EmployeeId equals e.Id
                                 where visible.Contains(e.Id) && e.Status == EmployeeStatus.Active && a.EffectiveFrom <= refDate
                                       && (a.EffectiveTo == null || a.EffectiveTo > refDate)
                                       && (query.DepartmentId == null || a.DepartmentId == query.DepartmentId)
                                 select new { a.EmployeeId, e.Code, e.Name, a.DepartmentId, a.PositionId, a.IsPrimary }).ToListAsync(cancellationToken);
        var positionIds = assignments.Select(a => a.PositionId).Distinct().ToList();
        var requirements = (await db.PositionRequirements.AsNoTracking().Where(r => positionIds.Contains(r.PositionId)).ToListAsync(cancellationToken))
            .Where(r => r.AppliesOn(refDate)).GroupBy(r => r.PositionId)
            .ToDictionary(g => g.Key, g => g.Where(r => r.VersionNumber == g.Max(x => x.VersionNumber)).ToList());
        var employeeIds = assignments.Select(a => a.EmployeeId).Distinct().ToList();
        var credentials = (await db.EmployeeCredentials.AsNoTracking().Where(c => employeeIds.Contains(c.EmployeeId)).ToListAsync(cancellationToken))
            .ToLookup(c => (c.EmployeeId, c.CredentialTypeId));
        var codes = await db.CredentialTypes.AsNoTracking().ToDictionaryAsync(t => t.Id, t => t.Code, cancellationToken);

        var rows = assignments.OrderBy(a => a.Code).ThenByDescending(a => a.IsPrimary).Select(a =>
        {
            var needed = requirements.GetValueOrDefault(a.PositionId) ?? [];
            var cells = needed.Select(r =>
            {
                var owned = credentials[(a.EmployeeId, r.CredentialTypeId)].ToList();
                var met = owned.Where(c => c.CountsOn(refDate)).OrderByDescending(c => c.ValidTo ?? DateOnly.MaxValue).FirstOrDefault();
                // BR-CER-01, FR-CER-002: chưa xác minh không tự coi là đáp ứng.
                var (status, pick) = met is not null ? ("Met", met)
                    : owned.FirstOrDefault(c => c.VerificationStatus is EmployeeCredentialVerificationStatus.Pending or EmployeeCredentialVerificationStatus.Draft
                                                && c.ValidOn(refDate)) is { } pending ? ("Not_Verified", pending)
                    : owned.FirstOrDefault(c => c.VerificationStatus == EmployeeCredentialVerificationStatus.Verified) is { } expired ? ("Expired", expired)
                    : owned.FirstOrDefault(c => c.VerificationStatus == EmployeeCredentialVerificationStatus.Rejected) is { } rejected ? ("Rejected", rejected)
                    : ("Missing", (EmployeeCredential?)null);
                return new MatrixCellDto(r.CredentialTypeId, codes.GetValueOrDefault(r.CredentialTypeId, ""), status, pick?.Id, pick?.ValidTo);
            }).ToList();
            return new MatrixRowDto(a.EmployeeId, a.Code, a.Name, a.DepartmentId, a.PositionId, a.IsPrimary, needed.FirstOrDefault()?.VersionNumber,
                cells.All(c => c.Status == "Met"), cells);
        }).ToList();
        return new CompetencyMatrixDto(refDate, access.Now,
            Texts.T("Mỗi phân công còn hiệu lực tại ngày (kiêm nhiệm tính riêng) đối chiếu phiên bản yêu cầu của vị trí áp dụng tại ngày; chỉ hồ sơ đã xác minh và còn hiệu lực mới đáp ứng (BR-CER-01). Vị trí chưa có yêu cầu được coi là đáp ứng."),
            rows, rows.Count(r => r.Qualified), rows.Count(r => !r.Qualified));
    }

    public async Task<Result<IReadOnlyList<ExpiringCredentialDto>>> Handle(ListExpiringCredentialsQuery query, CancellationToken cancellationToken)
    {
        var today = access.Today;
        var until = today.AddDays(Math.Clamp(query.Days, 0, 3650));
        var visible = await access.EmployeeIdsAsync(HumanResourcePermissions.Credential.Report, cancellationToken);
        var items = await (from c in db.EmployeeCredentials.AsNoTracking()
                           join e in db.Employees.AsNoTracking() on c.EmployeeId equals e.Id
                           join t in db.CredentialTypes.AsNoTracking() on c.CredentialTypeId equals t.Id
                           where visible.Contains(c.EmployeeId) && c.VerificationStatus == EmployeeCredentialVerificationStatus.Verified
                                 && c.ValidTo != null && c.ValidTo >= today && c.ValidTo <= until
                           orderby c.ValidTo
                           select new { c.Id, c.EmployeeId, e.Name, c.CredentialTypeId, t.Code, ValidTo = c.ValidTo!.Value }).ToListAsync(cancellationToken);
        var ids = items.Select(i => i.Id).ToList();
        var renewed = await db.EmployeeCredentialRenewals.AsNoTracking().Where(r => ids.Contains(r.PreviousCredentialId)).Select(r => r.PreviousCredentialId)
            .ToListAsync(cancellationToken);
        var courses = (await training.GetOpenCoursesAsync(items.Select(i => i.CredentialTypeId).Distinct().ToList(), cancellationToken))
            .ToLookup(c => c.CredentialTypeId);
        return items.Select(i => new ExpiringCredentialDto(i.Id, i.EmployeeId, i.Name, i.CredentialTypeId, i.Code, i.ValidTo, i.ValidTo.DayNumber - today.DayNumber,
            renewed.Contains(i.Id), courses[i.CredentialTypeId].Select(c => new ExpiringCourseDto(c.Id, c.Code, c.Name, c.StartAt, c.Status)).ToList())).ToList();
    }

    private async Task<Result<CredentialType>> TypeAsync(Guid id, CancellationToken cancellationToken)
    {
        var type = await db.CredentialTypes.AsNoTracking().FirstOrDefaultAsync(t => t.Id == id, cancellationToken);
        if (type is null) return CommonErrors.ReferenceNotFound(nameof(CredentialType), "credentialTypeId");
        return type.IsActive ? type : PersonnelErrors.CredentialTypeInactive;
    }

    private async Task<Result<EmployeeCredential>> LoadAsync(Guid id, byte[] rowVersion, string permission, CancellationToken cancellationToken,
        bool requireScope = false)
    {
        IQueryable<EmployeeCredential> source;
        if (requireScope)
        {
            var employees = await access.EmployeeIdsAsync(permission, cancellationToken);
            source = db.EmployeeCredentials.Where(c => employees.Contains(c.EmployeeId));
        }
        else source = await VisibleAsync(permission, cancellationToken);
        var credential = await source.FirstOrDefaultAsync(c => c.Id == id, cancellationToken);
        if (credential is null) return CommonErrors.NotFound(nameof(EmployeeCredential));
        var version = db.CheckAndTrackVersion(credential, rowVersion);
        return version.IsFailure ? version.Error : credential;
    }

    private async Task<EmployeeCredentialViewDto> ViewAsync(EmployeeCredential credential, CancellationToken cancellationToken)
    {
        var code = await db.CredentialTypes.AsNoTracking().Where(t => t.Id == credential.CredentialTypeId).Select(t => t.Code).FirstAsync(cancellationToken);
        var history = await db.EmployeeCredentialVerifications.AsNoTracking().Where(v => v.EmployeeCredentialId == credential.Id)
            .OrderBy(v => v.VerifiedAt).ThenBy(v => v.CreatedAt).Select(EmployeeCredentialVerificationMappings.Projection).ToListAsync(cancellationToken);
        var previous = await db.EmployeeCredentialRenewals.AsNoTracking().Where(r => r.RenewedCredentialId == credential.Id)
            .Select(r => (Guid?)r.PreviousCredentialId).FirstOrDefaultAsync(cancellationToken);
        var next = await db.EmployeeCredentialRenewals.AsNoTracking().Where(r => r.PreviousCredentialId == credential.Id)
            .Select(r => (Guid?)r.RenewedCredentialId).FirstOrDefaultAsync(cancellationToken);
        return new EmployeeCredentialViewDto(credential.ToDto(), code, history, previous, next);
    }
}

/// <summary>Cổng CER cho TRN (FR-TRN-005): lập hồ sơ chờ xác minh từ kết quả khóa học – không tự Verified (BR-CER-01).</summary>
internal sealed class CredentialModuleApi(IHumanResourceDbContext db, ICurrentUser currentUser, IModuleTransaction transaction) : ICredentialModuleApi
{
    public async Task<CredentialTypeInfo?> GetCredentialTypeAsync(Guid credentialTypeId, CancellationToken cancellationToken = default) =>
        await db.CredentialTypes.AsNoTracking().Where(t => t.Id == credentialTypeId)
            .Select(t => new CredentialTypeInfo(t.Id, t.Code, t.Name, t.ExpiryRequired, t.Status == CredentialTypeStatus.Active)).FirstOrDefaultAsync(cancellationToken);

    public async Task<Result<Guid>> RecordTrainingCredentialAsync(TrainingCredentialInput input, CancellationToken cancellationToken = default)
    {
        var type = await db.CredentialTypes.AsNoTracking().FirstOrDefaultAsync(t => t.Id == input.CredentialTypeId, cancellationToken);
        if (type is null) return CommonErrors.ReferenceNotFound(nameof(CredentialType), "credentialTypeId");
        if (!type.IsActive) return PersonnelErrors.CredentialTypeInactive;
        if (!await db.Employees.AnyAsync(e => e.Id == input.EmployeeId, cancellationToken)) return CommonErrors.ReferenceNotFound(nameof(Employee), "employeeId");
        // B3: bên gọi (TRN) mở giao dịch; hồ sơ CER ghi cùng giao dịch đó để không còn hồ sơ mồ côi khi liên kết ghi danh lỗi.
        await transaction.EnlistAsync(db, cancellationToken);
        // B3: khóa lặp lại tự nhiên = nhân viên + loại + số giấy; hồ sơ chưa bị từ chối đã có thì dùng lại, không tạo bản trùng.
        var number = input.Number.Trim();
        var existing = await db.EmployeeCredentials.AsNoTracking()
            .Where(c => c.EmployeeId == input.EmployeeId && c.CredentialTypeId == type.Id && c.Number == number
                        && c.VerificationStatus != EmployeeCredentialVerificationStatus.Rejected)
            .Select(c => (Guid?)c.Id).FirstOrDefaultAsync(cancellationToken);
        if (existing is { } id) return id;
        var credential = EmployeeCredential.Create(currentUser.CompanyId, input.EmployeeId, type, input.Number, input.Issuer, input.ValidFrom, input.ValidTo,
            input.NoExpiry, input.DocumentId);
        credential.Submit();
        db.EmployeeCredentials.Add(credential);
        await db.SaveChangesAsync(cancellationToken);
        return credential.Id;
    }

    public async Task<string?> GetCredentialVerificationStatusAsync(Guid credentialId, CancellationToken cancellationToken = default) =>
        await db.EmployeeCredentials.AsNoTracking().Where(c => c.Id == credentialId).Select(c => (EmployeeCredentialVerificationStatus?)c.VerificationStatus)
            .FirstOrDefaultAsync(cancellationToken) is { } status ? status.ToString() : null;
}

/// <summary>Nhắc hạn chứng chỉ (FR-CER-005 – chốt 2026-11-12): mục "HumanResource:CredentialReminders"; mặc định 60/30/7 ngày, vai trò "HR".</summary>
public sealed class CredentialReminderOptions
{
    public const string SectionName = "HumanResource:CredentialReminders";

    private static readonly int[] DefaultDays = [60, 30, 7];

    public bool Enabled { get; set; } = true;

    public List<int> DaysBefore { get; set; } = [];

    public string RecipientRoleCode { get; set; } = "HR";

    public int IntervalMinutes { get; set; } = 60;

    public IReadOnlyList<int> EffectiveDays => (DaysBefore.Count > 0 ? DaysBefore : [.. DefaultDays]).Where(d => d >= 0).Distinct().Order().ToList();
}

/// <summary>
/// Thông báo hồ sơ đã xác minh sắp hết hạn, chưa gia hạn: mốc nhỏ nhất đã tới; người nhận = nhân viên + vai trò nhân sự; chống trùng hồ sơ + mốc + người nhận.
/// </summary>
public sealed class CredentialReminderService(IHumanResourceDbContext db, ISecurityModuleApi security, INotificationPublisher notifications,
    IOptions<CredentialReminderOptions> options, TimeProvider clock)
{
    public async Task<int> RunAsync(CancellationToken cancellationToken)
    {
        var settings = options.Value;
        var days = settings.EffectiveDays;
        if (!settings.Enabled || days.Count == 0) return 0;
        var today = Ems.SharedKernel.Time.EmsTime.ToLocalDate(clock.GetUtcNow());
        var horizon = today.AddDays(days.Max());
        var renewed = db.EmployeeCredentialRenewals.Select(r => r.PreviousCredentialId);
        var expiring = await db.EmployeeCredentials.AsNoTracking()
            .Where(c => c.VerificationStatus == EmployeeCredentialVerificationStatus.Verified && c.ValidTo != null && c.ValidTo >= today && c.ValidTo <= horizon
                        && !renewed.Contains(c.Id))
            .ToListAsync(cancellationToken);
        if (expiring.Count == 0) return 0;
        var hr = await security.GetActiveUserIdsInRoleAsync(settings.RecipientRoleCode, clock.GetUtcNow(), cancellationToken);
        var owners = await security.GetActiveUserIdsByEmployeesAsync(expiring.Select(c => c.EmployeeId).Distinct().ToList(), cancellationToken);
        var created = 0;
        foreach (var credential in expiring)
        {
            var left = credential.ValidTo!.Value.DayNumber - today.DayNumber;
            var milestone = days.Where(d => left <= d).DefaultIfEmpty(-1).Min();
            if (milestone < 0) continue;
            var recipients = hr.ToList();
            if (owners.TryGetValue(credential.EmployeeId, out var owner)) recipients.Add(owner);
            if (recipients.Count == 0) continue;
            created += await notifications.PublishAsync(NotificationRequest.Localized(recipients.Distinct().ToList(), CredentialHandlers.SourceType, credential.Id,
                () => Texts.F("Chứng chỉ {0} hết hiệu lực sau ngày {1:dd/MM/yyyy} (còn {2} ngày) – lập kế hoạch gia hạn/đào tạo.", credential.Number, credential.ValidTo, left),
                $"CER-REMINDER:{credential.Id:N}:{milestone}"), cancellationToken);
        }
        return created;
    }
}
