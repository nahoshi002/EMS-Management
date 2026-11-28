using System.Linq.Expressions;
using Ems.BuildingBlocks.Application.Errors;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Paging;
using Ems.BuildingBlocks.Application.Persistence;
using Ems.BuildingBlocks.Application.Security;
using Ems.BuildingBlocks.Application.Validation;
using Ems.Modules.HumanResource.Contracts;
using Ems.Modules.Platform.Contracts;
using Ems.Modules.Platform.Domain;
using Ems.Modules.Security.Contracts;
using Ems.SharedKernel.Results;
using Ems.SharedKernel.Time;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace Ems.Modules.Platform.Application.Instances;

// API-SYS-01..05 · FR-SYS-002, FR-SYS-003 (rút, hủy có lý do), FR-SYS-004 (giữ chờ khi thiếu người duyệt), BR-WF-01.
// Chưa cài: API-SYS-04 PATCH (quy trình không có trường sửa được ngoài hồ sơ nguồn), API-SYS-06 Report.

/// <summary>
/// Phạm vi xem quy trình (FR-IAM-004): Company – tất cả; Self – quy trình mình trình hoặc có bước giao cho mình;
/// Assigned_Record – đúng quy trình được giao. Ngoài phạm vi trả 404.
/// </summary>
internal sealed class InstanceAccess(IPlatformDbContext db, IPermissionService permissions, ICurrentUser currentUser)
{
    public async Task<IQueryable<WorkflowInstance>> VisibleAsync(string permissionCode, CancellationToken cancellationToken)
    {
        var scopes = await permissions.GetScopesAsync(permissionCode, cancellationToken);
        if (scopes.Any(s => s.ScopeType == ScopeTypes.Company)) return db.WorkflowInstances;

        var records = scopes.Where(s => s.ScopeType == ScopeTypes.AssignedRecord && s.ScopeId is not null)
            .Select(s => s.ScopeId!.Value).Distinct().ToList();
        Guid? self = scopes.Any(s => s.ScopeType == ScopeTypes.Self) ? currentUser.UserId : null;
        var tasks = db.WorkflowTasks;

        Expression<Func<WorkflowInstance, bool>> predicate = i => records.Contains(i.Id)
            || (self != null && (i.CreatedByUserId == self || tasks.Any(t => t.WorkflowInstanceId == i.Id && t.AssignedUserId == self)));
        return db.WorkflowInstances.Where(predicate);
    }

    public async Task<WorkflowInstance?> FindAsync(string permissionCode, Guid id, CancellationToken cancellationToken) =>
        await (await VisibleAsync(permissionCode, cancellationToken)).FirstOrDefaultAsync(i => i.Id == id, cancellationToken);
}

[RequirePermission(PlatformPermissions.Instance.Read)]
public sealed record ListWorkflowInstancesQuery(PageRequest Page, WorkflowInstanceStatus? Status, string? ResourceType, Guid? ResourceId,
    DateOnly? CreatedFrom = null, DateOnly? CreatedTo = null, string? Search = null) : IQuery<PagedResult<WorkflowInstanceListItemDto>>;

[RequirePermission(PlatformPermissions.Instance.Read)]
public sealed record GetWorkflowInstanceQuery(Guid Id) : IQuery<WorkflowInstanceDetailDto>;

[RequirePermission(PlatformPermissions.Instance.Create)]
public sealed record CreateWorkflowInstanceCommand(string ResourceType, Guid ResourceId) : ICommand<WorkflowInstanceDto>;

[RequirePermission(PlatformPermissions.Instance.Create)]
public sealed record SubmitWorkflowInstanceCommand(Guid Id) : ICommand<WorkflowInstanceDto>;

[RequirePermission(PlatformPermissions.Instance.Create)]
public sealed record WithdrawWorkflowInstanceCommand(Guid Id, byte[] RowVersion, string Reason) : ICommand<WorkflowInstanceDto>;

[RequirePermission(PlatformPermissions.Instance.Cancel)]
public sealed record CancelWorkflowInstanceCommand(Guid Id, byte[] RowVersion, string Reason) : ICommand<WorkflowInstanceDto>;

[RequirePermission(PlatformPermissions.Instance.Manage)]
public sealed record ResolveWorkflowApproversCommand(Guid Id) : ICommand<WorkflowInstanceDto>;

internal sealed class CreateWorkflowInstanceValidator : AbstractValidator<CreateWorkflowInstanceCommand>
{
    public CreateWorkflowInstanceValidator()
    {
        RuleFor(x => x.ResourceType).RequiredText(100);
        RuleFor(x => x.ResourceId).RequiredId();
    }
}

internal sealed class WithdrawWorkflowInstanceValidator : AbstractValidator<WithdrawWorkflowInstanceCommand>
{
    public WithdrawWorkflowInstanceValidator() => RuleFor(x => x.Reason).Reason(1000);
}

internal sealed class CancelWorkflowInstanceValidator : AbstractValidator<CancelWorkflowInstanceCommand>
{
    public CancelWorkflowInstanceValidator() => RuleFor(x => x.Reason).Reason(1000);
}

