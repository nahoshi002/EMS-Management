using Ems.BuildingBlocks.Application.Errors;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Paging;
using Ems.BuildingBlocks.Application.Persistence;
using Ems.BuildingBlocks.Application.Security;
using Ems.BuildingBlocks.Application.Validation;
using Ems.Modules.Communication.Contracts;
using Ems.Modules.Communication.Domain;
using Ems.SharedKernel.Results;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace Ems.Modules.Communication.Application.Templates;

// API-EML-11, API-EML-12 · FR-EML-001 (mẫu có phiên bản; sửa tạo phiên bản mới), FR-EML-003 (biến được phép).

[RequirePermission(CommunicationPermissions.TemplateRead)]
public sealed record ListEmailTemplatesQuery(PageRequest Page, string? Search, string? ModuleCode, EmailTemplateStatus? Status)
    : IQuery<PagedResult<EmailTemplateDto>>;

[RequirePermission(CommunicationPermissions.TemplateRead)]
public sealed record GetEmailTemplateQuery(Guid Id) : IQuery<EmailTemplateDetailDto>;

/// <summary>API-EML-11: tạo mã mẫu (mã duy nhất trong công ty).</summary>
[RequirePermission(CommunicationPermissions.TemplateManage)]
public sealed record CreateEmailTemplateCommand(string Code, string Name, string ModuleCode) : ICommand<EmailTemplateDto>;

[RequirePermission(CommunicationPermissions.TemplateManage)]
public sealed record ChangeEmailTemplateStatusCommand(Guid Id, byte[] RowVersion, EmailTemplateStatus Status) : ICommand<EmailTemplateDto>;

/// <summary>API-EML-12: tạo phiên bản nháp với số kế tiếp.</summary>
[RequirePermission(CommunicationPermissions.TemplateManage)]
public sealed record CreateEmailTemplateVersionCommand(Guid TemplateId, string Subject, string Body, IReadOnlyList<string> AllowedVariables)
    : ICommand<EmailTemplateVersionDto>;

[RequirePermission(CommunicationPermissions.TemplateManage)]
public sealed record UpdateEmailTemplateVersionCommand(Guid Id, byte[] RowVersion, string Subject, string Body, IReadOnlyList<string> AllowedVariables)
    : ICommand<EmailTemplateVersionDto>;

/// <summary>Phát hành phiên bản: phiên bản đang dùng chuyển Retired (một phiên bản Active mỗi mẫu).</summary>
[RequirePermission(CommunicationPermissions.TemplateManage)]
public sealed record ActivateEmailTemplateVersionCommand(Guid Id, byte[] RowVersion) : ICommand<EmailTemplateVersionDto>;

internal sealed class CreateEmailTemplateValidator : AbstractValidator<CreateEmailTemplateCommand>
{
    public CreateEmailTemplateValidator()
    {
        RuleFor(x => x.Code).RequiredText(50);
        RuleFor(x => x.Name).RequiredText(200);
        RuleFor(x => x.ModuleCode).RequiredText(30);
    }
}

internal sealed class CreateEmailTemplateVersionValidator : AbstractValidator<CreateEmailTemplateVersionCommand>
{
    public CreateEmailTemplateVersionValidator()
    {
        RuleFor(x => x.TemplateId).RequiredId();
        RuleFor(x => x.Subject).RequiredText(500);
        RuleFor(x => x.Body).Must(b => !string.IsNullOrWhiteSpace(b)).WithMessage(_ => Texts.T("Trường Body là bắt buộc."));
        RuleFor(x => x.AllowedVariables).NotNull();
    }
}

