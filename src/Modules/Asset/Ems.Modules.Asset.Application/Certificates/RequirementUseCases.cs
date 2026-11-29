using Ems.BuildingBlocks.Application.Errors;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Paging;
using Ems.BuildingBlocks.Application.Persistence;
using Ems.BuildingBlocks.Application.Security;
using Ems.BuildingBlocks.Application.Validation;
using Ems.Modules.Asset.Contracts;
using Ems.Modules.Asset.Domain;
using Ems.SharedKernel.Results;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace Ems.Modules.Asset.Application.Certificates;

// FR-EQC-001 (yêu cầu theo nhóm hoặc thiết bị; chưa cấu hình → chưa xác định), BR-EQC-01 (loại, phạm vi, căn cứ, phiên bản hiệu lực;
// miễn phải được cấu hình và phê duyệt), D07 (chốt 2026-11-11). Sổ 06 chưa có cột chu kỳ và người duyệt theo yêu cầu (FR-EQC-001).

/// <summary>Yêu cầu giấy; <paramref name="EffectiveOn"/> = chỉ phiên bản áp dụng tại ngày đó.</summary>
[RequirePermission(CertificatePermissions.RequirementRead)]
public sealed record ListEquipmentRequirementsQuery(Guid? EquipmentTypeId, Guid? EquipmentId, EquipmentRequirementKind? Kind, DateOnly? EffectiveOn)
    : IQuery<IReadOnlyList<EquipmentRequirementDto>>;

/// <summary>
/// Thêm phiên bản yêu cầu cho một nhóm hoặc một thiết bị và một loại giấy. Phiên bản mới nhận số kế tiếp và đóng phiên bản trước
/// tại ngày bắt đầu của mình. <paramref name="IsRequired"/> = false (miễn giấy) cần thêm quyền EQC.EquipmentRequirement.Exempt.
/// </summary>
[RequirePermission(CertificatePermissions.RequirementManage)]
public sealed record CreateEquipmentRequirementCommand(
    Guid? EquipmentTypeId, Guid? EquipmentId, EquipmentRequirementKind Kind, string Scope, bool IsRequired, bool ExpiryRequired,
    DateOnly EffectiveFrom, DateOnly? EffectiveTo, string Basis) : ICommand<EquipmentRequirementDto>;

/// <summary>Kết thúc áp dụng một phiên bản (chỉ rút ngắn). Không sửa nội dung phiên bản đã tạo.</summary>
[RequirePermission(CertificatePermissions.RequirementManage)]
public sealed record EndEquipmentRequirementCommand(Guid Id, byte[] RowVersion, DateOnly EffectiveTo) : ICommand<EquipmentRequirementDto>;

internal sealed class CreateEquipmentRequirementValidator : AbstractValidator<CreateEquipmentRequirementCommand>
{
    public CreateEquipmentRequirementValidator()
    {
        RuleFor(x => x.EquipmentTypeId).OptionalId();
        RuleFor(x => x.EquipmentId).OptionalId();
        RuleFor(x => x.Scope).RequiredText(500);
        RuleFor(x => x.Basis).RequiredText(1000);
        RuleFor(x => x.EffectiveTo).GreaterThan(x => x.EffectiveFrom).When(x => x.EffectiveTo.HasValue)
            .WithMessage(_ => Texts.T("Ngày kết thúc áp dụng phải sau ngày bắt đầu."));
    }
}