internal sealed class InstanceQueryHandlers(IPlatformDbContext db, InstanceAccess access, ISecurityModuleApi security, IHumanResourceModuleApi humanResource) :
    IQueryHandler<ListWorkflowInstancesQuery, PagedResult<WorkflowInstanceListItemDto>>,
    IQueryHandler<GetWorkflowInstanceQuery, WorkflowInstanceDetailDto>
{
    private static readonly SortMap<WorkflowInstance> Sort = new SortMap<WorkflowInstance>()
        .Add("createdAt", i => i.CreatedAt).Add("updatedAt", i => i.UpdatedAt).Add("status", i => i.Status)
        .Default("-createdAt");

    public async Task<Result<PagedResult<WorkflowInstanceListItemDto>>> Handle(ListWorkflowInstancesQuery query, CancellationToken cancellationToken)
    {
        // Search: người trình theo mã/họ tên nhân viên hoặc tên đăng nhập (tài khoản nội bộ đang hoạt động) – ui-gaps 2026-11-22.
        var search = query.Search?.Trim();
        IReadOnlyList<Guid>? submitters = null;
        if (!string.IsNullOrEmpty(search))
        {
            var employees = await humanResource.FindEmployeeIdsAsync(search, 500, cancellationToken);
            submitters = (await security.SearchActiveInternalUsersAsync(search, employees, 500, cancellationToken)).Select(u => u.UserId).ToList();
        }
        // Kỳ theo ngày tạo (giờ Việt Nam) – cùng cách tính với API-SYS-06 để xem chi tiết từ tổng hợp (FR-SYS-008).
        var createdFrom = query.CreatedFrom is { } f ? EmsTime.StartOfLocalDayUtc(f) : (DateTimeOffset?)null;
        var createdTo = query.CreatedTo is { } t ? EmsTime.StartOfLocalDayUtc(t) : (DateTimeOffset?)null;
        var paged = await (await access.VisibleAsync(PlatformPermissions.Instance.Read, cancellationToken)).AsNoTracking()
            .WhereIf(submitters is not null, i => i.CreatedByUserId != null && submitters!.Contains(i.CreatedByUserId.Value))
            .WhereIf(createdFrom.HasValue, i => i.CreatedAt >= createdFrom)
            .WhereIf(createdTo.HasValue, i => i.CreatedAt < createdTo)
            .WhereIf(query.Status.HasValue, i => i.Status == query.Status)
            .WhereIf(!string.IsNullOrWhiteSpace(query.ResourceType), i => i.ResourceType == query.ResourceType)
            .WhereIf(query.ResourceId.HasValue, i => i.ResourceId == query.ResourceId)
            .ToPageAsync(query.Page, Sort, WorkflowInstanceMappings.Projection, cancellationToken);
        if (paged.IsFailure) return paged.Error;
        var page = paged.Value;
        var ids = page.Items.Select(i => i.Id).ToList();
        var submittedBy = await db.WorkflowInstances.AsNoTracking().Where(i => ids.Contains(i.Id))
            .Select(i => new { i.Id, i.CreatedByUserId }).ToDictionaryAsync(x => x.Id, x => x.CreatedByUserId, cancellationToken);
        return new PagedResult<WorkflowInstanceListItemDto>(page.Items.Select(i => WorkflowInstanceListItemDto.From(i, submittedBy.GetValueOrDefault(i.Id))).ToList(),
            page.PageNumber, page.PageSize, page.TotalCount) { Fields = page.Fields };
    }

    public async Task<Result<WorkflowInstanceDetailDto>> Handle(GetWorkflowInstanceQuery query, CancellationToken cancellationToken)
    {
        var instance = await (await access.VisibleAsync(PlatformPermissions.Instance.Read, cancellationToken)).AsNoTracking()
            .Where(i => i.Id == query.Id).Select(WorkflowInstanceMappings.Projection).FirstOrDefaultAsync(cancellationToken);
        if (instance is null) return CommonErrors.NotFound(nameof(WorkflowInstance));

        var tasks = await db.WorkflowTasks.AsNoTracking().Where(t => t.WorkflowInstanceId == query.Id)
            .OrderBy(t => t.CreatedAt).Select(WorkflowTaskMappings.Projection).ToListAsync(cancellationToken);
        return new WorkflowInstanceDetailDto(instance, tasks);
    }
}

