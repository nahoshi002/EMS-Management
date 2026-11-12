using Ems.BuildingBlocks.Application.Errors;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Security;
using Ems.BuildingBlocks.Application.Workflow;
using Ems.Modules.Organization.Application.Abstractions;
using Ems.Modules.Organization.Domain;
using Ems.Modules.Organization.Domain.Departments;
using Ems.Modules.Platform.Contracts;
using Ems.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Ems.Modules.Organization.Application.Departments;

// API-ORG-05 · FR-ORG-005 thành lập đơn vị qua duyệt, AC11 (lập phương án → kiểm tra → trình duyệt → chờ hiệu lực → áp dụng).
// Điều chuyển, sáp nhập, ngừng sử dụng: chưa qua duyệt – sổ 06 chưa có bảng phương án thay đổi cơ cấu.

/// <summary>API-ORG-05: trình phương án thành lập đơn vị (Draft) vào SYS Workflow.</summary>
[RequirePermission(OrganizationPermissions.Department.Submit)]
public sealed record SubmitDepartmentCommand(Guid Id) : ICommand<WorkflowInstanceDto>;

internal sealed class SubmitDepartmentHandler(IOrganizationDbContext db, IWorkflowModuleApi workflow)
    : ICommandHandler<SubmitDepartmentCommand, WorkflowInstanceDto>
{
    public async Task<Result<WorkflowInstanceDto>> Handle(SubmitDepartmentCommand command, CancellationToken cancellationToken)
    {
        if (!await db.Departments.AnyAsync(d => d.Id == command.Id, cancellationToken)) return CommonErrors.NotFound(nameof(Department));
        return await workflow.SubmitAsync(DepartmentWorkflowResource.Type, command.Id, cancellationToken);
    }
}

/// <summary>
/// Đơn vị là hồ sơ nguồn của quy trình (Resource_Type = "Department"). Trình được khi còn là phương án (Draft).
/// AC11 "Không vòng lặp và phân công hợp lệ": vòng lặp đã chặn khi tạo/sửa; kiểm tra lại cấp trên còn tồn tại.
/// </summary>
internal sealed class DepartmentWorkflowResource(IOrganizationDbContext db) : IWorkflowResourceProvider
{
    public const string Type = nameof(Department);

    public string ResourceType => Type;

    public async Task<Result<WorkflowResourceSnapshot>> GetSnapshotAsync(Guid resourceId, CancellationToken cancellationToken = default)
    {
        var department = await db.Departments.AsNoTracking().FirstOrDefaultAsync(d => d.Id == resourceId, cancellationToken);
        if (department is null) return CommonErrors.NotFound(nameof(Department));
        if (!department.IsDraft) return OrganizationErrors.DepartmentNotDraft;
        if (department.ParentDepartmentId is { } parent
            && !await db.Departments.AnyAsync(d => d.Id == parent && d.Status != OrganizationStatus.Inactive, cancellationToken))
            return CommonErrors.ReferenceNotFound(nameof(Department), "parentDepartmentId");

        return new WorkflowResourceSnapshot(VersionOf(department), department.CreatedByUserId, Amount: null);
    }

    public static string VersionOf(Department department) =>
        $"{Convert.ToBase64String(department.RowVersion)}|{(department.UpdatedAt ?? department.CreatedAt).UtcTicks}";
}

/// <summary>Worker: quy trình Approved → đơn vị Active (áp dụng từ Effective_From). Idempotent; phương án đã đổi sau khi trình thì bỏ qua.</summary>
internal sealed class DepartmentWorkflowOutcome(IOrganizationDbContext db, ILogger<DepartmentWorkflowOutcome> logger) : IWorkflowOutcomeHandler
{
    public string ResourceType => DepartmentWorkflowResource.Type;

    public async Task ApplyAsync(WorkflowCompletion completion, CancellationToken cancellationToken = default)
    {
        if (completion.Outcome != WorkflowOutcome.Approved) return;

        var department = await db.Departments.FirstOrDefaultAsync(d => d.Id == completion.ResourceId, cancellationToken);
        if (department is null || !department.IsDraft) return;
        if (DepartmentWorkflowResource.VersionOf(department) != completion.ResourceVersion)
        {
            logger.LogWarning("Phương án đơn vị {DepartmentId} đã đổi sau khi duyệt (quy trình {InstanceId}); cần trình lại.",
                department.Id, completion.InstanceId);
            return;
        }

        department.ApproveEstablishment();
        await db.SaveChangesAsync(cancellationToken);
    }
}

/// <summary>Đơn vị làm nguồn của liên kết đa loại: dữ liệu ORG xem theo quyền ORG.Department.Read toàn công ty.</summary>
internal sealed class DepartmentResourceAccess(IOrganizationDbContext db, IPermissionService permissions) : IResourceAccessProvider
{
    public string ResourceType => DepartmentWorkflowResource.Type;

    public Task<bool> ExistsAsync(Guid resourceId, CancellationToken cancellationToken = default) =>
        db.Departments.AnyAsync(d => d.Id == resourceId, cancellationToken);

    public async Task<bool> CanReadAsync(Guid resourceId, CancellationToken cancellationToken = default) =>
        await permissions.HasPermissionAsync(OrganizationPermissions.Department.Read, cancellationToken)
        && await db.Departments.AnyAsync(d => d.Id == resourceId, cancellationToken);
}