internal sealed class RequirementHandlers(
    IAssetDbContext db,
    ICurrentUser currentUser,
    IPermissionService permissions,
    IAccessDeniedRecorder denied) :
    IQueryHandler<ListEquipmentRequirementsQuery, IReadOnlyList<EquipmentRequirementDto>>,
    ICommandHandler<CreateEquipmentRequirementCommand, EquipmentRequirementDto>,
    ICommandHandler<EndEquipmentRequirementCommand, EquipmentRequirementDto>
{
    public async Task<Result<IReadOnlyList<EquipmentRequirementDto>>> Handle(ListEquipmentRequirementsQuery query, CancellationToken cancellationToken)
    {
        var on = query.EffectiveOn ?? default;
        var items = await db.EquipmentRequirements.AsNoTracking()
            .WhereIf(query.EquipmentTypeId.HasValue, r => r.EquipmentTypeId == query.EquipmentTypeId)
            .WhereIf(query.EquipmentId.HasValue, r => r.EquipmentId == query.EquipmentId)
            .WhereIf(query.Kind.HasValue, r => r.Kind == query.Kind)
            .WhereIf(query.EffectiveOn.HasValue, r => r.EffectiveFrom <= on && (r.EffectiveTo == null || r.EffectiveTo > on))
            .OrderBy(r => r.EquipmentTypeId).ThenBy(r => r.EquipmentId).ThenBy(r => r.Kind).ThenBy(r => r.VersionNumber)
            .Select(EquipmentRequirementMappings.Projection).ToListAsync(cancellationToken);
        return Result.Success<IReadOnlyList<EquipmentRequirementDto>>(items);
    }

    public async Task<Result<EquipmentRequirementDto>> Handle(CreateEquipmentRequirementCommand command, CancellationToken cancellationToken)
    {
        // BR-EQC-01: miễn yêu cầu phải được cấu hình bởi người có thẩm quyền – không suy từ thiếu dữ liệu.
        if (!command.IsRequired && !await permissions.HasPermissionAsync(CertificatePermissions.RequirementExempt, cancellationToken))
        {
            await denied.RecordAsync(nameof(EquipmentRequirement), CertificatePermissions.RequirementExempt, cancellationToken);
            return CommonErrors.Forbidden;
        }
        if (command.EquipmentTypeId is null == command.EquipmentId is null) return AssetErrors.RequirementTargetInvalid;
        if (command.EquipmentTypeId is { } typeId && !await db.EquipmentTypes.AnyAsync(t => t.Id == typeId, cancellationToken))
            return CommonErrors.ReferenceNotFound(nameof(EquipmentType), "equipmentTypeId");
        if (command.EquipmentId is { } equipmentId && !await db.Equipment.AnyAsync(e => e.Id == equipmentId, cancellationToken))
            return CommonErrors.ReferenceNotFound(nameof(Equipment), "equipmentId");

        var versions = await db.EquipmentRequirements
            .Where(r => r.EquipmentTypeId == command.EquipmentTypeId && r.EquipmentId == command.EquipmentId && r.Kind == command.Kind)
            .ToListAsync(cancellationToken);
        var latest = versions.MaxBy(r => r.VersionNumber);
        if (latest is not null)
        {
            // Phiên bản cùng đích + loại nối tiếp nhau, không chồng khoảng (BR-EQC-01 "phiên bản hiệu lực").
            if (command.EffectiveFrom <= latest.EffectiveFrom) return AssetErrors.RequirementVersionOrder;
            if (latest.EffectiveTo is null || latest.EffectiveTo > command.EffectiveFrom) latest.EndOn(command.EffectiveFrom);
        }

        var requirement = EquipmentRequirement.Create(currentUser.CompanyId, command.EquipmentTypeId, command.EquipmentId, command.Kind,
            command.Scope, command.IsRequired, command.ExpiryRequired, (latest?.VersionNumber ?? 0) + 1,
            command.EffectiveFrom, command.EffectiveTo, command.Basis);
        db.EquipmentRequirements.Add(requirement);
        await db.SaveChangesAsync(cancellationToken); // unique (đích, loại, số phiên bản) chặn hai phiên bản song song → 409
        return requirement.ToDto();
    }

    public async Task<Result<EquipmentRequirementDto>> Handle(EndEquipmentRequirementCommand command, CancellationToken cancellationToken)
    {
        var requirement = await db.EquipmentRequirements.FirstOrDefaultAsync(r => r.Id == command.Id, cancellationToken);
        if (requirement is null) return CommonErrors.NotFound(nameof(EquipmentRequirement));
        var version = db.CheckAndTrackVersion(requirement, command.RowVersion);
        if (version.IsFailure) return version.Error;

        requirement.EndOn(command.EffectiveTo);
        await db.SaveChangesAsync(cancellationToken);
        return requirement.ToDto();
    }
}