internal sealed class InstanceCommandHandlers(
    IPlatformDbContext db,
    ICurrentUser currentUser,
    InstanceAccess access,
    WorkflowSubmission submission,
    IEnumerable<IResourceAccessProvider> resourceAccess) :
    ICommandHandler<CreateWorkflowInstanceCommand, WorkflowInstanceDto>,
    ICommandHandler<SubmitWorkflowInstanceCommand, WorkflowInstanceDto>,
    ICommandHandler<WithdrawWorkflowInstanceCommand, WorkflowInstanceDto>,
    ICommandHandler<CancelWorkflowInstanceCommand, WorkflowInstanceDto>,
    ICommandHandler<ResolveWorkflowApproversCommand, WorkflowInstanceDto>
{
    /// <summary>API-SYS-02: tạo quy trình nháp cho hồ sơ mà người gọi được xem (quy tắc 11, FR-IAM-004).</summary>
    public async Task<Result<WorkflowInstanceDto>> Handle(CreateWorkflowInstanceCommand command, CancellationToken cancellationToken)
    {
        var resourceType = command.ResourceType.Trim();
        var reader = resourceAccess.FirstOrDefault(r => r.ResourceType == resourceType);
        if (reader is null || submission.Resource(resourceType) is not { } provider) return PlatformErrors.ResourceTypeNotSupported(resourceType);
        // Loại hồ sơ có lệnh trình riêng của phân hệ (quyền Submit, giữ ngân sách…): không cho đi vòng qua API chung.
        if (!provider.AllowsDirectSubmit) return PlatformErrors.ResourceTypeNotSupported(resourceType);
        if (!await reader.ExistsAsync(command.ResourceId, cancellationToken) || !await reader.CanReadAsync(command.ResourceId, cancellationToken))
            return CommonErrors.ReferenceNotFound(resourceType, "resourceId");

        var created = await submission.CreateDraftAsync(resourceType, command.ResourceId, cancellationToken);
        if (created.IsFailure) return created.Error;
        await db.SaveChangesAsync(cancellationToken);
        return created.Value.ToDto();
    }

    /// <summary>API-SYS-05: người tạo trình quy trình nháp.</summary>
    public async Task<Result<WorkflowInstanceDto>> Handle(SubmitWorkflowInstanceCommand command, CancellationToken cancellationToken)
    {
        var instance = await db.WorkflowInstances.FirstOrDefaultAsync(i => i.Id == command.Id, cancellationToken);
        if (instance is null) return CommonErrors.NotFound(nameof(WorkflowInstance));
        if (instance.CreatedByUserId != currentUser.UserId) return PlatformErrors.OnlyCreatorCanSubmit;

        var submitted = await submission.SubmitAsync(instance, cancellationToken);
        if (submitted.IsFailure) return submitted.Error;
        await db.SaveChangesAsync(cancellationToken);
        return instance.ToDto();
    }

    /// <summary>FR-SYS-003 "rút": người trình rút hồ sơ chưa kết thúc, có lý do.</summary>
    public async Task<Result<WorkflowInstanceDto>> Handle(WithdrawWorkflowInstanceCommand command, CancellationToken cancellationToken)
    {
        var instance = await db.WorkflowInstances.FirstOrDefaultAsync(i => i.Id == command.Id, cancellationToken);
        if (instance is null) return CommonErrors.NotFound(nameof(WorkflowInstance));
        if (instance.CreatedByUserId != currentUser.UserId) return PlatformErrors.OnlySubmitterCanWithdraw;
        return await CancelAsync(instance, command.RowVersion, "Withdraw", command.Reason, cancellationToken);
    }

    /// <summary>FR-SYS-003 "hủy": người có quyền hủy quy trình trong phạm vi, có lý do.</summary>
    public async Task<Result<WorkflowInstanceDto>> Handle(CancelWorkflowInstanceCommand command, CancellationToken cancellationToken)
    {
        var instance = await access.FindAsync(PlatformPermissions.Instance.Cancel, command.Id, cancellationToken);
        if (instance is null) return CommonErrors.NotFound(nameof(WorkflowInstance));
        return await CancelAsync(instance, command.RowVersion, "Cancel", command.Reason, cancellationToken);
    }

    /// <summary>FR-SYS-004: sau khi bổ sung cấu hình/người phụ trách, xác định lại người duyệt cho quy trình đang giữ chờ.</summary>
    public async Task<Result<WorkflowInstanceDto>> Handle(ResolveWorkflowApproversCommand command, CancellationToken cancellationToken)
    {
        var instance = await access.FindAsync(PlatformPermissions.Instance.Manage, command.Id, cancellationToken);
        if (instance is null) return CommonErrors.NotFound(nameof(WorkflowInstance));

        var resolved = await submission.ResolveApproversAsync(instance, cancellationToken);
        if (resolved.IsFailure) return resolved.Error;
        db.LockForUpdate(instance);
        await db.SaveChangesAsync(cancellationToken);
        return instance.ToDto();
    }

    private async Task<Result<WorkflowInstanceDto>> CancelAsync(WorkflowInstance instance, byte[] rowVersion, string action, string reason,
        CancellationToken cancellationToken)
    {
        var version = db.CheckAndTrackVersion(instance, rowVersion);
        if (version.IsFailure) return version.Error;

        instance.Cancel();
        WorkflowProgress.CloseOpen(await db.WorkflowTasks.Where(t => t.WorkflowInstanceId == instance.Id).ToListAsync(cancellationToken));
        db.RecordAccess("Workflow_Instance", instance.Id, action, new { reason = reason.Trim() });
        await db.SaveChangesAsync(cancellationToken);
        return instance.ToDto();
    }
}
