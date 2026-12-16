using Ems.BuildingBlocks.Application.Errors;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Persistence;
using Ems.BuildingBlocks.Application.Security;
using Ems.BuildingBlocks.Application.Validation;
using Ems.BuildingBlocks.Application.Workflow;
using Ems.Modules.HumanResource.Contracts;
using Ems.Modules.Organization.Application.Abstractions;
using Ems.Modules.Organization.Contracts;
using Ems.Modules.Organization.Domain;
using Ems.Modules.Organization.Domain.Departments;
using Ems.Modules.Platform.Contracts;
using Ems.SharedKernel.Domain;
using Ems.SharedKernel.Results;
using Ems.SharedKernel.Time;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Ems.Modules.Organization.Application.Departments;

// C4 – chốt 2026-12-12 (AC11 "Thay đổi cơ cấu có ngày hiệu lực"): đổi cấp trên, đổi tên, ngừng đơn vị đang có qua phương án có duyệt (SYS Workflow,
// Resource_Type "Organization_Change_Plan") và ngày hiệu lực; Worker áp dụng khi tới ngày; giữ giá trị cũ làm lịch sử; ngừng đơn vị còn nhân sự → chặn.

/// <summary>Phương án thay đổi kèm cờ đang chờ duyệt (quy trình SYS đang chạy).</summary>
public sealed record OrganizationChangePlanViewDto(OrganizationChangePlanDto Plan, bool PendingApproval) : Ems.SharedKernel.Contracts.IVersionedDto
{
    public string RowVersion => Plan.RowVersion;
}

[RequirePermission(OrganizationPermissions.Department.Read)]
public sealed record ListOrganizationChangePlansQuery(Guid? DepartmentId, OrganizationChangePlanStatus? Status)
    : IQuery<IReadOnlyList<OrganizationChangePlanViewDto>>;

[RequirePermission(OrganizationPermissions.Department.Update)]
public sealed record CreateOrganizationChangePlanCommand(Guid DepartmentId, OrganizationChangePlanType Type, Guid? NewParentDepartmentId, string? NewName,
    DateOnly EffectiveDate, string Reason) : ICommand<OrganizationChangePlanViewDto>;

[RequirePermission(OrganizationPermissions.Department.Submit)]
public sealed record SubmitOrganizationChangePlanCommand(Guid Id) : ICommand<WorkflowInstanceDto>;

[RequirePermission(OrganizationPermissions.Department.Update)]
public sealed record CancelOrganizationChangePlanCommand(Guid Id, byte[] RowVersion, string Reason) : ICommand<OrganizationChangePlanViewDto>;

internal sealed class CreateOrganizationChangePlanValidator : AbstractValidator<CreateOrganizationChangePlanCommand>
{
    public CreateOrganizationChangePlanValidator()
    {
        RuleFor(x => x.DepartmentId).RequiredId();
        RuleFor(x => x.Type).IsInEnum();
        RuleFor(x => x.NewParentDepartmentId).OptionalId();
        RuleFor(x => x.NewName).MaximumLength(200);
        RuleFor(x => x.Reason).RequiredText(1000);
    }
}

internal sealed class CancelOrganizationChangePlanValidator : AbstractValidator<CancelOrganizationChangePlanCommand>
{
    public CancelOrganizationChangePlanValidator() => RuleFor(x => x.Reason).RequiredText(1000);
}

/// <summary>
/// AC11 "Không vòng lặp và phân công hợp lệ": kiểm lúc lập phương án, lúc trình (bản chụp SYS) và lại lúc áp dụng (dữ liệu có thể đã đổi trong lúc chờ).
/// </summary>
public sealed class OrganizationChangeRules(IOrganizationDbContext db, IHumanResourceModuleApi humanResource)
{
    public async Task<Result> CheckAsync(OrganizationChangePlan plan, Department department, CancellationToken cancellationToken)
    {
        if (department.Status != OrganizationStatus.Active) return OrganizationErrors.ChangePlanDepartmentNotActive;
        switch (plan.Type)
        {
            case OrganizationChangePlanType.Rename:
                if (string.Equals(plan.NewName, department.Name, StringComparison.Ordinal)) return OrganizationErrors.ChangePlanNoChange;
                break;
            case OrganizationChangePlanType.Reparent:
                if (plan.NewParentDepartmentId == department.ParentDepartmentId) return OrganizationErrors.ChangePlanNoChange;
                if (plan.NewParentDepartmentId is { } parent
                    && !await db.Departments.AnyAsync(d => d.Id == parent && d.Status == OrganizationStatus.Active, cancellationToken))
                    return OrganizationErrors.DepartmentParentInactive;
                var parentOf = await db.Departments.AsNoTracking().Select(d => new { d.Id, d.ParentDepartmentId })
                    .ToDictionaryAsync(d => d.Id, d => d.ParentDepartmentId, cancellationToken);
                try
                {
                    DepartmentHierarchy.EnsureNoCycle(department.Id, plan.NewParentDepartmentId, parentOf); // BR-ORG-01
                }
                catch (DomainException ex)
                {
                    return ex.Error;
                }
                break;
            default:
                // C4: ngừng đơn vị còn nhân sự (phân công còn hiệu lực từ ngày hiệu lực trở đi) → chặn.
                if (await humanResource.CountAssignedEmployeesAsync(department.Id, plan.EffectiveDate, cancellationToken) > 0)
                    return OrganizationErrors.DepartmentHasStaff;
                break;
        }
        return Result.Success();
    }
}

