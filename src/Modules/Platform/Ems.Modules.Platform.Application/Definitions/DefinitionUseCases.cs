using Ems.BuildingBlocks.Application.Errors;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Persistence;
using Ems.BuildingBlocks.Application.Security;
using Ems.BuildingBlocks.Application.Validation;
using Ems.BuildingBlocks.Application.Workflow;
using Ems.Modules.Platform.Contracts;
using Ems.Modules.Platform.Domain;
using Ems.Modules.Security.Contracts;
using Ems.SharedKernel.Results;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace Ems.Modules.Platform.Application.Definitions;

// FR-SYS-002 Quy trình phiên bản; NV-02 (ma trận người duyệt trong Workflow_Version_Definition).

[RequirePermission(PlatformPermissions.Definition.Read)]
public sealed record ListWorkflowDefinitionsQuery(string? ResourceType) : IQuery<IReadOnlyList<WorkflowDefinitionDto>>;

/// <summary>Một loại hồ sơ trình duyệt được và đã có quy trình hiệu lực chưa (thiếu → trình sẽ lỗi WORKFLOW_NO_ACTIVE_VERSION).</summary>
public sealed record WorkflowCoverageDto(string ResourceType, bool HasActiveVersion);

/// <summary>FR-SYS-002: liệt kê loại hồ sơ đã đăng ký trình duyệt và cho biết loại nào chưa có phiên bản quy trình đang hiệu lực.</summary>
[RequirePermission(PlatformPermissions.Definition.Read)]
public sealed record ListWorkflowCoverageQuery : IQuery<IReadOnlyList<WorkflowCoverageDto>>;

[RequirePermission(PlatformPermissions.Definition.Manage)]
public sealed record CreateWorkflowDefinitionCommand(string Code, string Name, string ResourceType) : ICommand<WorkflowDefinitionDto>;

[RequirePermission(PlatformPermissions.Definition.Manage)]
public sealed record ChangeWorkflowDefinitionStatusCommand(Guid Id, byte[] RowVersion, WorkflowDefinitionStatus Status)
    : ICommand<WorkflowDefinitionDto>;

[RequirePermission(PlatformPermissions.Definition.Read)]
public sealed record ListWorkflowVersionsQuery(Guid DefinitionId) : IQuery<IReadOnlyList<WorkflowVersionDto>>;

[RequirePermission(PlatformPermissions.Definition.Manage)]
public sealed record CreateWorkflowVersionCommand(Guid DefinitionId, string Definition, DateTimeOffset EffectiveFrom) : ICommand<WorkflowVersionDto>;

[RequirePermission(PlatformPermissions.Definition.Manage)]
public sealed record UpdateWorkflowVersionCommand(Guid Id, byte[] RowVersion, string Definition, DateTimeOffset EffectiveFrom)
    : ICommand<WorkflowVersionDto>;

[RequirePermission(PlatformPermissions.Definition.Manage)]
public sealed record ActivateWorkflowVersionCommand(Guid Id, byte[] RowVersion) : ICommand<WorkflowVersionDto>;

[RequirePermission(PlatformPermissions.Definition.Manage)]
public sealed record RetireWorkflowVersionCommand(Guid Id, byte[] RowVersion) : ICommand<WorkflowVersionDto>;

internal sealed class CreateWorkflowDefinitionValidator : AbstractValidator<CreateWorkflowDefinitionCommand>
{
    public CreateWorkflowDefinitionValidator()
    {
        RuleFor(x => x.Code).RequiredText(50);
        RuleFor(x => x.Name).RequiredText(200);
        RuleFor(x => x.ResourceType).RequiredText(100);
    }
}

