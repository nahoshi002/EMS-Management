using Ems.BuildingBlocks.Application.Errors;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Security;
using Ems.BuildingBlocks.Application.Workflow;
using Ems.Modules.HumanResource.Domain;
using Ems.Modules.Platform.Contracts;
using Ems.SharedKernel.Results;
using Ems.SharedKernel.Time;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Ems.Modules.HumanResource.Application.Employees;

// API-HR-05 · FR-HR-001 (hồ sơ thiếu trường bắt buộc không được phát hành), AC01 (tạo nhân viên và phân công → duyệt).
// Hợp đồng, quyết định (Employee_Contract, Employee_Decision – SQ01, SQ02) thuộc GĐ 3.

/// <summary>API-HR-05: trình phát hành hồ sơ nhân viên nháp vào SYS Workflow.</summary>
[RequirePermission(HumanResourcePermissions.Employee.Submit)]
public sealed record SubmitEmployeeCommand(Guid Id) : ICommand<WorkflowInstanceDto>;

internal sealed class SubmitEmployeeHandler(EmployeeAccess access, IWorkflowModuleApi workflow) : ICommandHandler<SubmitEmployeeCommand, WorkflowInstanceDto>
{
    public async Task<Result<WorkflowInstanceDto>> Handle(SubmitEmployeeCommand command, CancellationToken cancellationToken)
    {
        // Phạm vi hồ sơ (FR-IAM-004) theo chính quyền trình.
        var visible = await access.VisibleAsync(HumanResourcePermissions.Employee.Submit, cancellationToken);
        if (!await visible.AnyAsync(e => e.Id == command.Id, cancellationToken)) return CommonErrors.NotFound(nameof(Employee));
        return await workflow.SubmitAsync(EmployeeWorkflowResource.Type, command.Id, cancellationToken);
    }
}

/// <summary>
/// Nhân viên là hồ sơ nguồn của quy trình (Resource_Type = "Employee"). Trình được khi còn nháp, đủ trường bắt buộc
/// (mã, họ tên – kiểm tra lúc tạo/sửa) và có phân công chính còn hoặc sắp có hiệu lực (AC01).
/// Phiên bản hồ sơ đổi khi sửa hồ sơ hoặc thêm/kết thúc phân công (khóa lạc quan Employee) → BR-WF-01.
/// </summary>
internal sealed class EmployeeWorkflowResource(IHumanResourceDbContext db, TimeProvider clock) : IWorkflowResourceProvider
{
    public const string Type = nameof(Employee);

    public string ResourceType => Type;

    public async Task<Result<WorkflowResourceSnapshot>> GetSnapshotAsync(Guid resourceId, CancellationToken cancellationToken = default)
    {
        var employee = await db.Employees.AsNoTracking().FirstOrDefaultAsync(e => e.Id == resourceId, cancellationToken);
        if (employee is null) return CommonErrors.NotFound(nameof(Employee));
        if (!employee.IsDraft) return HumanResourceErrors.EmployeeNotDraft;

        var today = clock.GetLocalToday();
        if (!await db.EmployeeAssignments.AnyAsync(a => a.EmployeeId == resourceId && a.IsPrimary
                                                        && (a.EffectiveTo == null || a.EffectiveTo > today), cancellationToken))
            return HumanResourceErrors.EmployeeNoPrimaryAssignment;

        return new WorkflowResourceSnapshot(VersionOf(employee), employee.CreatedByUserId, Amount: null);
    }

    public static string VersionOf(Employee employee) =>
        employee.WorkflowVersion();
}

/// <summary>Worker: quy trình Approved → hồ sơ Active (phát hành). Idempotent; hồ sơ đã đổi sau khi trình thì bỏ qua.</summary>
internal sealed class EmployeeWorkflowOutcome(IHumanResourceDbContext db, Personnel.HiringTaskPlanner hiring, ILogger<EmployeeWorkflowOutcome> logger)
    : IWorkflowOutcomeHandler
{
    public string ResourceType => EmployeeWorkflowResource.Type;

    public async Task ApplyAsync(WorkflowCompletion completion, CancellationToken cancellationToken = default)
    {
        if (completion.Outcome != WorkflowOutcome.Approved) return;

        var employee = await db.Employees.FirstOrDefaultAsync(e => e.Id == completion.ResourceId, cancellationToken);
        if (employee is null || !employee.IsDraft) return;
        if (EmployeeWorkflowResource.VersionOf(employee) != completion.ResourceVersion)
        {
            logger.LogWarning("Hồ sơ {EmployeeId} đã đổi sau khi duyệt (quy trình {InstanceId}); cần trình lại.", employee.Id, completion.InstanceId);
            return;
        }

        employee.Publish();
        // C2 (SQ01, AC01): duyệt tiếp nhận → việc cấp tài khoản, bàn giao thiết bị, đào tạo hội nhập – cùng lần lưu với hồ sơ.
        await hiring.PlanAsync(employee.CompanyId, employee.Id, employee.CreatedByUserId, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
    }
}