internal sealed class OrganizationChangePlanHandlers(IOrganizationDbContext db, ICurrentUser currentUser, OrganizationChangeRules rules,
    IWorkflowModuleApi workflow, TimeProvider clock) :
    IQueryHandler<ListOrganizationChangePlansQuery, IReadOnlyList<OrganizationChangePlanViewDto>>,
    ICommandHandler<CreateOrganizationChangePlanCommand, OrganizationChangePlanViewDto>,
    ICommandHandler<SubmitOrganizationChangePlanCommand, WorkflowInstanceDto>,
    ICommandHandler<CancelOrganizationChangePlanCommand, OrganizationChangePlanViewDto>
{
    public async Task<Result<IReadOnlyList<OrganizationChangePlanViewDto>>> Handle(ListOrganizationChangePlansQuery query, CancellationToken cancellationToken)
    {
        var plans = db.OrganizationChangePlans.AsNoTracking();
        if (query.DepartmentId is { } department) plans = plans.Where(p => p.DepartmentId == department);
        if (query.Status is { } status) plans = plans.Where(p => p.Status == status);
        var items = await plans.OrderByDescending(p => p.EffectiveDate).ThenByDescending(p => p.CreatedAt).Take(500)
            .Select(OrganizationChangePlanMappings.Projection).ToListAsync(cancellationToken);
        var drafts = items.Where(p => p.Status == nameof(OrganizationChangePlanStatus.Draft)).Select(p => p.Id).ToList();
        var pending = drafts.Count == 0 ? new HashSet<Guid>() : await workflow.GetPendingResourceIdsAsync(OrganizationChangePlanWorkflow.Type, drafts,
            cancellationToken);
        return Result.Success<IReadOnlyList<OrganizationChangePlanViewDto>>(items.Select(p => new OrganizationChangePlanViewDto(p, pending.Contains(p.Id)))
            .ToList());
    }

    public async Task<Result<OrganizationChangePlanViewDto>> Handle(CreateOrganizationChangePlanCommand command, CancellationToken cancellationToken)
    {
        var department = await db.Departments.AsNoTracking().FirstOrDefaultAsync(d => d.Id == command.DepartmentId, cancellationToken);
        if (department is null) return CommonErrors.ReferenceNotFound(nameof(Department), "departmentId");
        if (command.EffectiveDate < clock.GetLocalToday()) return OrganizationErrors.ChangePlanEffectiveDatePast;
        if (await db.OrganizationChangePlans.AnyAsync(p => p.DepartmentId == command.DepartmentId
                && (p.Status == OrganizationChangePlanStatus.Draft || p.Status == OrganizationChangePlanStatus.Approved), cancellationToken))
            return OrganizationErrors.ChangePlanOpenExists;
        var plan = OrganizationChangePlan.Create(currentUser.CompanyId, command.DepartmentId, command.Type, command.NewParentDepartmentId, command.NewName,
            command.EffectiveDate, command.Reason);
        var check = await rules.CheckAsync(plan, department, cancellationToken);
        if (check.IsFailure) return check.Error;
        db.OrganizationChangePlans.Add(plan);
        // Hai phương án song song cho cùng đơn vị: khóa dòng đơn vị để chúng tuần tự hóa (một bên 412).
        var tracked = await db.Departments.FirstAsync(d => d.Id == department.Id, cancellationToken);
        db.LockForUpdate(tracked);
        await db.SaveChangesAsync(cancellationToken);
        return new OrganizationChangePlanViewDto(plan.ToDto(), false);
    }

    public async Task<Result<WorkflowInstanceDto>> Handle(SubmitOrganizationChangePlanCommand command, CancellationToken cancellationToken)
    {
        if (!await db.OrganizationChangePlans.AnyAsync(p => p.Id == command.Id, cancellationToken)) return CommonErrors.NotFound(nameof(OrganizationChangePlan));
        return await workflow.SubmitAsync(OrganizationChangePlanWorkflow.Type, command.Id, cancellationToken);
    }

    public async Task<Result<OrganizationChangePlanViewDto>> Handle(CancelOrganizationChangePlanCommand command, CancellationToken cancellationToken)
    {
        var plan = await db.OrganizationChangePlans.FirstOrDefaultAsync(p => p.Id == command.Id, cancellationToken);
        if (plan is null) return CommonErrors.NotFound(nameof(OrganizationChangePlan));
        var version = db.CheckAndTrackVersion(plan, command.RowVersion);
        if (version.IsFailure) return version.Error;
        if (!plan.IsOpen) return OrganizationErrors.ChangePlanClosed;
        // Đang trong quy trình duyệt thì không hủy ở đây (rút/từ chối trên quy trình trước).
        if (plan.IsDraft && (await workflow.GetPendingResourceIdsAsync(OrganizationChangePlanWorkflow.Type, [plan.Id], cancellationToken)).Contains(plan.Id))
            return OrganizationErrors.ChangePlanNotDraft;
        plan.Cancel(command.Reason.Trim());
        db.RecordAccess(OrganizationChangePlanWorkflow.Type, plan.Id, "Cancel", new { reason = command.Reason.Trim() });
        await db.SaveChangesAsync(cancellationToken);
        return new OrganizationChangePlanViewDto(plan.ToDto(), false);
    }
}