internal sealed class DefinitionHandlers(
    IPlatformDbContext db,
    ICurrentUser currentUser,
    IEnumerable<IWorkflowResourceProvider> resources,
    ISecurityModuleApi security,
    TimeProvider clock) :
    IQueryHandler<ListWorkflowDefinitionsQuery, IReadOnlyList<WorkflowDefinitionDto>>,
    IQueryHandler<ListWorkflowCoverageQuery, IReadOnlyList<WorkflowCoverageDto>>,
    ICommandHandler<CreateWorkflowDefinitionCommand, WorkflowDefinitionDto>,
    ICommandHandler<ChangeWorkflowDefinitionStatusCommand, WorkflowDefinitionDto>,
    IQueryHandler<ListWorkflowVersionsQuery, IReadOnlyList<WorkflowVersionDto>>,
    ICommandHandler<CreateWorkflowVersionCommand, WorkflowVersionDto>,
    ICommandHandler<UpdateWorkflowVersionCommand, WorkflowVersionDto>,
    ICommandHandler<ActivateWorkflowVersionCommand, WorkflowVersionDto>,
    ICommandHandler<RetireWorkflowVersionCommand, WorkflowVersionDto>
{
    public async Task<Result<IReadOnlyList<WorkflowDefinitionDto>>> Handle(ListWorkflowDefinitionsQuery query, CancellationToken cancellationToken)
    {
        var items = await db.WorkflowDefinitions.AsNoTracking()
            .Where(d => query.ResourceType == null || d.ResourceType == query.ResourceType)
            .OrderBy(d => d.Code).Select(WorkflowDefinitionMappings.Projection).ToListAsync(cancellationToken);
        return Result.Success<IReadOnlyList<WorkflowDefinitionDto>>(items);
    }

    public async Task<Result<IReadOnlyList<WorkflowCoverageDto>>> Handle(ListWorkflowCoverageQuery query, CancellationToken cancellationToken) =>
        Result.Success(await WorkflowCoverage.ListAsync(db, resources, clock, cancellationToken));

    public async Task<Result<WorkflowDefinitionDto>> Handle(CreateWorkflowDefinitionCommand command, CancellationToken cancellationToken)
    {
        var resourceType = command.ResourceType.Trim();
        // Quy tắc 11: loại hồ sơ thuộc danh mục cho phép (có phân hệ đăng ký IWorkflowResourceProvider).
        if (resources.All(r => r.ResourceType != resourceType)) return PlatformErrors.ResourceTypeNotSupported(resourceType);

        var code = command.Code.Trim();
        if (await db.WorkflowDefinitions.AnyAsync(d => d.Code == code, cancellationToken)) return CommonErrors.DuplicateCode("WorkflowDefinition", code);
        if (await db.WorkflowDefinitions.AnyAsync(d => d.ResourceType == resourceType && d.Status == WorkflowDefinitionStatus.Active,
                cancellationToken))
            return PlatformErrors.DefinitionConflict;

        var definition = WorkflowDefinition.Create(currentUser.CompanyId, code, command.Name, resourceType);
        db.WorkflowDefinitions.Add(definition);
        await db.SaveChangesAsync(cancellationToken);
        return definition.ToDto();
    }

    public async Task<Result<WorkflowDefinitionDto>> Handle(ChangeWorkflowDefinitionStatusCommand command, CancellationToken cancellationToken)
    {
        var definition = await db.WorkflowDefinitions.FirstOrDefaultAsync(d => d.Id == command.Id, cancellationToken);
        if (definition is null) return CommonErrors.NotFound(nameof(WorkflowDefinition));
        var version = db.CheckAndTrackVersion(definition, command.RowVersion);
        if (version.IsFailure) return version.Error;

        if (command.Status == WorkflowDefinitionStatus.Active
            && await db.WorkflowDefinitions.AnyAsync(d => d.Id != definition.Id && d.ResourceType == definition.ResourceType
                                                          && d.Status == WorkflowDefinitionStatus.Active, cancellationToken))
            return PlatformErrors.DefinitionConflict;

        definition.ChangeStatus(command.Status);
        await db.SaveChangesAsync(cancellationToken);
        return definition.ToDto();
    }

    public async Task<Result<IReadOnlyList<WorkflowVersionDto>>> Handle(ListWorkflowVersionsQuery query, CancellationToken cancellationToken)
    {
        if (!await db.WorkflowDefinitions.AnyAsync(d => d.Id == query.DefinitionId, cancellationToken))
            return CommonErrors.NotFound(nameof(WorkflowDefinition));
        var items = await db.WorkflowVersions.AsNoTracking().Where(v => v.WorkflowDefinitionId == query.DefinitionId)
            .OrderByDescending(v => v.VersionNumber).Select(WorkflowVersionMappings.Projection).ToListAsync(cancellationToken);
        return Result.Success<IReadOnlyList<WorkflowVersionDto>>(items);
    }

    public async Task<Result<WorkflowVersionDto>> Handle(CreateWorkflowVersionCommand command, CancellationToken cancellationToken)
    {
        var definition = await db.WorkflowDefinitions.FirstOrDefaultAsync(d => d.Id == command.DefinitionId, cancellationToken);
        if (definition is null) return CommonErrors.NotFound(nameof(WorkflowDefinition));

        var next = (await db.WorkflowVersions.Where(v => v.WorkflowDefinitionId == definition.Id)
            .MaxAsync(v => (int?)v.VersionNumber, cancellationToken) ?? 0) + 1;
        var version = WorkflowVersion.CreateDraft(currentUser.CompanyId, definition.Id, next, command.Definition, command.EffectiveFrom);
        if (await ApproverProblemAsync(version, cancellationToken) is { } problem) return problem;
        db.LockForUpdate(definition); // hai phiên bản tạo song song không lấy trùng số
        db.WorkflowVersions.Add(version);
        await db.SaveChangesAsync(cancellationToken);
        return version.ToDto();
    }

    public async Task<Result<WorkflowVersionDto>> Handle(UpdateWorkflowVersionCommand command, CancellationToken cancellationToken)
    {
        var version = await db.WorkflowVersions.FirstOrDefaultAsync(v => v.Id == command.Id, cancellationToken);
        if (version is null) return CommonErrors.NotFound(nameof(WorkflowVersion));
        var check = db.CheckAndTrackVersion(version, command.RowVersion);
        if (check.IsFailure) return check.Error;

        version.UpdateDraft(command.Definition, command.EffectiveFrom);
        if (await ApproverProblemAsync(version, cancellationToken) is { } problem) return problem;
        await db.SaveChangesAsync(cancellationToken);
        return version.ToDto();
    }

    /// <summary>
    /// Vai trò / tài khoản nêu trong các bước phải tồn tại, đang hoạt động và thuộc CÔNG TY hiện tại (truy vấn phân hệ IAM lọc theo công ty).
    /// Chốt bảo mật 2026-12-06: kiểm ngay khi lưu bản nháp (trước đây chỉ kiểm lúc kích hoạt).
    /// </summary>
    private async Task<Error?> ApproverProblemAsync(WorkflowVersion version, CancellationToken cancellationToken)
    {
        foreach (var step in version.GetPlan().Steps)
        {
            if (step.Approver.Type == ApproverTypes.Role && !await security.RoleExistsAsync(step.Approver.RoleCode!, cancellationToken))
                return PlatformErrors.ApproverReferenceInvalid(Texts.F("Bước '{0}': vai trò '{1}' không tồn tại hoặc đã ngừng.", step.Code, step.Approver.RoleCode));
            if (step.Approver.Type == ApproverTypes.Users
                && (await security.GetActiveUserIdsAsync(step.Approver.UserIds.ToList(), cancellationToken)).Count != step.Approver.UserIds.Distinct().Count())
                return PlatformErrors.ApproverReferenceInvalid(Texts.F("Bước '{0}': có tài khoản không tồn tại hoặc đang bị khóa.", step.Code));
        }
        return null;
    }

    /// <summary>Kích hoạt: kiểm tra vai trò và tài khoản được nêu trong bước còn tồn tại/hoạt động; từ đây phiên bản bất biến.</summary>
    public async Task<Result<WorkflowVersionDto>> Handle(ActivateWorkflowVersionCommand command, CancellationToken cancellationToken)
    {
        var version = await db.WorkflowVersions.FirstOrDefaultAsync(v => v.Id == command.Id, cancellationToken);
        if (version is null) return CommonErrors.NotFound(nameof(WorkflowVersion));
        var check = db.CheckAndTrackVersion(version, command.RowVersion);
        if (check.IsFailure) return check.Error;

        // Kiểm lại lúc kích hoạt: tài khoản có thể bị khóa / vai trò ngừng sau khi lưu nháp.
        if (await ApproverProblemAsync(version, cancellationToken) is { } problem) return problem;

        version.Activate();
        await db.SaveChangesAsync(cancellationToken);
        return version.ToDto();
    }

    public async Task<Result<WorkflowVersionDto>> Handle(RetireWorkflowVersionCommand command, CancellationToken cancellationToken)
    {
        var version = await db.WorkflowVersions.FirstOrDefaultAsync(v => v.Id == command.Id, cancellationToken);
        if (version is null) return CommonErrors.NotFound(nameof(WorkflowVersion));
        var check = db.CheckAndTrackVersion(version, command.RowVersion);
        if (check.IsFailure) return check.Error;

        version.Retire(); // hồ sơ đang chạy vẫn giữ phiên bản này (FR-SYS-002)
        await db.SaveChangesAsync(cancellationToken);
        return version.ToDto();
    }
}

