using Ems.BuildingBlocks.Application.Security;
using Ems.Modules.HumanResource.Domain;
using Microsoft.EntityFrameworkCore;

namespace Ems.Modules.HumanResource.Application;

/// <summary>
/// Hồ sơ nhân viên làm nguồn của liên kết đa loại (Document_Link, Workflow_Instance… – quy tắc 11). Quyền xem nguồn
/// = quyền HR.Employee.Read trong phạm vi được cấp (FR-IAM-004), dùng cho FR-DOC-006 "quyền ở hồ sơ nghiệp vụ liên kết".
/// </summary>
internal sealed class EmployeeResourceAccess(IHumanResourceDbContext db, IPermissionService permissions, EmployeeAccess access)
    : IResourceAccessProvider
{
    public string ResourceType => nameof(Employee);

    public Task<bool> ExistsAsync(Guid resourceId, CancellationToken cancellationToken = default) =>
        db.Employees.AnyAsync(e => e.Id == resourceId, cancellationToken);

    public async Task<bool> CanReadAsync(Guid resourceId, CancellationToken cancellationToken = default) =>
        await permissions.HasPermissionAsync(HumanResourcePermissions.Employee.Read, cancellationToken)
        && await (await access.VisibleAsync(HumanResourcePermissions.Employee.Read, cancellationToken))
            .AnyAsync(e => e.Id == resourceId, cancellationToken);
}