/// <summary>
/// Phương án là hồ sơ nguồn của quy trình (Resource_Type "Organization_Change_Plan"). Trình được khi còn nháp và còn hợp lệ. Duyệt → Approved; tới ngày hiệu
/// lực thì áp dụng ngay trong lần áp kết quả, chưa tới thì Worker áp dụng sau (<see cref="OrganizationChangeService"/>). Không duyệt → giữ nháp.
/// </summary>
internal sealed class OrganizationChangePlanWorkflow(IOrganizationDbContext db, OrganizationChangeRules rules, OrganizationChangeApplier applier,
    TimeProvider clock, ILogger<OrganizationChangePlanWorkflow> logger) : IWorkflowResourceProvider, IWorkflowOutcomeHandler
{
    public const string Type = "Organization_Change_Plan";

    public string ResourceType => Type;

    public async Task<Result<WorkflowResourceSnapshot>> GetSnapshotAsync(Guid resourceId, CancellationToken cancellationToken = default)
    {
        var plan = await db.OrganizationChangePlans.AsNoTracking().FirstOrDefaultAsync(p => p.Id == resourceId, cancellationToken);
        if (plan is null) return CommonErrors.NotFound(nameof(OrganizationChangePlan));
        if (!plan.IsDraft) return OrganizationErrors.ChangePlanNotDraft;
        var department = await db.Departments.AsNoTracking().FirstOrDefaultAsync(d => d.Id == plan.DepartmentId, cancellationToken);
        if (department is null) return CommonErrors.ReferenceNotFound(nameof(Department), "departmentId");
        var check = await rules.CheckAsync(plan, department, cancellationToken);
        if (check.IsFailure) return check.Error;
        return new WorkflowResourceSnapshot(plan.WorkflowVersion(), plan.CreatedByUserId, Amount: null);
    }

    public async Task ApplyAsync(WorkflowCompletion completion, CancellationToken cancellationToken = default)
    {
        if (completion.Outcome != WorkflowOutcome.Approved) return; // trả bổ sung / từ chối: giữ nháp (AC11 "Sửa phương án")
        var plan = await db.OrganizationChangePlans.FirstOrDefaultAsync(p => p.Id == completion.ResourceId, cancellationToken);
        if (plan is null || !plan.IsDraft) return;
        if (plan.WorkflowVersion() != completion.ResourceVersion)
        {
            logger.LogWarning("Phương án thay đổi {PlanId} đã đổi sau khi trình (quy trình {InstanceId}); cần trình lại.", plan.Id, completion.InstanceId);
            return;
        }
        plan.Approve();
        if (plan.IsDue(clock.GetLocalToday())) await applier.ApplyAsync(plan, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
    }
}

/// <summary>AC11 "Đến ngày hiệu lực → Áp dụng cơ cấu → Giữ dữ liệu lịch sử": kiểm lại điều kiện, áp vào đơn vị và ghi giá trị cũ; không áp được → Failed.</summary>
public sealed class OrganizationChangeApplier(IOrganizationDbContext db, OrganizationChangeRules rules, TimeProvider clock,
    ILogger<OrganizationChangeApplier> logger)
{
    /// <summary>Không lưu – người gọi lưu cùng lần với trạng thái phương án.</summary>
    public async Task<bool> ApplyAsync(OrganizationChangePlan plan, CancellationToken cancellationToken)
    {
        var department = await db.Departments.FirstOrDefaultAsync(d => d.Id == plan.DepartmentId, cancellationToken);
        if (department is null)
        {
            plan.Fail(Ems.SharedKernel.Localization.LocalizedText.Encode("Đơn vị không còn tồn tại."));
            return false;
        }
        var check = await rules.CheckAsync(plan, department, cancellationToken);
        if (check.IsFailure)
        {
            logger.LogWarning("Phương án thay đổi {PlanId} không áp dụng được: {Code}.", plan.Id, check.Error.Code);
            plan.Fail(Ems.SharedKernel.Localization.LocalizedText.Encode(check.Error.Message));
            return false;
        }
        var oldParent = department.ParentDepartmentId;
        var oldName = department.Name;
        switch (plan.Type)
        {
            case OrganizationChangePlanType.Rename:
                department.Rename(plan.NewName!);
                break;
            case OrganizationChangePlanType.Reparent:
                var parentOf = await db.Departments.AsNoTracking().Select(d => new { d.Id, d.ParentDepartmentId })
                    .ToDictionaryAsync(d => d.Id, d => d.ParentDepartmentId, cancellationToken);
                department.ChangeParent(plan.NewParentDepartmentId, parentOf);
                // Như sửa cấp trên trực tiếp trước đây: khóa dòng công ty để hai thay đổi cây song song tuần tự hóa (một bên 412, không tạo vòng).
                if (await db.Companies.FirstOrDefaultAsync(cancellationToken) is { } company) db.LockForUpdate(company);
                break;
            default:
                department.Deactivate(plan.EffectiveDate);
                break;
        }
        plan.MarkApplied(oldParent, oldName, clock.GetUtcNow());
        db.RecordAccess(nameof(Department), department.Id, "Apply_Change_Plan",
            new { planId = plan.Id, type = plan.Type.ToString(), oldParent, newParent = department.ParentDepartmentId, oldName, newName = department.Name });
        return true;
    }
}

/// <summary>
/// Worker (AC11 "Đến ngày hiệu lực" – nhánh Chưa: giữ bản đã duyệt chờ hiệu lực; nhánh Đã đến: áp dụng): áp các phương án đã duyệt tới ngày hiệu lực của công ty
/// đang chạy. Idempotent – phương án đã áp dụng/không áp dụng được không chạy lại. Mỗi phương án một lần lưu (lỗi một phương án không chặn phương án khác).
/// </summary>
public sealed class OrganizationChangeService(IOrganizationDbContext db, OrganizationChangeApplier applier, TimeProvider clock)
{
    public async Task<int> RunAsync(CancellationToken cancellationToken)
    {
        var today = clock.GetLocalToday();
        var due = await db.OrganizationChangePlans.Where(p => p.Status == OrganizationChangePlanStatus.Approved && p.EffectiveDate <= today)
            .OrderBy(p => p.EffectiveDate).ThenBy(p => p.CreatedAt).Select(p => p.Id).ToListAsync(cancellationToken);
        var count = 0;
        foreach (var id in due)
        {
            var plan = await db.OrganizationChangePlans.FirstAsync(p => p.Id == id, cancellationToken);
            if (!plan.IsDue(today)) continue;
            await applier.ApplyAsync(plan, cancellationToken);
            await db.SaveChangesAsync(cancellationToken);
            count++;
        }
        return count;
    }
}

/// <summary>Phương án làm nguồn liên kết đa loại (hộp duyệt SYS, thông báo): như đơn vị – quyền ORG.Department.Read toàn công ty.</summary>
internal sealed class OrganizationChangePlanResourceAccess(IOrganizationDbContext db, IPermissionService permissions) : IResourceAccessProvider
{
    public string ResourceType => OrganizationChangePlanWorkflow.Type;

    public Task<bool> ExistsAsync(Guid resourceId, CancellationToken cancellationToken = default) =>
        db.OrganizationChangePlans.AnyAsync(p => p.Id == resourceId, cancellationToken);

    public async Task<bool> CanReadAsync(Guid resourceId, CancellationToken cancellationToken = default) =>
        await permissions.HasPermissionAsync(OrganizationPermissions.Department.Read, cancellationToken)
        && await db.OrganizationChangePlans.AnyAsync(p => p.Id == resourceId, cancellationToken);
}