/// <summary>FR-SYS-002: loại hồ sơ đăng ký trình duyệt và đã có quy trình hiệu lực chưa – dùng chung cho màn Quy trình duyệt và trang chủ.</summary>
internal static class WorkflowCoverage
{
    public static async Task<IReadOnlyList<WorkflowCoverageDto>> ListAsync(IPlatformDbContext db, IEnumerable<IWorkflowResourceProvider> resources,
        TimeProvider clock, CancellationToken cancellationToken)
    {
        // Cùng điều kiện chọn phiên bản lúc trình (WorkflowSubmission.SelectVersionAsync): quy trình Active + phiên bản Active đã tới ngày hiệu lực.
        var now = clock.GetUtcNow();
        var covered = await (from v in db.WorkflowVersions
                             join d in db.WorkflowDefinitions on v.WorkflowDefinitionId equals d.Id
                             where d.Status == WorkflowDefinitionStatus.Active && v.Status == WorkflowVersionStatus.Active && v.EffectiveFrom <= now
                             select d.ResourceType).Distinct().ToListAsync(cancellationToken);
        var set = covered.ToHashSet(StringComparer.Ordinal);
        return resources.Select(r => r.ResourceType).Distinct().Order(StringComparer.Ordinal).Select(t => new WorkflowCoverageDto(t, set.Contains(t))).ToList();
    }
}