internal sealed class TemplateHandlers(ICommunicationDbContext db, ICurrentUser currentUser) :
    IQueryHandler<ListEmailTemplatesQuery, PagedResult<EmailTemplateDto>>,
    IQueryHandler<GetEmailTemplateQuery, EmailTemplateDetailDto>,
    ICommandHandler<CreateEmailTemplateCommand, EmailTemplateDto>,
    ICommandHandler<ChangeEmailTemplateStatusCommand, EmailTemplateDto>,
    ICommandHandler<CreateEmailTemplateVersionCommand, EmailTemplateVersionDto>,
    ICommandHandler<UpdateEmailTemplateVersionCommand, EmailTemplateVersionDto>,
    ICommandHandler<ActivateEmailTemplateVersionCommand, EmailTemplateVersionDto>
{
    private static readonly SortMap<EmailTemplate> Sort = new SortMap<EmailTemplate>()
        .Add("code", t => t.Code).Add("name", t => t.Name).Add("moduleCode", t => t.ModuleCode).Default("code");

    public Task<Result<PagedResult<EmailTemplateDto>>> Handle(ListEmailTemplatesQuery query, CancellationToken cancellationToken)
    {
        var search = query.Search?.Trim();
        var module = query.ModuleCode?.Trim().ToUpperInvariant();
        return db.EmailTemplates.AsNoTracking()
            .WhereIf(!string.IsNullOrEmpty(search), t => t.Code.Contains(search!) || t.Name.Contains(search!))
            .WhereIf(!string.IsNullOrEmpty(module), t => t.ModuleCode == module)
            .WhereIf(query.Status.HasValue, t => t.Status == query.Status)
            .ToPageAsync(query.Page, Sort, EmailTemplateMappings.Projection, cancellationToken);
    }

    public async Task<Result<EmailTemplateDetailDto>> Handle(GetEmailTemplateQuery query, CancellationToken cancellationToken)
    {
        var template = await db.EmailTemplates.AsNoTracking().FirstOrDefaultAsync(t => t.Id == query.Id, cancellationToken);
        if (template is null) return CommonErrors.NotFound(nameof(EmailTemplate));
        var versions = await db.EmailTemplateVersions.AsNoTracking().Where(v => v.EmailTemplateId == template.Id)
            .OrderBy(v => v.VersionNumber).Select(EmailTemplateVersionMappings.Projection).ToListAsync(cancellationToken);
        return new EmailTemplateDetailDto(template.ToDto(), versions);
    }

    public async Task<Result<EmailTemplateDto>> Handle(CreateEmailTemplateCommand command, CancellationToken cancellationToken)
    {
        var code = command.Code.Trim();
        if (await db.EmailTemplates.AnyAsync(t => t.Code == code, cancellationToken)) return CommonErrors.DuplicateCode(nameof(EmailTemplate), code);
        var template = EmailTemplate.Create(currentUser.CompanyId, code, command.Name, command.ModuleCode);
        db.EmailTemplates.Add(template);
        await db.SaveChangesAsync(cancellationToken);
        return template.ToDto();
    }

    public async Task<Result<EmailTemplateDto>> Handle(ChangeEmailTemplateStatusCommand command, CancellationToken cancellationToken)
    {
        var template = await db.EmailTemplates.FirstOrDefaultAsync(t => t.Id == command.Id, cancellationToken);
        if (template is null) return CommonErrors.NotFound(nameof(EmailTemplate));
        var version = db.CheckAndTrackVersion(template, command.RowVersion);
        if (version.IsFailure) return version.Error;
        template.ChangeStatus(command.Status);
        await db.SaveChangesAsync(cancellationToken);
        return template.ToDto();
    }

    public async Task<Result<EmailTemplateVersionDto>> Handle(CreateEmailTemplateVersionCommand command, CancellationToken cancellationToken)
    {
        var template = await db.EmailTemplates.FirstOrDefaultAsync(t => t.Id == command.TemplateId, cancellationToken);
        if (template is null) return CommonErrors.ReferenceNotFound(nameof(EmailTemplate), "emailTemplateId");
        if (!template.IsActive) return CommunicationErrors.TemplateInactive;

        var next = (await db.EmailTemplateVersions.Where(v => v.EmailTemplateId == template.Id)
            .MaxAsync(v => (int?)v.VersionNumber, cancellationToken) ?? 0) + 1;
        var created = EmailTemplateVersion.Create(currentUser.CompanyId, template.Id, next, command.Subject, command.Body, command.AllowedVariables);
        db.EmailTemplateVersions.Add(created);
        db.LockForUpdate(template); // hai phiên bản song song cùng số → một bên 412
        await db.SaveChangesAsync(cancellationToken);
        return created.ToDto();
    }

    public async Task<Result<EmailTemplateVersionDto>> Handle(UpdateEmailTemplateVersionCommand command, CancellationToken cancellationToken)
    {
        var version = await db.EmailTemplateVersions.FirstOrDefaultAsync(v => v.Id == command.Id, cancellationToken);
        if (version is null) return CommonErrors.NotFound(nameof(EmailTemplateVersion));
        var check = db.CheckAndTrackVersion(version, command.RowVersion);
        if (check.IsFailure) return check.Error;
        version.Update(command.Subject, command.Body, command.AllowedVariables);
        await db.SaveChangesAsync(cancellationToken);
        return version.ToDto();
    }

    public async Task<Result<EmailTemplateVersionDto>> Handle(ActivateEmailTemplateVersionCommand command, CancellationToken cancellationToken)
    {
        var version = await db.EmailTemplateVersions.FirstOrDefaultAsync(v => v.Id == command.Id, cancellationToken);
        if (version is null) return CommonErrors.NotFound(nameof(EmailTemplateVersion));
        var check = db.CheckAndTrackVersion(version, command.RowVersion);
        if (check.IsFailure) return check.Error;

        foreach (var active in await db.EmailTemplateVersions
                     .Where(v => v.EmailTemplateId == version.EmailTemplateId && v.Status == EmailTemplateVersionStatus.Active)
                     .ToListAsync(cancellationToken))
            active.Retire();
        version.Activate();
        // Hai phiên bản kích hoạt song song: khóa mẫu cha → một bên 412, không còn hai phiên bản Active (FR-EML-001).
        if (await db.EmailTemplates.FirstOrDefaultAsync(t => t.Id == version.EmailTemplateId, cancellationToken) is { } template) db.LockForUpdate(template);
        await db.SaveChangesAsync(cancellationToken);
        return version.ToDto();
    }
}
